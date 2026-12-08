import { ProtocolError } from './packet';

/** Payload codecs, byte-compatible with BydShare.Protocol/Payloads.cs (big-endian, UTF-8). */

export enum TouchAction {
  Down = 0,
  Move = 1,
  Up = 2,
  Cancel = 3,
}

export enum KeyCode {
  Back = 1,
  Home = 2,
  Recents = 3,
  VolumeUp = 4,
  VolumeDown = 5,
}

export const Codecs = { Avc: 'video/avc', Hevc: 'video/hevc' } as const;

export interface HelloPayload {
  protocolVersion: number;
  screenWidth: number;
  screenHeight: number;
  densityDpi: number;
  codecs: string[];
  wantsAudio: boolean;
  /** Ask the phone to replace the session another receiver currently owns (optional trailing byte). */
  takeover?: boolean;
}

export interface ConfigPayload {
  codecMime: string;
  width: number;
  height: number;
  rotation: number;
}

export interface TouchPayload {
  action: TouchAction;
  pointerId: number;
  x: number;
  y: number;
}

const encoder = new TextEncoder();
const decoder = new TextDecoder('utf-8', { fatal: true });

class ByteWriter {
  private chunks: number[] = [];
  private view = new DataView(new ArrayBuffer(4));

  byte(v: number): this {
    this.chunks.push(v & 0xff);
    return this;
  }

  int(v: number): this {
    this.view.setInt32(0, v, false);
    for (let i = 0; i < 4; i++) this.chunks.push(this.view.getUint8(i));
    return this;
  }

  float(v: number): this {
    this.view.setFloat32(0, v, false);
    for (let i = 0; i < 4; i++) this.chunks.push(this.view.getUint8(i));
    return this;
  }

  /** Byte-length-prefixed string (max 255 bytes), like PayloadWriter.String. */
  string(s: string): this {
    const bytes = encoder.encode(s);
    if (bytes.length > 255) throw new ProtocolError(`String too long: ${bytes.length}`);
    this.byte(bytes.length);
    for (const b of bytes) this.chunks.push(b);
    return this;
  }

  /** Int-length-prefixed text, like PayloadWriter.Text. */
  text(s: string): this {
    const bytes = encoder.encode(s);
    this.int(bytes.length);
    for (const b of bytes) this.chunks.push(b);
    return this;
  }

  done(): Uint8Array {
    return Uint8Array.from(this.chunks);
  }
}

class ByteReader {
  private pos = 0;
  private readonly view: DataView;

  constructor(private readonly data: Uint8Array) {
    this.view = new DataView(data.buffer, data.byteOffset, data.byteLength);
  }

  private take(n: number): number {
    if (n < 0 || this.pos + n > this.data.length) throw new ProtocolError('Payload truncated');
    const at = this.pos;
    this.pos += n;
    return at;
  }

  remaining(): number {
    return this.data.length - this.pos;
  }

  byte(): number {
    return this.data[this.take(1)];
  }

  int(): number {
    return this.view.getInt32(this.take(4), false);
  }

  float(): number {
    return this.view.getFloat32(this.take(4), false);
  }

  private utf8(length: number): string {
    const at = this.take(length);
    try {
      return decoder.decode(this.data.subarray(at, at + length));
    } catch {
      throw new ProtocolError('Invalid UTF-8');
    }
  }

  string(): string {
    return this.utf8(this.byte());
  }

  text(): string {
    return this.utf8(this.int());
  }
}

export function encodeHello(h: HelloPayload): Uint8Array {
  const w = new ByteWriter()
    .int(h.protocolVersion)
    .int(h.screenWidth)
    .int(h.screenHeight)
    .int(h.densityDpi)
    .byte(h.wantsAudio ? 1 : 0)
    .byte(h.codecs.length);
  h.codecs.forEach((c) => w.string(c));
  if (h.takeover) w.byte(1); // optional trailing flag, only written when set (matches C#)
  return w.done();
}

export function decodeHello(data: Uint8Array): HelloPayload {
  const r = new ByteReader(data);
  const protocolVersion = r.int();
  const screenWidth = r.int();
  const screenHeight = r.int();
  const densityDpi = r.int();
  const wantsAudio = r.byte() !== 0;
  const count = r.byte();
  const codecs: string[] = [];
  for (let i = 0; i < count; i++) codecs.push(r.string());
  const takeover = r.remaining() > 0 && r.byte() !== 0;
  return { protocolVersion, screenWidth, screenHeight, densityDpi, codecs, wantsAudio, takeover };
}

export function encodeConfig(c: ConfigPayload): Uint8Array {
  return new ByteWriter().int(c.width).int(c.height).int(c.rotation).string(c.codecMime).done();
}

export function decodeConfig(data: Uint8Array): ConfigPayload {
  const r = new ByteReader(data);
  const width = r.int();
  const height = r.int();
  const rotation = r.int();
  return { codecMime: r.string(), width, height, rotation };
}

export function encodeTouch(t: TouchPayload): Uint8Array {
  return new ByteWriter().byte(t.action).byte(t.pointerId).float(t.x).float(t.y).done();
}

export function decodeTouch(data: Uint8Array): TouchPayload {
  if (data.length < 10) throw new ProtocolError('Touch payload too short');
  const r = new ByteReader(data);
  return { action: r.byte() as TouchAction, pointerId: r.byte(), x: r.float(), y: r.float() };
}

export function encodeKey(key: KeyCode): Uint8Array {
  return Uint8Array.of(key);
}

export function decodeKey(data: Uint8Array): KeyCode {
  if (data.length < 1) throw new ProtocolError('Key payload too short');
  return data[0] as KeyCode;
}

export function encodeText(text: string): Uint8Array {
  return new ByteWriter().text(text).done();
}

export function decodeText(data: Uint8Array): string {
  return new ByteReader(data).text();
}

export function encodeLaunchApp(pkg: string): Uint8Array {
  return new ByteWriter().string(pkg).done();
}

export function decodeLaunchApp(data: Uint8Array): string {
  return new ByteReader(data).string();
}

export function encodeAppList(packages: string[]): Uint8Array {
  const w = new ByteWriter().byte(packages.length);
  packages.forEach((p) => w.string(p));
  return w.done();
}

export function decodeAppList(data: Uint8Array): string[] {
  const r = new ByteReader(data);
  const count = r.byte();
  const list: string[] = [];
  for (let i = 0; i < count; i++) list.push(r.string());
  return list;
}
