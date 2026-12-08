import { Packet, PacketFlags, PacketType } from '../protocol/packet';
import { MseRenderer } from './mse-renderer';

const frame = (flags: number, ptsUs: number): Packet => ({ type: PacketType.Video, flags, ptsUs, payload: Uint8Array.of(1) });

function setup(video: Partial<HTMLVideoElement> = {}) {
  vi.useFakeTimers();
  const muxer = { feed: vi.fn(), destroy: vi.fn() };
  const element = {
    muted: false, autoplay: false, paused: false, currentTime: 0, readyState: 4,
    buffered: { length: 1, start: () => 0, end: () => 10 },
    setAttribute: vi.fn(), play: vi.fn(async () => undefined),
    ...video,
  } as unknown as HTMLVideoElement;
  const renderer = new MseRenderer(element, () => undefined, async () => muxer as never);
  renderer.configure();
  return { renderer, muxer, element };
}

describe('MseRenderer frame timing (regression: fixed 60 fps duration caused underruns)', () => {
  afterEach(() => vi.useRealTimers());

  it('feeds the real spacing between frames: 30 fps, then a static screen at ~10 fps', async () => {
    const { renderer, muxer } = setup();
    await Promise.resolve();
    await Promise.resolve();

    renderer.feed(frame(PacketFlags.KeyFrame, 0));
    renderer.feed(frame(0, 33_333));
    renderer.feed(frame(0, 66_666));
    renderer.feed(frame(0, 166_666)); // static screen: 100 ms later

    const durations = muxer.feed.mock.calls.map((c) => c[0].duration);
    expect(durations[0]).toBe(33); // first frame: default
    expect(durations[1]).toBeCloseTo(33.3, 1);
    expect(durations[2]).toBeCloseTo(33.3, 1);
    expect(durations[3]).toBeCloseTo(100, 0);
  });

  it('keeps the previous duration when a timestamp does not advance', async () => {
    const { renderer, muxer } = setup();
    await Promise.resolve();
    await Promise.resolve();
    renderer.feed(frame(PacketFlags.KeyFrame, 0));
    renderer.feed(frame(0, 20_000));
    renderer.feed(frame(0, 20_000)); // repeated timestamp
    expect(muxer.feed.mock.calls[2][0].duration).toBeCloseTo(20);
  });

  it('live-edge keeper recovers from an underrun (stalled with data ahead)', async () => {
    const { element } = setup({ currentTime: 9.6, readyState: 2, buffered: { length: 1, start: () => 0, end: () => 9.9 } as never });
    await Promise.resolve();
    await Promise.resolve();
    vi.advanceTimersByTime(1000);
    expect(element.currentTime).toBeCloseTo(9.85);
  });

  it('live-edge keeper skips a gap in the buffer', async () => {
    const ranges = [[0, 5], [5.3, 5.4]];
    const { element } = setup({
      currentTime: 5.1,
      buffered: { length: 2, start: (i: number) => ranges[i][0], end: (i: number) => ranges[i][1] } as never,
    });
    await Promise.resolve();
    await Promise.resolve();
    vi.advanceTimersByTime(1000);
    expect(element.currentTime).toBe(5.3);
  });
});
