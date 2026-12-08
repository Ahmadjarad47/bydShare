import { TouchAction } from '../protocol/payloads';
import { MoveThrottle } from '../display/display-mode';

export type TouchSink = (action: TouchAction, pointerId: number, x: number, y: number) => void;

/**
 * Turns DOM pointer lifecycles into protocol touch events: assigns small stable pointer ids (0..9),
 * throttles moves to ~120 Hz and makes sure every Down is eventually matched by an Up or Cancel.
 */
export class TouchTracker {
  static readonly MAX_POINTERS = 10;
  static readonly MOVE_INTERVAL_MS = 1000 / 120;

  private readonly slots = new Map<number, number>(); // DOM pointerId -> protocol id
  // One throttle per pointer slot: a shared one starves the second finger of a pinch.
  private readonly throttles = Array.from({ length: TouchTracker.MAX_POINTERS }, () => new MoveThrottle(TouchTracker.MOVE_INTERVAL_MS));

  constructor(private readonly sink: TouchSink) {}

  get activeCount(): number {
    return this.slots.size;
  }

  down(domId: number, x: number, y: number): void {
    if (this.slots.has(domId)) return;
    const slot = this.freeSlot();
    if (slot < 0) return; // more fingers than the protocol supports
    this.throttles[slot].reset();
    this.slots.set(domId, slot);
    this.sink(TouchAction.Down, slot, x, y);
  }

  move(domId: number, x: number, y: number, timeMs: number): void {
    const slot = this.slots.get(domId);
    if (slot === undefined || !this.throttles[slot].allow(timeMs)) return;
    this.sink(TouchAction.Move, slot, x, y);
  }

  up(domId: number, x: number, y: number): void {
    const slot = this.slots.get(domId);
    if (slot === undefined) return;
    this.slots.delete(domId);
    this.sink(TouchAction.Up, slot, x, y);
  }

  /** Aborts everything in flight (browser cancelled the gesture, or the view lost the connection). */
  cancel(): void {
    if (this.slots.size === 0) return;
    this.slots.clear();
    this.sink(TouchAction.Cancel, 0, 0, 0);
  }

  private freeSlot(): number {
    for (let i = 0; i < TouchTracker.MAX_POINTERS; i++) {
      let used = false;
      for (const v of this.slots.values()) if (v === i) { used = true; break; }
      if (!used) return i;
    }
    return -1;
  }
}
