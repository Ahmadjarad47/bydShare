import type { Mock } from 'vitest';
import { TestBed } from '@angular/core/testing';
import { Packet, PacketFlags, PacketType } from '../protocol/packet';
import { MseRenderer } from './mse-renderer';
import { mseAvailable, videoSupported, VideoPipeline, webCodecsAvailable } from './video-pipeline';

const SPS = Uint8Array.of(0, 0, 0, 1, 0x67, 0x42, 0xc0, 0x1e);
const packet = (flags: number, ptsUs = 0, payload: Uint8Array = Uint8Array.of(9)): Packet => ({
  type: PacketType.Video, flags, ptsUs, payload,
});

function fakeVideo() {
  return {
    muted: false, autoplay: false, paused: true, currentTime: 0,
    readyState: 4,
    buffered: { length: 1, start: () => 0, end: () => 10 },
    setAttribute: vi.fn(), play: vi.fn(async () => undefined),
  } as unknown as HTMLVideoElement & { play: ReturnType<typeof vi.fn> };
}

describe('MseRenderer', () => {
  let muxer: { feed: ReturnType<typeof vi.fn>; destroy: ReturnType<typeof vi.fn> };
  let needKey: Mock<() => void>;
  let video: ReturnType<typeof fakeVideo>;

  const make = async (factory?: () => Promise<unknown>): Promise<MseRenderer> => {
    const renderer = new MseRenderer(video, needKey, (factory ?? (async () => muxer)) as never);
    renderer.configure();
    await Promise.resolve();
    await Promise.resolve();
    return renderer;
  };

  beforeEach(() => {
    vi.useFakeTimers();
    muxer = { feed: vi.fn(), destroy: vi.fn() };
    needKey = vi.fn<() => void>();
    video = fakeVideo();
  });

  afterEach(() => vi.useRealTimers());

  it('prepares the video element and asks for a key frame once the muxer is ready', async () => {
    await make();
    expect(video.muted).toBe(true);
    expect(video.autoplay).toBe(true);
    expect(video.setAttribute).toHaveBeenCalledWith('playsinline', '');
    expect(needKey).toHaveBeenCalledOnce();
  });

  it('ignores frames until the muxer exists and until a key frame arrives', async () => {
    const early = new MseRenderer(video, needKey, async () => muxer as never);
    early.configure();
    early.feed(packet(PacketFlags.KeyFrame)); // muxer not ready yet
    expect(muxer.feed).not.toHaveBeenCalled();

    const r = await make();
    r.feed(packet(0));
    expect(muxer.feed).not.toHaveBeenCalled();
  });

  it('feeds key frames with the codec config prepended, then deltas as they are', async () => {
    const r = await make();
    r.feed(packet(PacketFlags.CodecConfig, 0, SPS));
    r.feed(packet(PacketFlags.KeyFrame, 1, Uint8Array.of(1, 2)));
    r.feed(packet(0, 2, Uint8Array.of(3)));
    expect(Array.from(muxer.feed.mock.calls[0][0].video)).toEqual([...SPS, 1, 2]);
    expect(Array.from(muxer.feed.mock.calls[1][0].video)).toEqual([3]);
    expect(r.stats.framesRendered).toBe(2);
  });

  it('a muxer error drops the frame and asks for a key frame', async () => {
    const r = await make();
    needKey.mockClear();
    muxer.feed.mockImplementation(() => { throw new Error('buffer full'); });
    r.feed(packet(PacketFlags.KeyFrame));
    expect(r.stats.framesDropped).toBe(1);
    expect(needKey).toHaveBeenCalledOnce();
    muxer.feed.mockImplementation(() => undefined);
    r.feed(packet(0)); // waiting for a key frame again
    expect(muxer.feed).toHaveBeenCalledTimes(1);
  });

  it('keeps playback at the live edge and running', async () => {
    await make();
    video.currentTime = 2; // 8 s behind the buffer end
    vi.advanceTimersByTime(1000);
    expect(video.currentTime).toBeCloseTo(9.95);
    expect(video.play).toHaveBeenCalled();
  });

  it('does not seek when already near the live edge', async () => {
    await make();
    video.currentTime = 9.9;
    Object.defineProperty(video, 'paused', { value: false });
    vi.advanceTimersByTime(1000);
    expect(video.currentTime).toBe(9.9);
  });

  it('reports unsupported when the muxer cannot be created', async () => {
    const unsupported = vi.fn();
    const r = new MseRenderer(video, needKey, async () => { throw new Error('no MSE'); });
    r.onUnsupported = unsupported;
    r.configure();
    await Promise.resolve();
    await Promise.resolve();
    expect(unsupported).toHaveBeenCalledOnce();
  });

  it('dispose destroys the muxer, also when it finishes loading after disposal', async () => {
    const r = await make();
    r.dispose();
    expect(muxer.destroy).toHaveBeenCalledOnce();
    r.feed(packet(PacketFlags.KeyFrame));
    expect(muxer.feed).not.toHaveBeenCalled();

    const late = { feed: vi.fn(), destroy: vi.fn() };
    const r2 = new MseRenderer(video, needKey, async () => late as never);
    r2.configure();
    r2.dispose();
    await Promise.resolve();
    await Promise.resolve();
    expect(late.destroy).toHaveBeenCalled();
  });
});

