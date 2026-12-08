import { avcCodecString, findNal, isAnnexB, prependConfig } from './avc';

const SPS_4 = Uint8Array.of(0, 0, 0, 1, 0x67, 0x64, 0x00, 0x2a, 0xac, 0xd9, 0, 0, 0, 1, 0x68, 0xee, 0x3c, 0x80);
const SPS_3 = Uint8Array.of(0, 0, 1, 0x67, 0x42, 0xc0, 0x1e, 0xab);

describe('avc helpers', () => {
  it('builds the codec string from a 4-byte-start-code SPS', () => {
    expect(avcCodecString(SPS_4)).toBe('avc1.64002a');
  });

  it('builds the codec string from a 3-byte-start-code SPS', () => {
    expect(avcCodecString(SPS_3)).toBe('avc1.42c01e');
  });

  it('finds the SPS even when other NAL units come first', () => {
    const data = Uint8Array.of(0, 0, 0, 1, 0x09, 0xf0, 0, 0, 0, 1, 0x67, 0x4d, 0x40, 0x28);
    expect(avcCodecString(data)).toBe('avc1.4d4028');
  });

  it('returns null without an SPS, with a truncated SPS, or without start codes', () => {
    expect(avcCodecString(Uint8Array.of(0, 0, 0, 1, 0x68, 1, 2, 3))).toBeNull();
    expect(avcCodecString(Uint8Array.of(0, 0, 0, 1, 0x67, 0x42))).toBeNull();
    expect(avcCodecString(Uint8Array.of(1, 2, 3, 4, 5))).toBeNull();
    expect(avcCodecString(new Uint8Array(0))).toBeNull();
  });

  it('findNal returns the header-byte index of the requested NAL type', () => {
    expect(findNal(SPS_4, 7)).toBe(4);
    expect(findNal(SPS_4, 8)).toBe(14);
    expect(findNal(SPS_4, 5)).toBe(-1);
  });

  it('prependConfig concatenates without mutating the inputs', () => {
    const csd = Uint8Array.of(1, 2);
    const frame = Uint8Array.of(3, 4, 5);
    const out = prependConfig(csd, frame);
    expect(Array.from(out)).toEqual([1, 2, 3, 4, 5]);
    expect(Array.from(csd)).toEqual([1, 2]);
    expect(Array.from(frame)).toEqual([3, 4, 5]);
  });

  it('detects Annex B vs. other data', () => {
    expect(isAnnexB(SPS_4)).toBe(true);
    expect(isAnnexB(SPS_3)).toBe(true);
    expect(isAnnexB(Uint8Array.of(0, 0, 0, 5, 0x67))).toBe(false);
    expect(isAnnexB(new Uint8Array(0))).toBe(false);
  });
});
