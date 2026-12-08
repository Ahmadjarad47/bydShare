import { Injectable, InjectionToken, inject, signal } from '@angular/core';
import { DISPLAY_MODES, DisplayMode } from '../display/display-mode';

/** Minimal storage surface so tests (and private-mode browsers where localStorage throws) can substitute it. */
export interface KeyValueStorage {
  getItem(key: string): string | null;
  setItem(key: string, value: string): void;
}

export const SETTINGS_STORAGE = new InjectionToken<KeyValueStorage>('SETTINGS_STORAGE', {
  providedIn: 'root',
  factory: () => {
    try {
      return globalThis.localStorage;
    } catch {
      return new MemoryStorage();
    }
  },
});

export class MemoryStorage implements KeyValueStorage {
  private readonly data = new Map<string, string>();
  getItem(key: string): string | null {
    return this.data.get(key) ?? null;
  }
  setItem(key: string, value: string): void {
    this.data.set(key, value);
  }
}

const KEYS = { mode: 'byd.displayMode', audio: 'byd.audio', host: 'byd.host', stats: 'byd.stats', tip: 'byd.secureTipDismissed' } as const;

/** User preferences, persisted across visits. Defaults are the zero-config experience. */
@Injectable({ providedIn: 'root' })
export class SettingsService {
  private readonly storage = inject(SETTINGS_STORAGE);

  readonly displayMode = signal<DisplayMode>(this.readMode());
  readonly audio = signal(this.read(KEYS.audio) !== 'off');
  /** Optional manual phone address ("ip" or "ip:port"); empty means "the host that served this page". */
  readonly host = signal(this.read(KEYS.host) ?? '');
  readonly showStats = signal(this.read(KEYS.stats) === 'on');

  /** The "use https" tip was dismissed (it stays hidden afterwards). */
  readonly secureTipDismissed = signal(this.read(KEYS.tip) === 'yes');

  dismissSecureTip(): void {
    this.secureTipDismissed.set(true);
    this.write(KEYS.tip, 'yes');
  }

  setDisplayMode(mode: DisplayMode): void {
    this.displayMode.set(mode);
    this.write(KEYS.mode, mode);
  }

  setAudio(on: boolean): void {
    this.audio.set(on);
    this.write(KEYS.audio, on ? 'on' : 'off');
  }

  setHost(host: string): void {
    const value = host.trim();
    this.host.set(value);
    this.write(KEYS.host, value);
  }

  setShowStats(on: boolean): void {
    this.showStats.set(on);
    this.write(KEYS.stats, on ? 'on' : 'off');
  }

  private readMode(): DisplayMode {
    const stored = this.read(KEYS.mode);
    return DISPLAY_MODES.find((m) => m === stored) ?? 'fit';
  }

  private read(key: string): string | null {
    try {
      return this.storage.getItem(key);
    } catch {
      return null;
    }
  }

  private write(key: string, value: string): void {
    try {
      this.storage.setItem(key, value);
    } catch {
      // storage unavailable: keep the in-memory value only
    }
  }
}
