import type JMuxer from '../../../vendor/jmuxer.min.js';
import { prependConfig } from '../protocol/avc';
import { isCodecConfig, isKeyFrame, Packet } from '../protocol/packet';
import { DEFAULT_FRAME_MS, BufferedRange, frameDurationMs, liveEdgeTarget } from './frame-timing';
import { KeyFrameGate } from './keyframe-gate';
import { RenderStats, VideoRenderer } from './video-renderer';

export type MuxerFactory = (video: HTMLVideoElement) => Promise<JMuxer>;

/** Loaded lazily so the muxer is only downloaded on browsers without WebCodecs. */
export const defaultMuxerFactory: MuxerFactory = async (video) => {
  const { default: Muxer } = await import('../../../vendor/jmuxer.min.js');
  return new Muxer({ node: video, mode: 'video', flushingTime: 0, fps: 60, debug: false, clearBuffer: true });
};

const LIVE_EDGE_CHECK_MS = 1000;

/**
 * Fallback for browsers without WebCodecs: remuxes the Annex B stream into a MediaSource through jmuxer
 * and keeps the playhead at the live edge. Higher latency than WebCodecs, but works almost everywhere.
 */
export class MseRenderer implements VideoRenderer {
  readonly kind = 'mse' as const;
  readonly stats: RenderStats = { framesRendered: 0, framesDropped: 0, decodeMs: 0 };
  onUnsupported: (() => void) | null = null;

  private muxer: JMuxer | null = null;
  private csd: Uint8Array | null = null;
  private readonly gate = new KeyFrameGate();
  private lastPtsUs: number | null = null;
  private lastDurationMs = DEFAULT_FRAME_MS;
  private disposed = false;
  private liveEdgeTimer: ReturnType<typeof setInterval> | undefined;

  constructor(
    private readonly video: HTMLVideoElement,
    private readonly onNeedKeyFrame: () => void,
    private readonly factory: MuxerFactory = defaultMuxerFactory,
  ) {}

  configure(): void {
    this.destroyMuxer();
    this.csd = null;
    this.gate.reset();
    this.lastPtsUs = null;
    this.video.muted = true;
    this.video.autoplay = true;
    this.video.setAttribute('playsinline', '');
    void this.factory(this.video).then(
      (muxer) => {
        if (this.disposed) {
          muxer.destroy();
          return;
        }
        this.muxer = muxer;
        this.liveEdgeTimer = setInterval(() => this.keepLive(), LIVE_EDGE_CHECK_MS);
        this.onNeedKeyFrame(); // frames sent before the muxer was ready were lost
      },
      () => this.onUnsupported?.(),
    );
  }

  feed(packet: Packet): void {
    if (this.disposed) return;
    if (isCodecConfig(packet)) {
      this.csd = packet.payload.slice();
      return;
    }
    const muxer = this.muxer;
    if (!muxer) return;

    const key = isKeyFrame(packet);
    if (!this.gate.accept(key)) return;
    const data = key && this.csd ? prependConfig(this.csd, packet.payload) : packet.payload;
    // The phone sends 60 fps when scrolling but ~10 fps on a static screen: use the real frame spacing.
    const duration = frameDurationMs(this.lastPtsUs, packet.ptsUs, this.lastDurationMs);
    this.lastPtsUs = packet.ptsUs;
    this.lastDurationMs = duration;
    try {
      muxer.feed({ video: data, duration });
      this.stats.framesRendered++;
    } catch {
      this.stats.framesDropped++;
      if (this.gate.markLost()) this.onNeedKeyFrame();
    }
  }

  dispose(): void {
    this.disposed = true;
    this.destroyMuxer();
  }

  private destroyMuxer(): void {
    clearInterval(this.liveEdgeTimer);
    this.liveEdgeTimer = undefined;
    try {
      this.muxer?.destroy();
    } catch {
      // already torn down
    }
    this.muxer = null;
  }

  /** Jump to the live edge when lagging, stranded in a gap or stalled, and make sure playback is running. */
  private keepLive(): void {
    const v = this.video;
    const ranges: BufferedRange[] = [];
    for (let i = 0; i < v.buffered.length; i++) ranges.push({ start: v.buffered.start(i), end: v.buffered.end(i) });
    const target = liveEdgeTarget(v.currentTime, ranges, v.readyState);
    if (target !== null) v.currentTime = target;
    if (v.paused) void v.play().catch(() => undefined);
  }
}
