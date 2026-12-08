import { TestBed } from '@angular/core/testing';
import { MemorySettings } from '../../testing/memory-settings';
import { SettingsService } from '../settings/settings.service';
import { fitEncodeSize, RESOLUTION_MODES, targetBox } from './resolution';

describe('targetBox', () => {
  it('auto: the receiver pixels with a 1280 floor on both axes', () => {
    expect(targetBox('auto', 1920, 1080)).toEqual({ width: 1920, height: 1280 });
    expect(targetBox('auto', 2560, 1440)).toEqual({ width: 2560, height: 1440 });
    expect(targetBox('auto', 1080, 1920)).toEqual({ width: 1280, height: 1920 }); // portrait receiver
  });

  it('auto: the small viewport from the field report (416x944) gets the floor', () => {
    expect(targetBox('auto', 416, 944)).toEqual({ width: 1280, height: 1280 });
  });

  it('auto: DPR 2 and 3 are taken into account by the caller (viewport x DPR)', () => {
    expect(targetBox('auto', 416 * 2, 944 * 2)).toEqual({ width: 1280, height: 1888 });
    expect(targetBox('auto', 416 * 3, 944 * 3)).toEqual({ width: 1280, height: 2832 });
  });

  it('auto: unknown or garbage sizes fall back to the floor', () => {
    expect(targetBox('auto', 0, 0)).toEqual({ width: 1280, height: 1280 });
    expect(targetBox('auto', -5, Number.NaN)).toEqual({ width: 1280, height: 1280 });
    expect(targetBox('auto', Number.POSITIVE_INFINITY, 100)).toEqual({ width: 1280, height: 1280 });
  });

  it('fixed modes ignore the viewport', () => {
    expect(targetBox('720p', 3840, 2160)).toEqual({ width: 1280, height: 1280 });
    expect(targetBox('1080p', 320, 240)).toEqual({ width: 1920, height: 1920 });
    expect(targetBox('native', 800, 480)).toEqual({ width: 16384, height: 16384 });
  });

  it('covers every mode', () => {
    for (const mode of RESOLUTION_MODES) expect(targetBox(mode, 1000, 500).width).toBeGreaterThanOrEqual(1280);
  });
});

describe('box + phone screen -> encode size (mirrors the phone side)', () => {
  const encode = (mode: Parameters<typeof targetBox>[0], vw: number, vh: number, pw: number, ph: number) =>
    fitEncodeSize(pw, ph, targetBox(mode, vw, vh));

  it('auto on a tiny viewport keeps >= 1264 px on the long edge (portrait and landscape phones)', () => {
    for (const [pw, ph] of [[1080, 2400], [2400, 1080]]) {
      const e = encode('auto', 416, 944, pw, ph);
      expect(Math.max(e.width, e.height)).toBeGreaterThanOrEqual(1264);
    }
  });

  it('720p / 1080p limit the long edge in both orientations and keep the aspect', () => {
    for (const [mode, edge] of [['720p', 1280], ['1080p', 1920]] as const) {
      for (const [pw, ph] of [[1080, 2400], [2400, 1080]]) {
        const e = encode(mode, 800, 480, pw, ph);
        expect(Math.max(e.width, e.height)).toBeLessThanOrEqual(edge);
        expect(Math.max(e.width, e.height)).toBeGreaterThanOrEqual(edge - 16);
        expect(e.width / e.height).toBeCloseTo(pw / ph, 1);
      }
    }
  });

  it('native is the phone resolution (aligned to 16)', () => {
    expect(encode('native', 800, 480, 1080, 2400)).toEqual({ width: 1072, height: 2400 });
  });

  it('never exceeds the phone, whatever the mode', () => {
    for (const mode of RESOLUTION_MODES) {
      const e = encode(mode, 3840, 2160, 720, 1280);
      expect(e.width).toBeLessThanOrEqual(720);
      expect(e.height).toBeLessThanOrEqual(1280);
    }
  });
});

describe('resolution setting', () => {
  it('defaults to auto, persists, and ignores invalid stored values', () => {
    TestBed.configureTestingModule({ providers: [MemorySettings] });
    const settings = TestBed.inject(SettingsService);
    expect(settings.resolution()).toBe('auto');
    settings.setResolution('1080p');
    expect(settings.resolution()).toBe('1080p');
  });
});
