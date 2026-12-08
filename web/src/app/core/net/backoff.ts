/** Exponential backoff with a cap (port of BydShare.Core.BackoffPolicy). */
export class BackoffPolicy {
  private current: number;

  constructor(
    private readonly initialMs = 500,
    private readonly maxMs = 5000,
    private readonly factor = 1.6,
  ) {
    if (initialMs <= 0) throw new RangeError('initial must be positive');
    if (maxMs < initialMs) throw new RangeError('max must be >= initial');
    if (factor < 1) throw new RangeError('factor must be >= 1');
    this.current = initialMs;
  }

  /** The delay to wait now; the following one grows. */
  next(): number {
    const result = this.current;
    this.current = Math.min(this.maxMs, this.current * this.factor);
    return result;
  }

  reset(): void {
    this.current = this.initialMs;
  }
}
