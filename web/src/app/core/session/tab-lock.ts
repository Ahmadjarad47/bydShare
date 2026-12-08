import { InjectionToken, signal } from '@angular/core';

/**
 * Only one tab per browser may actively connect to the phone. Two tabs would each open a connection and, with the
 * phone serving a single receiver, fight over it. Tabs elect one owner over a BroadcastChannel (with a
 * localStorage fallback); the others show "open in another window" with a button to take over.
 */
export type TabMessage =
  | { t: 'who'; id: string } // a tab starting up asks whether an owner exists
  | { t: 'active'; id: string } // the owner's heartbeat / answer to "who"
  | { t: 'takeover'; id: string } // the user chose "show here": the owner must yield
  | { t: 'release'; id: string }; // the owner is leaving (closed, or hidden for long)

export interface TabChannel {
  post(message: TabMessage): void;
  onMessage: ((message: TabMessage) => void) | null;
  close(): void;
}

/** null = no cross-tab messaging available: the tab simply owns the connection. */
export type TabChannelFactory = () => TabChannel | null;

export const CHANNEL_NAME = 'bydshare-tab-lock';

class BroadcastTabChannel implements TabChannel {
  onMessage: ((message: TabMessage) => void) | null = null;
  private readonly channel = new BroadcastChannel(CHANNEL_NAME);

  constructor() {
    this.channel.onmessage = (event: MessageEvent) => this.onMessage?.(event.data as TabMessage);
  }

  post(message: TabMessage): void {
    this.channel.postMessage(message);
  }

  close(): void {
    this.channel.onmessage = null;
    this.channel.close();
  }
}

/** Old browsers without BroadcastChannel: a localStorage write fires `storage` in the *other* tabs. */
class StorageTabChannel implements TabChannel {
  onMessage: ((message: TabMessage) => void) | null = null;
  private readonly listener = (event: StorageEvent): void => {
    if (event.key !== CHANNEL_NAME || !event.newValue) return;
    try {
      this.onMessage?.(JSON.parse(event.newValue).m as TabMessage);
    } catch {
      // not ours
    }
  };

  constructor() {
    window.addEventListener('storage', this.listener);
  }

  post(message: TabMessage): void {
    try {
      localStorage.setItem(CHANNEL_NAME, JSON.stringify({ m: message, n: Math.random() }));
    } catch {
      // storage unavailable: nothing to coordinate with
    }
  }

  close(): void {
    window.removeEventListener('storage', this.listener);
  }
}

export const defaultTabChannelFactory: TabChannelFactory = () => {
  try {
    if (typeof BroadcastChannel !== 'undefined') return new BroadcastTabChannel();
    if (typeof window !== 'undefined' && typeof localStorage !== 'undefined') return new StorageTabChannel();
  } catch {
    // fall through: behave as a lone tab
  }
  return null;
};

export const TAB_CHANNEL_FACTORY = new InjectionToken<TabChannelFactory>('TAB_CHANNEL_FACTORY', {
  providedIn: 'root',
  factory: () => defaultTabChannelFactory,
});

/** idle: not participating; checking: asked "who owns?"; owner: may connect; other: another tab owns. */
export type LockState = 'idle' | 'checking' | 'owner' | 'other';

export interface TabLockOptions {
  /** How long a starting tab listens for an existing owner before claiming. */
  claimWaitMs?: number;
  heartbeatMs?: number;
  /** An owner silent for this long is considered gone (crashed tab). */
  ownerTimeoutMs?: number;
  /** A non-owner only takes a free lock while this is true (e.g. the tab is visible). */
  canClaim?: () => boolean;
}

export class TabLock {
  readonly id = Math.random().toString(36).slice(2) + Date.now().toString(36);
  readonly state = signal<LockState>('idle');

