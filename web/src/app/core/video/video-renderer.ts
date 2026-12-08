import { Packet } from '../protocol/packet';

export interface RenderStats {
  /** Frames handed to the screen. */
  framesRendered: number;
  /** Frames discarded because they were late or the decoder was backed up. */
  framesDropped: number;
  /** Smoothed time from submitting a frame to the decoder until it comes out (ms). */
  decodeMs: number;
}

/** Decodes H.264 Annex B packets and shows them. Implementations: WebCodecs (preferred) and MSE (fallback). */
export interface VideoRenderer {
  readonly kind: 'webcodecs' | 'mse';
  readonly stats: RenderStats;
  /** Called when the renderer cannot decode this stream at all (the pipeline may switch implementation). */
  onUnsupported: (() => void) | null;
  configure(width: number, height: number): void;
  /** Codec-config, key and delta packets, in order. */
  feed(packet: Packet): void;
  dispose(): void;
}
