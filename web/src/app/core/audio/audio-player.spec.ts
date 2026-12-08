import { TestBed } from '@angular/core/testing';
import { AUDIO_CONTEXT_FACTORY, AudioContextLike, AudioPlayer, ScriptProcessorLike } from './audio-player';

class FakeContext implements AudioContextLike {
  state = 'suspended';
  sampleRate = 48000;
  destination = {};
  processor: ScriptProcessorLike & { connected: unknown; disconnected: boolean } = {
    onaudioprocess: null, connected: null, disconnected: false,
    connect(d: unknown) { this.connected = d; },
    disconnect() { this.disconnected = true; },
  };
  closed = false;
  constructor(private readonly resumeTo: string = 'running') {}
  resume(): Promise<void> { this.state = this.resumeTo; return Promise.resolve(); }
  close(): Promise<void> { this.closed = true; return Promise.resolve(); }
  createScriptProcessor(): ScriptProcessorLike { return this.processor; }
}

function pcm(frames: number, value: number, aligned = true): Uint8Array {
  const view = new Int16Array(frames * 2).fill(value);
  if (aligned) return new Uint8Array(view.buffer);
  const padded = new Uint8Array(view.byteLength + 1);
  padded.set(new Uint8Array(view.buffer), 1);
  return padded.subarray(1); // odd byteOffset
}

function run(ctx: FakeContext, frames: number): [Float32Array, Float32Array] {
  const l = new Float32Array(frames);
  const r = new Float32Array(frames);
  ctx.processor.onaudioprocess!({ outputBuffer: { getChannelData: (c) => (c === 0 ? l : r) } });
  return [l, r];
}

describe('AudioPlayer', () => {
  let ctx: FakeContext;
  let player: AudioPlayer;

  const create = (context: FakeContext | (() => never)) => {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      providers: [{ provide: AUDIO_CONTEXT_FACTORY, useValue: typeof context === 'function' ? context : () => context }],
    });
    player = TestBed.inject(AudioPlayer);
  };

  beforeEach(() => {
    ctx = new FakeContext();
    create(ctx);
  });

  it('is disabled until enable() is called from a gesture; early packets are dropped', () => {
    expect(player.enabled()).toBe(false);
    player.push(pcm(480, 1000));
    expect(player.bufferedMs).toBe(0);
  });

  it('enable() builds the graph, resumes, and flips enabled', async () => {
    await player.enable();
    expect(player.enabled()).toBe(true);
    expect(ctx.processor.connected).toBe(ctx.destination);
  });

  it('enable() twice reuses the same graph', async () => {
    await player.enable();
    const processor = ctx.processor.onaudioprocess;
    await player.enable();
    expect(ctx.processor.onaudioprocess).toBe(processor);
  });

  it('stays disabled when the browser keeps the context suspended', async () => {
    ctx = new FakeContext('suspended');
    create(ctx);
    await player.enable();
    expect(player.enabled()).toBe(false);
  });

  it('a failing AudioContext is swallowed: audio is optional', async () => {
    create(() => { throw new Error('no audio'); });
    await expect(player.enable()).resolves.toBeUndefined();
    expect(player.enabled()).toBe(false);
  });

  it('buffers pushed PCM and plays it once primed (50 ms)', async () => {
    await player.enable();
    for (let i = 0; i < 4; i++) player.push(pcm(480, 16384)); // 40 ms
    const [silentL] = run(ctx, 480);
    expect(silentL.every((v) => v === 0)).toBe(true);

    player.push(pcm(480, 16384)); // 50 ms: primed
    const [l, r] = run(ctx, 480);
    expect(l[0]).toBeCloseTo(0.5);
    expect(r[479]).toBeCloseTo(0.5);
  });

  it('decodes little-endian PCM at an unaligned offset', async () => {
    await player.enable();
    for (let i = 0; i < 6; i++) player.push(pcm(480, -16384, false));
    const [l] = run(ctx, 480);
    expect(l[0]).toBeCloseTo(-0.5);
  });

  it('ignores packets too small to hold a frame', async () => {
    await player.enable();
    player.push(new Uint8Array(2));
    expect(player.bufferedMs).toBe(0);
  });

  it('bounds latency: a flood is trimmed back towards the target', async () => {
    await player.enable();
    for (let i = 0; i < 40; i++) player.push(pcm(480, 100)); // 400 ms offered
    expect(player.bufferedMs).toBeLessThanOrEqual(160);
  });

  it('flush discards buffered audio', async () => {
    await player.enable();
    for (let i = 0; i < 6; i++) player.push(pcm(480, 1));
    player.flush();
    expect(player.bufferedMs).toBe(0);
  });

  it('dispose tears everything down', async () => {
    await player.enable();
    player.dispose();
    expect(ctx.processor.disconnected).toBe(true);
    expect(ctx.closed).toBe(true);
    expect(player.enabled()).toBe(false);
  });
});
