export interface SessionStats {
  fps: number;
  bitrateKbps: number;
  rttMs: number;
  droppedFrames: number;
  decodeMs: number;
}

export const EMPTY_STATS: SessionStats = { fps: 0, bitrateKbps: 0, rttMs: -1, droppedFrames: 0, decodeMs: 0 };

/** Turns cumulative counters into per-second rates (port of BydShare.Core.StatsCalculator). */
export class StatsCalculator {
  private hasBaseline = false;
  private lastMs = 0;
  private lastFrames = 0;
  private lastBytes = 0;

  update(nowMs: number, framesTotal: number, bytesTotal: number, droppedTotal: number, rttMs: number, decodeMs = 0): SessionStats {
    let fps = 0;
    let bitrateKbps = 0;
    const elapsed = nowMs - this.lastMs;
    if (this.hasBaseline && elapsed > 0) {
      // A counter that went backwards means the stream restarted: treat as no progress.
      fps = (Math.max(0, framesTotal - this.lastFrames) * 1000) / elapsed;
      bitrateKbps = Math.round((Math.max(0, bytesTotal - this.lastBytes) * 8) / elapsed);
    }
    this.hasBaseline = true;
    this.lastMs = nowMs;
    this.lastFrames = framesTotal;
    this.lastBytes = bytesTotal;
    return { fps, bitrateKbps, rttMs, droppedFrames: droppedTotal, decodeMs };
  }
}

/** Exponential moving average, used for per-frame decode time without storing samples. */
export class Ema {
  private value = 0;
  private seeded = false;

  constructor(private readonly alpha = 0.2) {}

  add(sample: number): number {
    this.value = this.seeded ? this.value + this.alpha * (sample - this.value) : sample;
    this.seeded = true;
    return this.value;
  }

  get current(): number {
    return this.value;
  }

  reset(): void {
    this.seeded = false;
    this.value = 0;
  }
}
