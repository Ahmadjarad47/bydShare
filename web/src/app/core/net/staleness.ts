/** Detects a peer that went silent without closing the socket (port of BydShare.Core.StalenessTracker). */
export class StalenessTracker {
  private lastMs = 0;
  private started = false;

  constructor(private readonly limitMs: number) {}

  /** Something arrived from the peer (any packet counts). */
  touch(nowMs: number): void {
    this.lastMs = nowMs;
    this.started = true;
  }

  isStale(nowMs: number): boolean {
    return this.started && nowMs - this.lastMs > this.limitMs;
  }

  stop(): void {
    this.started = false;
  }
}
