import { Injectable, InjectionToken, inject, signal } from '@angular/core';
import { ChunkPool, JitterBuffer } from './jitter-buffer';

export const SAMPLE_RATE = 48000;
const BLOCK_FRAMES = 1024; // ~21 ms per audio callback

/** The slice of the Web Audio API used here (lets tests supply a fake). */
export interface AudioContextLike {
  readonly state: string;
  readonly sampleRate: number;
  readonly destination: unknown;
  resume(): Promise<void>;
  close(): Promise<void>;
  createScriptProcessor(bufferSize: number, inputChannels: number, outputChannels: number): ScriptProcessorLike;
}

export interface ScriptProcessorLike {
  onaudioprocess: ((event: { outputBuffer: { getChannelData(channel: number): Float32Array } }) => void) | null;
  connect(destination: unknown): void;
  disconnect(): void;
}

export const AUDIO_CONTEXT_FACTORY = new InjectionToken<() => AudioContextLike>('AUDIO_CONTEXT_FACTORY', {
  providedIn: 'root',
  factory: () => () => new AudioContext({ sampleRate: SAMPLE_RATE, latencyHint: 'interactive' }) as unknown as AudioContextLike,
});

/**
 * Plays the phone's PCM16 48 kHz stereo audio. Browsers only allow audio after a user gesture, so
 * {@link enable} must be called from a tap; packets that arrive before that are dropped (not queued, so
 * enabling never replays old sound).
 */
@Injectable({ providedIn: 'root' })
export class AudioPlayer {
  private readonly createContext = inject(AUDIO_CONTEXT_FACTORY);
  private readonly pool = new ChunkPool();
  private readonly jitter = new JitterBuffer(SAMPLE_RATE / 1000, 50, 150, (chunk) => this.pool.giveBack(chunk));

  private context: AudioContextLike | null = null;
  private processor: ScriptProcessorLike | null = null;

  /** True while sound is actually being played. */
  readonly enabled = signal(false);

  get bufferedMs(): number {
    return this.jitter.bufferedMs;
  }

  async enable(): Promise<void> {
    try {
      if (!this.context) {
        const context = this.createContext();
        const processor = context.createScriptProcessor(BLOCK_FRAMES, 0, 2);
        processor.onaudioprocess = (event) =>
          this.jitter.pull(event.outputBuffer.getChannelData(0), event.outputBuffer.getChannelData(1));
        processor.connect(context.destination);
        this.context = context;
        this.processor = processor;
      }
      await this.context.resume();
      this.enabled.set(this.context.state === 'running');
    } catch {
      this.enabled.set(false); // audio is optional: the video keeps working
    }
  }

  /** Called for every Audio packet (about 100 per second). Copies the PCM into a pooled chunk. */
  push(pcm: Uint8Array): void {
    if (!this.enabled() || pcm.length < 4) return;
    const samples = pcm.length >> 1;
    const chunk = this.pool.rent(samples);
    if (pcm.byteOffset % 2 === 0) {
      chunk.set(new Int16Array(pcm.buffer, pcm.byteOffset, samples));
    } else {
      for (let i = 0; i < samples; i++) chunk[i] = (pcm[2 * i + 1] << 8) | pcm[2 * i]; // unaligned: little-endian; Int16Array wraps to signed
    }
    this.jitter.push(chunk);
  }

  /** Forget buffered sound (the stream restarted). */
  flush(): void {
    this.jitter.clear();
  }

  dispose(): void {
    this.processor?.disconnect();
    this.processor = null;
    void this.context?.close().catch(() => undefined);
    this.context = null;
    this.jitter.clear();
    this.enabled.set(false);
  }
}
