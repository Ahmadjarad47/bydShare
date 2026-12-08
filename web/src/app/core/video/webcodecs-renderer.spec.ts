import type { Mock } from 'vitest';
import { Packet, PacketFlags, PacketType } from '../protocol/packet';
import { MAX_DECODE_QUEUE, WebCodecsRenderer } from './webcodecs-renderer';

const SPS = Uint8Array.of(0, 0, 0, 1, 0x67, 0x64, 0x00, 0x2a, 0xac, 0xd9, 0, 0, 0, 1, 0x68, 0xee, 0x3c, 0x80);

class FakeDecoder {
  static instances: FakeDecoder[] = [];
  static throwOnConfigure = false;
  static supported = true;
  static isConfigSupported = vi.fn(async () => ({ supported: FakeDecoder.supported }));

  state = 'unconfigured';
  decodeQueueSize = 0;
  config: { codec: string; optimizeForLatency?: boolean } | null = null;
  chunks: { type: string; timestamp: number; data: Uint8Array }[] = [];
  closed = false;
  throwOnDecode = false;

  constructor(readonly init: { output: (f: unknown) => void; error: (e: unknown) => void }) {
    FakeDecoder.instances.push(this);
  }
  configure(config: { codec: string }): void {
    if (FakeDecoder.throwOnConfigure) throw new Error('unsupported');
    this.config = config;
    this.state = 'configured';
  }
  decode(chunk: { type: string; timestamp: number; data: Uint8Array }): void {
    if (this.throwOnDecode) throw new Error('decode failed');
    this.chunks.push(chunk);
  }
  close(): void {
    this.closed = true;
    this.state = 'closed';
  }
}

class FakeChunk {
  constructor(init: { type: string; timestamp: number; data: Uint8Array }) {
    Object.assign(this, init);
  }
}

const packet = (flags: number, ptsUs: number, payload: Uint8Array = Uint8Array.of(9, 9)): Packet => ({
  type: PacketType.Video, flags, ptsUs, payload,
});
const csd = (): Packet => packet(PacketFlags.CodecConfig, 0, SPS);
const frame = (timestamp: number) => ({ timestamp, close: vi.fn() });