describe('capability detection', () => {
  it('detects WebCodecs, MediaSource and overall support from a scope', () => {
    expect(webCodecsAvailable({ VideoDecoder: function () {}, EncodedVideoChunk: function () {} })).toBe(true);
    expect(webCodecsAvailable({ VideoDecoder: function () {} })).toBe(false);
    expect(mseAvailable({ MediaSource: function () {} })).toBe(true);
    expect(mseAvailable({})).toBe(false);
    expect(videoSupported({ MediaSource: function () {} })).toBe(true);
    expect(videoSupported({})).toBe(false);
  });
});

describe('VideoPipeline', () => {
  class FakeDecoder {
    static throwOnConfigure = false;
    static isConfigSupported = vi.fn(async () => ({ supported: true }));
    state = 'unconfigured';
    decodeQueueSize = 0;
    constructor(readonly init: unknown) {}
    configure(): void { if (FakeDecoder.throwOnConfigure) throw new Error('x'); this.state = 'configured'; }
    decode(): void {}
    close(): void { this.state = 'closed'; }
  }

  let pipeline: VideoPipeline;
  let canvas: HTMLCanvasElement;
  let needKey: Mock<() => void>;
  let kinds: string[];

  beforeEach(() => {
    FakeDecoder.throwOnConfigure = false;
    vi.stubGlobal('VideoDecoder', FakeDecoder);
    vi.stubGlobal('EncodedVideoChunk', class {});
    vi.stubGlobal('MediaSource', function () {});
    canvas = { width: 0, height: 0, getContext: () => ({ drawImage() {} }) } as unknown as HTMLCanvasElement;
    needKey = vi.fn<() => void>();
    kinds = [];
    pipeline = TestBed.inject(VideoPipeline);
  });

  afterEach(() => {
    pipeline.detach();
    vi.unstubAllGlobals();
  });

  const csd = (): Packet => packet(PacketFlags.CodecConfig, 0, SPS);

  it('attaching before Config builds nothing; configuring then builds a WebCodecs renderer', () => {
    pipeline.attach(canvas, fakeVideo(), needKey, (k) => kinds.push(k));
    expect(pipeline.kind).toBeNull();
    pipeline.configure(480, 1072);
    expect(pipeline.kind).toBe('webcodecs');
    expect(kinds).toEqual(['webcodecs']);
    expect(canvas.width).toBe(480);
  });

  it('Config arriving before the page mounts: attach builds, replays the codec config and asks for a key frame', () => {
    pipeline.configure(480, 1072); // no canvas yet
    pipeline.feed(csd());
    expect(pipeline.kind).toBeNull();
    pipeline.attach(canvas, fakeVideo(), needKey, (k) => kinds.push(k));
    expect(pipeline.kind).toBe('webcodecs');
    expect(needKey).toHaveBeenCalled();
  });

  it('falls back to MSE when WebCodecs rejects the stream, replaying the codec config', () => {
    pipeline.attach(canvas, fakeVideo(), needKey, (k) => kinds.push(k));
    pipeline.configure(480, 1072);
    FakeDecoder.throwOnConfigure = true;
    pipeline.feed(csd()); // WebCodecs renderer fails to configure -> unsupported -> MSE
    expect(pipeline.kind).toBe('mse');
    expect(kinds).toEqual(['webcodecs', 'mse']);
    expect(needKey).toHaveBeenCalled();
  });

  it('uses MSE directly when WebCodecs is missing', () => {
    vi.stubGlobal('VideoDecoder', undefined);
    pipeline.attach(canvas, fakeVideo(), needKey, (k) => kinds.push(k));
    pipeline.configure(480, 1072);
    expect(pipeline.kind).toBe('mse');
  });

  it('exposes empty stats before a renderer exists and detach clears it', () => {
    expect(pipeline.stats).toEqual({ framesRendered: 0, framesDropped: 0, decodeMs: 0 });
    pipeline.attach(canvas, fakeVideo(), needKey, () => undefined);
    pipeline.configure(10, 10);
    pipeline.detach();
    expect(pipeline.kind).toBeNull();
  });
});
