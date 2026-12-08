import { TabChannel, TabMessage } from '../core/session/tab-lock';

/** In-memory BroadcastChannel: a post reaches every other endpoint on the hub, synchronously. */
export class FakeHub {
  readonly endpoints = new Set<FakeEndpoint>();

  endpoint(): FakeEndpoint {
    return new FakeEndpoint(this);
  }
}

export class FakeEndpoint implements TabChannel {
  onMessage: ((message: TabMessage) => void) | null = null;
  closed = false;

  constructor(private readonly hub: FakeHub) {
    hub.endpoints.add(this);
  }

  post(message: TabMessage): void {
    if (this.closed) return;
    for (const other of [...this.hub.endpoints]) if (other !== this && !other.closed) other.onMessage?.(message);
  }

  close(): void {
    this.closed = true;
    this.onMessage = null;
    this.hub.endpoints.delete(this);
  }
}
