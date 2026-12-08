export const MIN_FRAME_MS = 1;
export const MAX_FRAME_MS = 200;
export const DEFAULT_FRAME_MS = 33;

/**
 * Real duration of a frame from presentation timestamps (microseconds). The phone's frame rate varies (60 fps
 * when scrolling, ~10 fps on a static screen), so a fixed duration makes the MSE player underrun or run ahead.
 * Falls back to `fallbackMs` for the first frame or non-increasing timestamps; clamped to 1..200 ms.
 */
export function frameDurationMs(previousPtsUs: number | null, ptsUs: number, fallbackMs = DEFAULT_FRAME_MS): number {
  if (previousPtsUs === null) return fallbackMs;
  const delta = (ptsUs - previousPtsUs) / 1000;
  if (!(delta > 0)) return fallbackMs;
  return Math.min(MAX_FRAME_MS, Math.max(MIN_FRAME_MS, delta));
}

export interface BufferedRange {
  start: number;
  end: number;
}

/** Playhead distance from the newest buffered data that we tolerate before jumping forward (seconds). */
export const MAX_LAG_SECONDS = 0.4;
const EDGE_MARGIN = 0.05;
const STALL_MIN_AHEAD = 0.1;
const HAVE_FUTURE_DATA = 3;

/**
 * Where the playhead should jump to keep a live MSE stream at its edge, or null to leave it alone.
 * Handles lag (buffer grew), a playhead stranded in a gap, and stalls where data exists ahead.
 */
export function liveEdgeTarget(currentTime: number, ranges: readonly BufferedRange[], readyState: number): number | null {
  if (ranges.length === 0) return null;
  const last = ranges[ranges.length - 1];
  const edge = last.end - EDGE_MARGIN;

  if (currentTime > last.end) return edge; // ahead of everything buffered
  if (last.end - currentTime > MAX_LAG_SECONDS) return edge; // too far behind
  const inside = ranges.some((r) => currentTime >= r.start && currentTime <= r.end);
  if (!inside) return last.start; // stranded in a gap before the newest data
  if (readyState < HAVE_FUTURE_DATA && last.end - currentTime > STALL_MIN_AHEAD) return edge; // stalled with data ahead
  return null;
}
