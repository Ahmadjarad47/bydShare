import { avcCodecString, prependConfig } from '../protocol/avc';
import { isCodecConfig, isKeyFrame, Packet } from '../protocol/packet';
import { Ema } from '../stats/stats-calculator';
import { KeyFrameGate } from './keyframe-gate';
import { RenderStats, VideoRenderer } from './video-renderer';

/** Above this many queued frames a delta frame is dropped (and a key frame requested) to keep latency low. */
export const MAX_DECODE_QUEUE = 3;
const DEFAULT_CODEC = 'avc1.42e01f';
const RING = 64;

export interface FrameScheduler {
  (callback: () => void): number;
}

/**
 * H.264 via WebCodecs, drawn straight to a 2D canvas. Only the newest decoded frame is kept: if a frame is
 * still waiting when the next one arrives it is dropped, so the picture never lags behind.
 * Hot path: no per-frame allocations beyond the browser's own chunk object.
 */
export class WebCodecsRenderer implements VideoRenderer {
  readonly kind = 'webcodecs' as const;
  readonly stats: RenderStats = { framesRendered: 0, framesDropped: 0, decodeMs: 0 };
  onUnsupported: (() => void) | null = null;

  private decoder: VideoDecoder | null = null;
  private csd: Uint8Array | null = null;
  private readonly gate = new KeyFrameGate();
  private pending: VideoFrame | null = null;
  private scheduled = 0;
  private disposed = false;
  private submitted = 0;
  private readonly ctx: CanvasRenderingContext2D | null;
  private readonly decodeEma = new Ema(0.2);
  private readonly submitPts = new Float64Array(RING);
  private readonly submitAt = new Float64Array(RING).fill(-1);

  constructor(
    private readonly canvas: HTMLCanvasElement,
    private readonly onNeedKeyFrame: () => void,
    private readonly schedule: FrameScheduler = (cb) => requestAnimationFrame(cb),
    private readonly cancelSchedule: (id: number) => void = (id) => cancelAnimationFrame(id),
    private readonly now: () => number = () => performance.now(),
  ) {
    this.ctx = canvas.getContext('2d', { alpha: false, desynchronized: true });
  }

  configure(width: number, height: number): void {
    if (this.canvas.width !== width) this.canvas.width = width;
    if (this.canvas.height !== height) this.canvas.height = height;
    // A new Config means a new encoder: start from a clean decoder once its codec config arrives.
    this.closeDecoder();
    this.csd = null;
    this.gate.reset();
  }

  feed(packet: Packet): void {
    if (this.disposed) return;
    if (isCodecConfig(packet)) {
      this.csd = packet.payload.slice();
      this.openDecoder();
      return;
    }
    const decoder = this.decoder;
    if (!decoder || decoder.state === 'closed') return;

    const key = isKeyFrame(packet);
    if (!this.gate.accept(key)) return; // wait for a key frame after a drop / (re)start
    if (!key && decoder.decodeQueueSize > MAX_DECODE_QUEUE) {
      this.stats.framesDropped++;
      if (this.gate.markLost()) this.onNeedKeyFrame();
      return;
    }

    // Parameter sets must be in-band with key frames for Annex B streams.
    const data = key && this.csd ? prependConfig(this.csd, packet.payload) : packet.payload;
    this.remember(packet.ptsUs);
    try {
      decoder.decode(new EncodedVideoChunk({ type: key ? 'key' : 'delta', timestamp: packet.ptsUs, data }));
    } catch {
      this.recover();
      return;
    }
  }

  dispose(): void {
    this.disposed = true;
    if (this.scheduled) this.cancelSchedule(this.scheduled);
    this.scheduled = 0;
    this.pending?.close();
    this.pending = null;
    this.closeDecoder();
  }

  private openDecoder(): void {
    this.closeDecoder();
    const codec = (this.csd && avcCodecString(this.csd)) ?? DEFAULT_CODEC;
    const config: VideoDecoderConfig = { codec, optimizeForLatency: true };
    try {
      this.decoder = new VideoDecoder({
        output: (frame) => this.onOutput(frame),
        error: () => this.recover(),
      });
      this.decoder.configure(config);
    } catch {
      this.decoder = null;
      this.onUnsupported?.();
      return;
    }
    this.gate.reset();
    void VideoDecoder.isConfigSupported(config).then(
      (result) => {
        if (!result.supported && !this.disposed) this.onUnsupported?.();
      },
      () => undefined,
    );
  }

  private closeDecoder(): void {
    const decoder = this.decoder;
    this.decoder = null;
    if (decoder && decoder.state !== 'closed') {
      try {
        decoder.close();
      } catch {
        // already closed
      }
    }
  }

  /** The decoder reported an error: rebuild it from the stored codec config and ask for a key frame. */
  private recover(): void {
    if (this.disposed) return;
    this.gate.reset();
    if (this.csd) this.openDecoder();
    this.onNeedKeyFrame();
  }

  private remember(ptsUs: number): void {
    const slot = this.submitted++ % RING;
    this.submitPts[slot] = ptsUs;
    this.submitAt[slot] = this.now();
  }

  private onOutput(frame: VideoFrame): void {
    if (this.disposed) {
      frame.close();
      return;
    }
    this.measure(frame.timestamp);
    if (this.pending) {
      this.pending.close(); // a newer frame replaces one that was never shown
      this.stats.framesDropped++;
    }
    this.pending = frame;
    if (!this.scheduled) this.scheduled = this.schedule(() => this.draw());
  }

  private measure(timestamp: number): void {
    for (let i = 0; i < RING; i++) {
      if (this.submitAt[i] >= 0 && this.submitPts[i] === timestamp) {
        this.stats.decodeMs = this.decodeEma.add(this.now() - this.submitAt[i]);
        this.submitAt[i] = -1;
        return;
      }
    }
  }

  private draw(): void {
    this.scheduled = 0;
    const frame = this.pending;
    this.pending = null;
    if (!frame) return;
    this.ctx?.drawImage(frame, 0, 0);
    frame.close();
    this.stats.framesRendered++;
  }
}
