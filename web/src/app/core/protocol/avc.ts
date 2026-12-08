/** Helpers for H.264 Annex B data (what the phone's MediaCodec encoder emits). */

/** Index of the first byte after a start code (00 00 01 or 00 00 00 01) at or after `from`, or -1. */
function nextNalStart(data: Uint8Array, from: number): number {
  for (let i = from; i + 2 < data.length; i++) {
    if (data[i] === 0 && data[i + 1] === 0) {
      if (data[i + 2] === 1) return i + 3;
      if (data[i + 2] === 0 && i + 3 < data.length && data[i + 3] === 1) return i + 4;
    }
  }
  return -1;
}

/** Finds the first NAL unit of the given type (7 = SPS, 8 = PPS) and returns the index of its header byte. */
export function findNal(data: Uint8Array, nalType: number): number {
  let start = nextNalStart(data, 0);
  while (start >= 0 && start < data.length) {
    if ((data[start] & 0x1f) === nalType) return start;
    start = nextNalStart(data, start);
  }
  return -1;
}

const hex = (n: number): string => n.toString(16).padStart(2, '0');

/**
 * WebCodecs codec string ("avc1.PPCCLL") from the SPS inside the codec-config packet,
 * or null when no complete SPS is present.
 */
export function avcCodecString(csd: Uint8Array): string | null {
  const nal = findNal(csd, 7);
  if (nal < 0 || nal + 3 >= csd.length) return null;
  return `avc1.${hex(csd[nal + 1])}${hex(csd[nal + 2])}${hex(csd[nal + 3])}`;
}

/** Returns `config` immediately followed by `frame` (parameter sets must travel in-band with key frames). */
export function prependConfig(config: Uint8Array, frame: Uint8Array): Uint8Array {
  const out = new Uint8Array(config.length + frame.length);
  out.set(config, 0);
  out.set(frame, config.length);
  return out;
}

/** Whether the data starts with an Annex B start code. */
export function isAnnexB(data: Uint8Array): boolean {
  if (data.length >= 3 && data[0] === 0 && data[1] === 0 && data[2] === 1) return true;
  return data.length >= 4 && data[0] === 0 && data[1] === 0 && data[2] === 0 && data[3] === 1;
}
