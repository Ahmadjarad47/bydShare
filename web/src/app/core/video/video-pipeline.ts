import { Injectable } from '@angular/core';
import { Packet, isCodecConfig } from '../protocol/packet';
import { MseRenderer } from './mse-renderer';
import { RenderStats, VideoRenderer } from './video-renderer';
import { WebCodecsRenderer } from './webcodecs-renderer';

export type RendererKind = VideoRenderer['kind'];

export function webCodecsAvailable(scope: Record<string, unknown> = globalThis as unknown as Record<string, unknown>): boolean {
  return typeof scope['VideoDecoder'] === 'function' && typeof scope['EncodedVideoChunk'] === 'function';
}

export function mseAvailable(scope: Record<string, unknown> = globalThis as unknown as Record<string, unknown>): boolean {
  return typeof scope['MediaSource'] === 'function';
}

/** Whether this browser can show the stream at all. */
export function videoSupported(scope?: Record<string, unknown>): boolean {
  return webCodecsAvailable(scope) || mseAvailable(scope);
}

const NO_STATS: RenderStats = { framesRendered: 0, framesDropped: 0, decodeMs: 0 };

/**
 * Owns the active renderer. Prefers WebCodecs; if it is missing or the decoder rejects the stream, switches to
 * the MSE fallback and replays the stored codec config so the stream continues without a reconnect.
 */
@Injectable({ providedIn: 'root' })
export class VideoPipeline {
  private canvas: HTMLCanvasElement | null = null;
  private video: HTMLVideoElement | null = null;
  private renderer: VideoRenderer | null = null;
  private width = 0;
  private height = 0;
  private csdPacket: Packet | null = null;
  private needKeyFrame: () => void = () => undefined;
  private onKindChange: ((kind: RendererKind) => void) | null = null;

  get kind(): RendererKind | null {
    return this.renderer?.kind ?? null;
  }

  get stats(): RenderStats {
    return this.renderer?.stats ?? NO_STATS;
  }

  /** The page gives us its canvas (WebCodecs) and hidden video element (MSE). */
  attach(
    canvas: HTMLCanvasElement,
    video: HTMLVideoElement,
    needKeyFrame: () => void,
    onKindChange: (kind: RendererKind) => void,
  ): void {
    this.canvas = canvas;
    this.video = video;
    this.needKeyFrame = needKeyFrame;
    this.onKindChange = onKindChange;
    // The page mounts after the Config / codec-config packets arrived: build now and replay the codec config.
    if (this.width > 0) {
      this.build();
      if (this.csdPacket) this.renderer?.feed(this.csdPacket);
      this.needKeyFrame();
    }
  }

  detach(): void {
    this.renderer?.dispose();
    this.renderer = null;
    this.canvas = this.video = null;
    this.onKindChange = null;
  }

  configure(width: number, height: number): void {
    this.width = width;
    this.height = height;
    this.csdPacket = null; // a new Config means a new encoder: its codec config follows
    this.build();
  }

  private build(): void {
    this.renderer?.dispose();
    this.renderer = this.create(webCodecsAvailable() ? 'webcodecs' : 'mse');
    this.renderer?.configure(this.width, this.height);
    if (this.renderer) this.onKindChange?.(this.renderer.kind);
  }

  feed(packet: Packet): void {
    if (isCodecConfig(packet)) this.csdPacket = { ...packet, payload: packet.payload.slice() };
    this.renderer?.feed(packet);
  }

  private create(kind: RendererKind): VideoRenderer | null {
    const renderer =
      kind === 'webcodecs' && this.canvas
        ? new WebCodecsRenderer(this.canvas, () => this.needKeyFrame())
        : this.video
          ? new MseRenderer(this.video, () => this.needKeyFrame())
          : null;
    if (renderer && renderer.kind === 'webcodecs') renderer.onUnsupported = () => this.fallBackToMse();
    return renderer;
  }

  private fallBackToMse(): void {
    if (this.renderer?.kind === 'mse' || !this.video || !mseAvailable()) return;
    this.renderer?.dispose();
    this.renderer = this.create('mse');
    this.renderer?.configure(this.width, this.height);
    if (this.csdPacket) this.renderer?.feed(this.csdPacket);
    if (this.renderer) this.onKindChange?.(this.renderer.kind);
    this.needKeyFrame();
  }
}
