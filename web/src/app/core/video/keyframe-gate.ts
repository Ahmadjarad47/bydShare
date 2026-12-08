/**
 * After a dropped frame, delta frames are useless until the next key frame. The gate skips them and tells the
 * caller to request a key frame exactly once per loss (port of BydShare.Core.KeyFrameGate).
 */
export class KeyFrameGate {
  private needKey = true;
  private requested = false;

  get waitingForKeyFrame(): boolean {
    return this.needKey;
  }

  /** A (re)started stream: nothing can be decoded before a key frame. */
  reset(): void {
    this.needKey = true;
    this.requested = false;
  }

  /** @returns true if this frame may be decoded. */
  accept(isKeyFrame: boolean): boolean {
    if (isKeyFrame) {
      this.needKey = false;
      this.requested = false;
      return true;
    }
    return !this.needKey;
  }

  /** A frame was dropped or failed. @returns true when a key frame should be requested now (once per loss). */
  markLost(): boolean {
    this.needKey = true;
    if (this.requested) return false;
    this.requested = true;
    return true;
  }
}
