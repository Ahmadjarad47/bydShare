/** Packet framing, byte-compatible with BydShare.Protocol (C#): [type:1][flags:1][len:4 BE][pts_us:8 BE][payload]. */

export const HEADER_SIZE = 14;
export const MAX_PAYLOAD = 8 * 1024 * 1024;
export const PROTOCOL_VERSION = 2;
export const WEB_PORT = 27184;

export enum PacketType {
  Hello = 1,
  Config = 2,
  Video = 3,
  Audio = 4,
  Touch = 5,
  Key = 6,
  RequestKeyframe = 7,
  Ping = 8,
  Pong = 9,
  Bye = 10,
  LaunchApp = 11,
  AppList = 12,
  Text = 13,
  /** Phone to receiver: another receiver owns the session, this connection is refused (no payload). */
  Busy = 14,
}

export const PacketFlags = {
  None: 0,
  KeyFrame: 1,
  CodecConfig: 2,
} as const;

export interface Packet {
  readonly type: PacketType;
  readonly flags: number;
  /** Presentation timestamp in microseconds (exact up to 2^53). */
  readonly ptsUs: number;
  /** A view into the received message (no copy): copy it if you need to keep it. */
  readonly payload: Uint8Array;
}

export class ProtocolError extends Error {
  constructor(message: string) {
    super(message);
    this.name = 'ProtocolError';
  }
}

const TWO_32 = 4294967296;

export function isKeyFrame(packet: Packet): boolean {
  return (packet.flags & PacketFlags.KeyFrame) !== 0;
}

export function isCodecConfig(packet: Packet): boolean {
  return (packet.flags & PacketFlags.CodecConfig) !== 0;
}

/** Builds one WebSocket message: header followed by payload. */
export function encodePacket(
  type: PacketType,
  flags = 0,
  ptsUs = 0,
  payload: Uint8Array = EMPTY,
): Uint8Array<ArrayBuffer> {
  if (payload.length > MAX_PAYLOAD) throw new ProtocolError(`Payload too large: ${payload.length}`);
  const out = new Uint8Array(HEADER_SIZE + payload.length);
  const view = new DataView(out.buffer);
  out[0] = type;
  out[1] = flags;
  view.setInt32(2, payload.length, false);
  const hi = Math.floor(ptsUs / TWO_32);
  view.setInt32(6, hi, false);
  view.setUint32(10, ptsUs - hi * TWO_32, false);
  out.set(payload, HEADER_SIZE);
  return out;
}

/** Parses one WebSocket message into a packet; throws {@link ProtocolError} on malformed input. */
export function decodePacket(data: ArrayBuffer | Uint8Array): Packet {
  const bytes = data instanceof Uint8Array ? data : new Uint8Array(data);
  if (bytes.length < HEADER_SIZE) throw new ProtocolError(`Message too short: ${bytes.length}`);

  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  const length = view.getInt32(2, false);
  if (length < 0 || length > MAX_PAYLOAD) throw new ProtocolError(`Bad payload length: ${length}`);
  if (HEADER_SIZE + length !== bytes.length) {
    throw new ProtocolError(`Length mismatch: header says ${length}, message has ${bytes.length - HEADER_SIZE}`);
  }
  const ptsUs = view.getInt32(6, false) * TWO_32 + view.getUint32(10, false);
  return {
    type: bytes[0] as PacketType,
    flags: bytes[1],
    ptsUs,
    payload: bytes.subarray(HEADER_SIZE),
  };
}

const EMPTY = new Uint8Array(0);
