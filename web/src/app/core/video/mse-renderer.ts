import type JMuxer from '../../../vendor/jmuxer.min.js';
import { prependConfig } from '../protocol/avc';
import { isCodecConfig, isKeyFrame, Packet } from '../protocol/packet';
import { RenderStats, VideoRenderer } from './video-renderer';

export type MuxerFactory = (video: HTMLVideoElement) => Promise<JMuxer>;

/** Loaded lazily so the muxer is only downloaded on browsers without WebCodecs. */
export const defaultMuxerFactory: MuxerFactory = async (video) => {
  const { default: Muxer } = await import('../../../vendor/jmuxer.min.js');
  return new Muxer({ node: video, mode: 'video', flushingTime: 0, fps: 60, debug: false, clearBuffer: true });
};

const LIVE_EDGE_CHECK_MS = 1000;
const MAX_LAG_SECONDS = 0.4;
const FRAME_DURATION_MS = 1000 / 60;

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
  private needKey = true;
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
    this.needKey = true;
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
    if (this.needKey && !key) return;
    const data = key && this.csd ? prependConfig(this.csd, packet.payload) : packet.payload;
    try {
      muxer.feed({ video: data, duration: FRAME_DURATION_MS });
      this.stats.framesRendered++;
      if (key) this.needKey = false;
    } catch {
      this.stats.framesDropped++;
      this.needKey = true;
      this.onNeedKeyFrame();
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

  /** Jump forward when the buffer has grown, and make sure playback is running. */
  private keepLive(): void {
    const v = this.video;
    if (v.buffered.length > 0) {
      const end = v.buffered.end(v.buffered.length - 1);
      if (end - v.currentTime > MAX_LAG_SECONDS) v.currentTime = end - 0.05;
    }
    if (v.paused) void v.play().catch(() => undefined);
  }
}
