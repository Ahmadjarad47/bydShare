import { signal } from '@angular/core';
import { WebSocketLike, WS_OPEN } from '../core/net/packet-socket';
import { encodePacket, Packet, PacketType } from '../core/protocol/packet';

/** In-memory WebSocket for tests: drive it with open() / receive() / remoteClose(). */
export class FakeSocket implements WebSocketLike {
  binaryType = 'blob';
  readyState = 0;
  onopen: (() => void) | null = null;
  onclose: (() => void) | null = null;
  onerror: (() => void) | null = null;
  onmessage: ((event: { data: unknown }) => void) | null = null;
  sent: Uint8Array<ArrayBuffer>[] = [];
  closed = false;

  constructor(readonly url: string) {}

  open(): void {
    this.readyState = WS_OPEN;
    this.onopen?.();
  }

  receive(data: unknown): void {
    this.onmessage?.({ data });
  }

  receivePacket(type: PacketType, flags = 0, ptsUs = 0, payload?: Uint8Array): void {
    this.receive(encodePacket(type, flags, ptsUs, payload).buffer);
  }

  remoteClose(): void {
    this.readyState = 3;
    this.onclose?.();
  }

  send(data: Uint8Array<ArrayBuffer>): void {
    this.sent.push(data);
  }

  close(): void {
    this.closed = true;
    this.readyState = 3;
    this.onclose?.();
  }
}

/** A factory that remembers every socket it created. */
export function socketFactory(): { create: (url: string) => FakeSocket; sockets: FakeSocket[] } {
  const sockets: FakeSocket[] = [];
  return {
    sockets,
    create: (url) => {
      const socket = new FakeSocket(url);
      sockets.push(socket);
      return socket;
    },
  };
}

export function pkt(type: PacketType, flags = 0, ptsUs = 0, payload: Uint8Array = new Uint8Array(0)): Packet {
  return { type, flags, ptsUs, payload };
}

/** Decodes a sent message back into header fields for assertions. */
export function parseSent(bytes: Uint8Array): { type: PacketType; flags: number; ptsUs: number; payload: Uint8Array } {
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  return {
    type: bytes[0] as PacketType,
    flags: bytes[1],
    ptsUs: view.getInt32(6, false) * 4294967296 + view.getUint32(10, false),
    payload: bytes.subarray(14),
  };
}

export function fakeVideoPipeline() {
  return {
    configure: vi.fn(),
    feed: vi.fn(),
    attach: vi.fn(),
    detach: vi.fn(),
    kind: 'webcodecs' as const,
    stats: { framesRendered: 0, framesDropped: 0, decodeMs: 0 },
  };
}

export function fakeAudioPlayer() {
  return {
    enabled: signal(false),
    bufferedMs: 0,
    enable: vi.fn(async function (this: { enabled: ReturnType<typeof signal<boolean>> }) {
      /* replaced per test when needed */
    }),
    push: vi.fn(),
    flush: vi.fn(),
    dispose: vi.fn(),
  };
}
