/** Letterbox placement and touch mapping (port of BydShare.Core Letterbox / TouchMapper / MoveThrottle). */

export type DisplayMode = 'auto' | 'fit' | 'fill' | 'stretch';

export const DISPLAY_MODES: readonly DisplayMode[] = ['auto', 'fit', 'fill', 'stretch'];

/** 'auto' fills the screen (no bars, no distortion) when at most this share of the picture would be cropped. */
export const AUTO_MAX_CROP = 0.25;

/**
 * Resolves 'auto' for the current screen and picture: 'fill' when the shapes are close (e.g. a landscape phone on
 * a wide car screen: full screen, edges cropped slightly), otherwise 'fit' (e.g. a portrait phone on a wide screen,
 * where filling would hide most of the picture). Other modes are returned unchanged. Never distorts.
 */
export function resolveMode(
  mode: DisplayMode, containerW: number, containerH: number, videoW: number, videoH: number,
): Exclude<DisplayMode, 'auto'> {
  if (mode !== 'auto') return mode;
  if (containerW <= 0 || containerH <= 0 || videoW <= 0 || videoH <= 0) return 'fill';
  const screen = containerW / containerH;
  const picture = videoW / videoH;
  const crop = 1 - Math.min(screen, picture) / Math.max(screen, picture);
  return crop <= AUTO_MAX_CROP ? 'fill' : 'fit';
}

export interface Rect {
  x: number;
  y: number;
  width: number;
  height: number;
}

/** The rect the video occupies in container coordinates (may extend past the container for 'fill'). */
export function placeVideo(mode: DisplayMode, containerW: number, containerH: number, videoW: number, videoH: number): Rect {
  const whole: Rect = { x: 0, y: 0, width: Math.max(containerW, 0), height: Math.max(containerH, 0) };
  mode = resolveMode(mode, containerW, containerH, videoW, videoH);
  if (containerW <= 0 || containerH <= 0 || videoW <= 0 || videoH <= 0 || mode === 'stretch') return whole;

  const sx = containerW / videoW;
  const sy = containerH / videoH;
  const scale = mode === 'fill' ? Math.max(sx, sy) : Math.min(sx, sy);
  const width = videoW * scale;
  const height = videoH * scale;
  return { x: (containerW - width) / 2, y: (containerH - height) / 2, width, height };
}

/** Reusable output for {@link mapTouch} so the pointer path allocates nothing. */
export interface NormalizedPoint {
  x: number;
  y: number;
}

/**
 * Maps a point in container pixels to 0..1 over the video for any display mode. Returns false when the point
 * is outside the visible video (the output is then clamped to the nearest edge).
 */
export function mapTouch(
  px: number, py: number, containerW: number, containerH: number,
  videoW: number, videoH: number, mode: DisplayMode, out: NormalizedPoint,
): boolean {
  const r = placeVideo(mode, containerW, containerH, videoW, videoH);
  if (r.width <= 0 || r.height <= 0) {
    out.x = 0;
    out.y = 0;
    return false;
  }
  const nx = (px - r.x) / r.width;
  const ny = (py - r.y) / r.height;
  const inRect = nx >= 0 && nx <= 1 && ny >= 0 && ny <= 1;
  const inContainer = px >= 0 && px <= containerW && py >= 0 && py <= containerH;
  out.x = Math.min(1, Math.max(0, nx));
  out.y = Math.min(1, Math.max(0, ny));
  return inRect && inContainer;
}

/** Drops events that arrive faster than the minimum interval (timestamps in milliseconds). */
export class MoveThrottle {
  private last = Number.NEGATIVE_INFINITY;

  constructor(private readonly minIntervalMs: number) {}

  allow(nowMs: number): boolean {
    if (nowMs - this.last < this.minIntervalMs) return false;
    this.last = nowMs;
    return true;
  }

  reset(): void {
    this.last = Number.NEGATIVE_INFINITY;
  }
}
