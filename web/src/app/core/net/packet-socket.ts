import { Injectable, InjectionToken, inject, signal } from '@angular/core';
import { BackoffPolicy } from './backoff';
import { decodePacket, encodePacket, Packet, PacketType, ProtocolError } from '../protocol/packet';

/** The subset of WebSocket this app uses (lets tests supply a fake). */
export interface WebSocketLike {
  binaryType: string;
  readyState: number;
  onopen: (() => void) | null;
  onclose: (() => void) | null;
  onerror: (() => void) | null;
  onmessage: ((event: { data: unknown }) => void) | null;
  send(data: Uint8Array<ArrayBuffer>): void;
  close(): void;
}

export type SocketFactory = (url: string) => WebSocketLike;

export const SOCKET_FACTORY = new InjectionToken<SocketFactory>('SOCKET_FACTORY', {
  providedIn: 'root',
  factory: () => (url) => new WebSocket(url) as unknown as WebSocketLike,
});

export type LinkState = 'idle' | 'connecting' | 'open' | 'waiting';

export const WS_OPEN = 1;
const CONNECT_TIMEOUT_MS = 5000;

/**
 * WebSocket carrying one protocol packet per binary message, with automatic reconnect and capped backoff.
 * Reconnects forever until {@link disconnect}; {@link wake} skips the current wait.
 */
@Injectable({ providedIn: 'root' })
export class PacketSocket {
  private readonly factory = inject(SOCKET_FACTORY);
  private readonly backoff = new BackoffPolicy(500, 5000);

  readonly state = signal<LinkState>('idle');
  /** Consecutive failed connection attempts (reset when a connection opens). */
  readonly failures = signal(0);

  onOpen: (() => void) | null = null;
  onClose: (() => void) | null = null;
  onPacket: ((packet: Packet) => void) | null = null;

  private url = '';
  private socket: WebSocketLike | null = null;
  private retryTimer: ReturnType<typeof setTimeout> | undefined;
  private connectTimer: ReturnType<typeof setTimeout> | undefined;
  private running = false;
  private retryOverrideMs: number | null = null;

  connect(url: string): void {
    this.disconnect();
    this.url = url;
    this.running = true;
    this.retryOverrideMs = null;
    this.backoff.reset();
    this.failures.set(0);
    this.open();
  }

  disconnect(): void {
    this.running = false;
    clearTimeout(this.retryTimer);
    clearTimeout(this.connectTimer);
    const socket = this.socket;
    this.socket = null;
    if (socket) {
      socket.onopen = socket.onclose = socket.onerror = socket.onmessage = null;
      try {
        socket.close();
      } catch {
        // already closed
      }
    }
    this.state.set('idle');
  }

  /** The next reconnect waits this long instead of the backoff (e.g. the phone said it is busy: knock slowly). */
  retryAfter(ms: number): void {
    this.retryOverrideMs = ms;
  }

  /** Retry right now instead of waiting out the backoff (e.g. the user tapped retry, or the network came back). */
  wake(): void {
    if (this.running && this.state() === 'waiting') {
      clearTimeout(this.retryTimer);
      this.backoff.reset();
      this.open();
    }
  }

  send(type: PacketType, flags = 0, ptsUs = 0, payload?: Uint8Array): boolean {
    const socket = this.socket;
    if (!socket || socket.readyState !== WS_OPEN) return false;
    socket.send(encodePacket(type, flags, ptsUs, payload));
    return true;
  }

  private open(): void {
    this.state.set('connecting');
    let socket: WebSocketLike;
    try {
      socket = this.factory(this.url);
    } catch {
      this.scheduleRetry();
      return;
    }
    socket.binaryType = 'arraybuffer';
    this.socket = socket;
    this.connectTimer = setTimeout(() => socket.close(), CONNECT_TIMEOUT_MS);

    socket.onopen = () => {
      if (this.socket !== socket) return;
      clearTimeout(this.connectTimer);
      this.failures.set(0);
      this.backoff.reset();
      this.state.set('open');
      this.onOpen?.();
    };

    socket.onmessage = (event) => {
      if (this.socket !== socket || !(event.data instanceof ArrayBuffer)) return;
      let packet: Packet;
      try {
        packet = decodePacket(event.data);
      } catch (error) {
        if (error instanceof ProtocolError) return; // malformed message: ignore it, keep the link
        throw error;
      }
      this.onPacket?.(packet);
    };

    const handleEnd = () => {
      if (this.socket !== socket) return;
      this.endCurrent();
    };
    socket.onclose = handleEnd;
    socket.onerror = () => {
      // an error is always followed by close in browsers; make sure of it for fakes and odd stacks
      try {
        socket.close();
      } catch {
        handleEnd();
      }
    };
  }

  /**
   * Abandon the current connection right now and start reconnecting. Used when the peer went silent: a dead link
   * (car switched off, no FIN) would otherwise take minutes to notice.
   */
  drop(): void {
    if (this.running && this.socket) this.endCurrent();
  }

  private endCurrent(): void {
    const socket = this.socket;
    clearTimeout(this.connectTimer);
    this.socket = null;
    if (socket) {
      socket.onopen = socket.onclose = socket.onerror = socket.onmessage = null;
      try {
        socket.close();
      } catch {
        // already closed
      }
    }
    this.onClose?.();
    if (!this.running) return;
    this.failures.update((n) => n + 1);
    this.scheduleRetry();
  }

  private scheduleRetry(): void {
    this.state.set('waiting');
    const delay = this.retryOverrideMs ?? this.backoff.next();
    this.retryOverrideMs = null;
    this.retryTimer = setTimeout(() => this.open(), delay);
  }
}
