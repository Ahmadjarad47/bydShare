/**
 * Small PCM jitter buffer (port of BydShare.Core.JitterBuffer, in sample frames).
 * Playback starts once `targetMs` is buffered; above `maxMs` the oldest chunks are dropped down to the target.
 * Chunks are interleaved stereo Int16Array; dropped / consumed chunks go back through `release`.
 */
export class JitterBuffer {
  private readonly chunks: Int16Array[] = [];
  private head = 0; // index of the first live chunk
  private offset = 0; // sample offset inside the head chunk
  private frames = 0; // buffered sample frames
  private primed = false;
  droppedChunks = 0;
  underruns = 0;

  constructor(
    private readonly framesPerMs = 48,
    private readonly targetMs = 50,
    private readonly maxMs = 150,
    private readonly release: (chunk: Int16Array) => void = () => undefined,
    private readonly channels = 2,
  ) {
    if (maxMs < targetMs) throw new RangeError('maxMs must be >= targetMs');
  }

  get bufferedMs(): number {
    return this.frames / this.framesPerMs;
  }

  push(chunk: Int16Array): void {
    this.chunks.push(chunk);
    this.frames += chunk.length / this.channels;
    if (this.bufferedMs <= this.maxMs) return;

    while (this.bufferedMs > this.targetMs && this.liveCount > 1) {
      const old = this.chunks[this.head++];
      this.frames -= (old.length - this.offset) / this.channels;
      this.offset = 0;
      this.droppedChunks++;
      this.release(old);
    }
    this.compact();
  }

  /**
   * Fills left/right with up to `left.length` frames of audio in [-1, 1) and zero-fills the rest.
   * @returns how many frames of real audio were produced.
   */
  pull(left: Float32Array, right: Float32Array): number {
    const wanted = left.length;
    if (!this.primed) {
      if (this.bufferedMs < this.targetMs) return this.silence(left, right, 0);
      this.primed = true;
    }

    let produced = 0;
    while (produced < wanted && this.liveCount > 0) {
      const chunk = this.chunks[this.head];
      const available = (chunk.length - this.offset) / this.channels;
      const n = Math.min(available, wanted - produced);
      for (let i = 0; i < n; i++) {
        const s = this.offset + i * this.channels;
        left[produced + i] = chunk[s] / 32768;
        right[produced + i] = chunk[s + (this.channels > 1 ? 1 : 0)] / 32768;
      }
      produced += n;
      this.offset += n * this.channels;
      this.frames -= n;
      if (this.offset >= chunk.length) {
        this.head++;
        this.offset = 0;
        this.release(chunk);
      }
    }
    this.compact();

    if (produced < wanted) {
      this.primed = false;
      this.underruns++;
    }
    return this.silence(left, right, produced);
  }

  clear(): void {
    for (let i = this.head; i < this.chunks.length; i++) this.release(this.chunks[i]);
    this.chunks.length = 0;
    this.head = 0;
    this.offset = 0;
    this.frames = 0;
    this.primed = false;
  }

  private get liveCount(): number {
    return this.chunks.length - this.head;
  }

  private compact(): void {
    if (this.head > 32 || this.head === this.chunks.length) {
      this.chunks.splice(0, this.head);
      this.head = 0;
    }
  }

  private silence(left: Float32Array, right: Float32Array, from: number): number {
    left.fill(0, from);
    right.fill(0, from);
    return from;
  }
}

/** Reuses Int16Array chunks by length so the audio path does not allocate once warmed up. */
export class ChunkPool {
  private readonly free = new Map<number, Int16Array[]>();

  rent(length: number): Int16Array {
    return this.free.get(length)?.pop() ?? new Int16Array(length);
  }

  giveBack(chunk: Int16Array): void {
    let list = this.free.get(chunk.length);
    if (!list) this.free.set(chunk.length, (list = []));
    if (list.length < 64) list.push(chunk);
  }
}