  private readonly claimWaitMs: number;
  private readonly heartbeatMs: number;
  private readonly ownerTimeoutMs: number;
  private readonly canClaim: () => boolean;
  private claimTimer: ReturnType<typeof setTimeout> | undefined;
  private heartbeat: ReturnType<typeof setInterval> | undefined;
  private watch: ReturnType<typeof setInterval> | undefined;
  private lastOwnerSeen = 0;
  private channel: TabChannel | null = null;

  constructor(
    private readonly factory: TabChannelFactory,
    private readonly onChange: (state: LockState) => void,
    options: TabLockOptions = {},
  ) {
    this.claimWaitMs = options.claimWaitMs ?? 300;
    this.heartbeatMs = options.heartbeatMs ?? 1000;
    this.ownerTimeoutMs = options.ownerTimeoutMs ?? 3500;
    this.canClaim = options.canClaim ?? (() => true);
  }

  /** Join: become the owner unless another tab already is. */
  acquire(): void {
    this.stopTimers();
    this.channel?.close();
    this.channel = this.factory();
    if (!this.channel) {
      this.become('owner'); // nothing to coordinate with
      return;
    }
    this.channel.onMessage = (m) => this.receive(m);
    this.become('checking');
    this.post({ t: 'who', id: this.id });
    this.claimTimer = setTimeout(() => {
      if (this.state() === 'checking') this.claim();
    }, this.claimWaitMs);
  }

  /** Leave (tab closing or paused): tell the others they may claim. */
  release(): void {
    const wasOwner = this.state() === 'owner';
    const channel = this.channel;
    this.stopTimers();
    this.channel = null;
    this.become('idle'); // first: an idle tab ignores the replies its own goodbye may provoke
    if (wasOwner) channel?.post({ t: 'release', id: this.id });
    channel?.close();
  }

  /** The user chose "show here": this tab becomes the owner and the previous owner yields. */
  takeOver(): void {
    if (!this.channel) this.channel = this.factory();
    if (this.channel) this.channel.onMessage = (m) => this.receive(m);
    this.stopTimers();
    this.post({ t: 'takeover', id: this.id });
    this.claim();
  }

  private receive(m: TabMessage): void {
    if (m.id === this.id) return;
    const state = this.state();
    if (state === 'idle') return;
    switch (m.t) {
      case 'who':
        if (state === 'owner') this.post({ t: 'active', id: this.id });
        break;
      case 'active':
        if (state === 'owner') {
          // Two owners (simultaneous claim): the lower id keeps it, so exactly one yields.
          if (m.id < this.id) this.yieldTo();
          else this.post({ t: 'active', id: this.id });
        } else {
          this.lastOwnerSeen = Date.now();
          if (state === 'checking') this.yieldTo();
        }
        break;
      case 'takeover':
        if (state === 'owner' || state === 'checking') this.yieldTo();
        else this.lastOwnerSeen = Date.now(); // the new owner will heartbeat
        break;
      case 'release':
        if (state === 'other' && this.canClaim()) this.acquire();
        break;
    }
  }

  private claim(): void {
    this.stopTimers();
    this.become('owner');
    this.post({ t: 'active', id: this.id });
    this.heartbeat = setInterval(() => this.post({ t: 'active', id: this.id }), this.heartbeatMs);
  }

  /** Another tab owns: stay quiet, and watch for it disappearing without a goodbye. */
  private yieldTo(): void {
    this.stopTimers();
    this.lastOwnerSeen = Date.now();
    this.become('other');
    this.watch = setInterval(() => {
      if (Date.now() - this.lastOwnerSeen > this.ownerTimeoutMs && this.canClaim()) this.acquire();
    }, this.heartbeatMs);
  }

  private become(state: LockState): void {
    if (this.state() === state) return;
    this.state.set(state);
    this.onChange(state);
  }

  private post(message: TabMessage): void {
    this.channel?.post(message);
  }

  private stopTimers(): void {
    clearTimeout(this.claimTimer);
    clearInterval(this.heartbeat);
    clearInterval(this.watch);
    this.claimTimer = this.heartbeat = this.watch = undefined;
  }
}