describe('WebCodecsRenderer', () => {
  let ctx: { drawImage: ReturnType<typeof vi.fn> };
  let canvas: HTMLCanvasElement;
  let needKey: Mock<() => void>;
  let frames: (() => void)[];
  let clock: number;
  let renderer: WebCodecsRenderer;

  const decoder = (): FakeDecoder => FakeDecoder.instances.at(-1)!;
  const flushFrame = (): void => frames.shift()?.();

  beforeEach(() => {
    FakeDecoder.instances = [];
    FakeDecoder.throwOnConfigure = false;
    FakeDecoder.supported = true;
    vi.stubGlobal('VideoDecoder', FakeDecoder);
    vi.stubGlobal('EncodedVideoChunk', FakeChunk);
    ctx = { drawImage: vi.fn() };
    canvas = { width: 0, height: 0, getContext: () => ctx } as unknown as HTMLCanvasElement;
    needKey = vi.fn<() => void>();
    frames = [];
    clock = 0;
    renderer = new WebCodecsRenderer(canvas, needKey, (cb) => frames.push(cb), () => undefined, () => clock);
    renderer.configure(480, 1072);
  });

  afterEach(() => vi.unstubAllGlobals());

  it('configure sizes the canvas', () => {
    expect([canvas.width, canvas.height]).toEqual([480, 1072]);
  });

  it('opens the decoder from the codec-config packet using the SPS codec string', () => {
    renderer.feed(csd());
    expect(decoder().config).toEqual({ codec: 'avc1.64002a', optimizeForLatency: true });
  });

  it('falls back to a default codec string when the SPS is missing', () => {
    renderer.feed(packet(PacketFlags.CodecConfig, 0, Uint8Array.of(1, 2, 3)));
    expect(decoder().config!.codec).toBe('avc1.42e01f');
  });

  it('ignores video before the codec config, and delta frames before the first key frame', () => {
    renderer.feed(packet(PacketFlags.KeyFrame, 1));
    expect(FakeDecoder.instances.length).toBe(0);
    renderer.feed(csd());
    renderer.feed(packet(0, 2));
    expect(decoder().chunks.length).toBe(0);
  });

  it('prepends the codec config to key frames and sends deltas untouched', () => {
    renderer.feed(csd());
    renderer.feed(packet(PacketFlags.KeyFrame, 10, Uint8Array.of(7, 8)));
    renderer.feed(packet(0, 20, Uint8Array.of(5)));

    const [key, delta] = decoder().chunks;
    expect(key.type).toBe('key');
    expect(Array.from(key.data)).toEqual([...SPS, 7, 8]);
    expect(key.timestamp).toBe(10);
    expect(delta.type).toBe('delta');
    expect(Array.from(delta.data)).toEqual([5]);
  });

  it('drops a delta frame when the decoder is backed up, then waits for a key frame', () => {
    renderer.feed(csd());
    renderer.feed(packet(PacketFlags.KeyFrame, 1));
    decoder().decodeQueueSize = MAX_DECODE_QUEUE + 1;
    renderer.feed(packet(0, 2));
    expect(needKey).toHaveBeenCalledOnce();
    expect(renderer.stats.framesDropped).toBe(1);

    decoder().decodeQueueSize = 0;
    renderer.feed(packet(0, 3)); // still waiting for a key frame
    expect(decoder().chunks.length).toBe(1);
    renderer.feed(packet(PacketFlags.KeyFrame, 4));
    renderer.feed(packet(0, 5));
    expect(decoder().chunks.length).toBe(3);
  });

  it('shows only the newest frame: older pending frames are closed and counted as dropped', () => {
    renderer.feed(csd());
    const a = frame(1);
    const b = frame(2);
    decoder().init.output(a);
    decoder().init.output(b);
    expect(a.close).toHaveBeenCalled();
    expect(renderer.stats.framesDropped).toBe(1);

    flushFrame();
    expect(ctx.drawImage).toHaveBeenCalledOnce();
    expect(ctx.drawImage.mock.calls[0][0]).toBe(b);
    expect(b.close).toHaveBeenCalled();
    expect(renderer.stats.framesRendered).toBe(1);
  });

  it('schedules one draw per burst of outputs', () => {
    renderer.feed(csd());
    decoder().init.output(frame(1));
    decoder().init.output(frame(2));
    expect(frames.length).toBe(1);
  });

  it('measures decode time from submit to output (smoothed)', () => {
    renderer.feed(csd());
    clock = 100;
    renderer.feed(packet(PacketFlags.KeyFrame, 111));
    clock = 107;
    decoder().init.output(frame(111));
    expect(renderer.stats.decodeMs).toBe(7);
  });

  it('a decoder error rebuilds the decoder and asks for a key frame', () => {
    renderer.feed(csd());
    const first = decoder();
    first.init.error(new Error('bad data'));
    expect(FakeDecoder.instances.length).toBe(2);
    expect(first.closed).toBe(true);
    expect(needKey).toHaveBeenCalled();
    renderer.feed(packet(0, 5)); // new decoder needs a key frame first
    expect(decoder().chunks.length).toBe(0);
  });

  it('a throwing decode() is recovered the same way', () => {
    renderer.feed(csd());
    decoder().throwOnDecode = true;
    renderer.feed(packet(PacketFlags.KeyFrame, 1));
    expect(needKey).toHaveBeenCalled();
    expect(FakeDecoder.instances.length).toBe(2);
  });

  it('reports unsupported when configure throws or the config is not supported', async () => {
    const unsupported = vi.fn();
    renderer.onUnsupported = unsupported;
    FakeDecoder.throwOnConfigure = true;
    renderer.feed(csd());
    expect(unsupported).toHaveBeenCalledOnce();

    FakeDecoder.throwOnConfigure = false;
    FakeDecoder.supported = false;
    renderer.feed(csd());
    await Promise.resolve();
    await Promise.resolve();
    expect(unsupported).toHaveBeenCalledTimes(2);
  });

  it('a new Config resets the decoder; frames wait for the new codec config', () => {
    renderer.feed(csd());
    const first = decoder();
    renderer.configure(1280, 720);
    expect(first.closed).toBe(true);
    expect([canvas.width, canvas.height]).toEqual([1280, 720]);
    renderer.feed(packet(PacketFlags.KeyFrame, 1));
    expect(FakeDecoder.instances.length).toBe(1);
  });

  it('dispose closes pending frames and the decoder; later input is ignored', () => {
    renderer.feed(csd());
    const pending = frame(1);
    decoder().init.output(pending);
    renderer.dispose();
    expect(pending.close).toHaveBeenCalled();
    expect(decoder().closed).toBe(true);
    renderer.feed(csd());
    expect(FakeDecoder.instances.length).toBe(1);
    const late = frame(2);
    decoder().init.output(late);
    expect(late.close).toHaveBeenCalled();
  });
});
