import { TestBed } from '@angular/core/testing';
import { StalenessTracker } from './net/staleness';
import { needsSecureTip, secureUrl } from './net/secure-context';
import { KeyFrameGate } from './video/keyframe-gate';
import { DEFAULT_FRAME_MS, frameDurationMs, liveEdgeTarget, MAX_FRAME_MS, MIN_FRAME_MS } from './video/frame-timing';
import { TouchTracker } from './input/touch-tracker';
import { TouchAction } from './protocol/payloads';
import { PacketSocket, SOCKET_FACTORY } from './net/packet-socket';
import { socketFactory } from '../testing/fakes';

describe('StalenessTracker', () => {
  it('is never stale before the first touch or after stop', () => {
    const t = new StalenessTracker(6000);
    expect(t.isStale(1e9)).toBe(false);
    t.touch(0);
    t.stop();
    expect(t.isStale(1e9)).toBe(false);
  });

  it('becomes stale only after the limit, and touch resets the clock', () => {
    const t = new StalenessTracker(6000);
    t.touch(1000);
    expect(t.isStale(7000)).toBe(false);
    expect(t.isStale(7001)).toBe(true);
    t.touch(7001);
    expect(t.isStale(13000)).toBe(false);
  });
});

describe('KeyFrameGate', () => {
  it('starts waiting for a key frame', () => {
    const g = new KeyFrameGate();
    expect(g.accept(false)).toBe(false);
    expect(g.accept(true)).toBe(true);
    expect(g.accept(false)).toBe(true);
  });

  it('after a loss skips deltas until a key frame and asks once per loss', () => {
    const g = new KeyFrameGate();
    g.accept(true);
    expect(g.markLost()).toBe(true);
    expect(g.markLost()).toBe(false);
    expect(g.accept(false)).toBe(false);
    expect(g.accept(true)).toBe(true);
    expect(g.markLost()).toBe(true);
  });

  it('reset waits again and allows a new request', () => {
    const g = new KeyFrameGate();
    g.accept(true);
    g.markLost();
    g.reset();
    expect(g.waitingForKeyFrame).toBe(true);
    expect(g.markLost()).toBe(true);
  });
});

describe('frameDurationMs', () => {
  it('uses the real spacing between frames', () => {
    expect(frameDurationMs(1_000_000, 1_016_667)).toBeCloseTo(16.667, 2);
    expect(frameDurationMs(0, 100_000)).toBe(100); // static screen: ~10 fps
  });

  it('falls back for the first frame and for non-increasing timestamps', () => {
    expect(frameDurationMs(null, 5)).toBe(DEFAULT_FRAME_MS);
    expect(frameDurationMs(5, 5, 20)).toBe(20);
    expect(frameDurationMs(10, 5, 20)).toBe(20);
  });

  it('clamps to 1..200 ms', () => {
    expect(frameDurationMs(0, 100)).toBe(MIN_FRAME_MS);
    expect(frameDurationMs(0, 5_000_000)).toBe(MAX_FRAME_MS);
  });
});

describe('liveEdgeTarget', () => {
  const r = (start: number, end: number) => ({ start, end });

  it('does nothing without buffered data or when playing at the edge', () => {
    expect(liveEdgeTarget(0, [], 4)).toBeNull();
    expect(liveEdgeTarget(9.9, [r(0, 10)], 4)).toBeNull();
  });

  it('jumps forward when too far behind the newest data', () => {
    expect(liveEdgeTarget(2, [r(0, 10)], 4)).toBeCloseTo(9.95);
  });

  it('recovers when the playhead is ahead of everything buffered', () => {
    expect(liveEdgeTarget(11, [r(0, 10)], 4)).toBeCloseTo(9.95);
  });

  it('skips a gap: playhead stranded before the newest range', () => {
    expect(liveEdgeTarget(5.2, [r(0, 5), r(5.3, 5.5)], 4)).toBe(5.3);
  });

  it('handles an underrun: stalled while data exists ahead', () => {
    expect(liveEdgeTarget(9.6, [r(0, 9.9)], 2)).toBeCloseTo(9.85);
  });

  it('does not seek when stalled only because almost no data is ahead', () => {
    expect(liveEdgeTarget(9.85, [r(0, 9.9)], 2)).toBeNull();
  });
});

describe('secure context tip', () => {
  const http = { protocol: 'http:', hostname: '192.168.43.1' };

  it('is needed only on plain http in a non-secure context', () => {
    expect(needsSecureTip(false, http)).toBe(true);
    expect(needsSecureTip(true, http)).toBe(false);
    expect(needsSecureTip(false, { protocol: 'https:', hostname: 'x' })).toBe(false);
    expect(needsSecureTip(undefined, http)).toBe(false);
    expect(needsSecureTip(false, { protocol: 'http:', hostname: '' })).toBe(false);
  });

  it('suggests the https address on port 27185, bracketing IPv6', () => {
    expect(secureUrl(http)).toBe('https://192.168.43.1:27185');
    expect(secureUrl({ protocol: 'http:', hostname: 'fe80::1' })).toBe('https://[fe80::1]:27185');
    expect(secureUrl({ protocol: 'http:', hostname: '[::1]' })).toBe('https://[::1]:27185');
  });
});

describe('TouchTracker: per-pointer move throttle (pinch regression)', () => {
  it('lets both fingers move at the same instant; each is throttled on its own', () => {
    const events: [TouchAction, number][] = [];
    const tracker = new TouchTracker((a, id) => events.push([a, id]));
    tracker.down(1, 0, 0);
    tracker.down(2, 0, 0);

    tracker.move(1, 0.1, 0, 100);
    tracker.move(2, 0.9, 0, 100); // same timestamp: must not be starved by finger 1
    tracker.move(1, 0.2, 0, 102); // < 8.3 ms after its own last move: dropped
    tracker.move(2, 0.8, 0, 102);
    tracker.move(1, 0.3, 0, 109);
    tracker.move(2, 0.7, 0, 109);

    const moves = events.filter((e) => e[0] === TouchAction.Move).map((e) => e[1]);
    expect(moves).toEqual([0, 1, 0, 1]);
  });

  it('a pointer that lifts and re-presses starts with a fresh throttle', () => {
    const events: TouchAction[] = [];
    const tracker = new TouchTracker((a) => events.push(a));
    tracker.down(1, 0, 0);
    tracker.move(1, 0, 0, 100);
    tracker.up(1, 0, 0);
    tracker.down(1, 0, 0);
    tracker.move(1, 0, 0, 101);
    expect(events.filter((a) => a === TouchAction.Move).length).toBe(2);
  });
});

describe('PacketSocket.drop (dead link recovery)', () => {
  let factory: ReturnType<typeof socketFactory>;
  let socket: PacketSocket;

  beforeEach(() => {
    vi.useFakeTimers();
    factory = socketFactory();
    TestBed.configureTestingModule({ providers: [{ provide: SOCKET_FACTORY, useValue: factory.create }] });
    socket = TestBed.inject(PacketSocket);
  });

  afterEach(() => {
    socket.disconnect();
    vi.useRealTimers();
  });

  it('abandons an open connection immediately and reconnects after the backoff', () => {
    const closed = vi.fn();
    socket.onClose = closed;
    socket.connect('ws://phone/ws');
    factory.sockets[0].open();
    socket.drop();

    expect(closed).toHaveBeenCalledOnce();
    expect(factory.sockets[0].closed).toBe(true);
    expect(socket.state()).toBe('waiting');
    expect(socket.failures()).toBe(1);
    vi.advanceTimersByTime(500);
    expect(factory.sockets.length).toBe(2);
  });

  it('events from the dropped socket are ignored afterwards', () => {
    const received = vi.fn();
    socket.onPacket = received;
    socket.connect('ws://phone/ws');
    const old = factory.sockets[0];
    old.open();
    socket.drop();
    old.receivePacket(8);
    expect(received).not.toHaveBeenCalled();
  });

  it('is a no-op when idle or when not connected', () => {
    socket.drop();
    expect(socket.state()).toBe('idle');
    socket.connect('ws://phone/ws');
    socket.disconnect();
    socket.drop();
    expect(socket.state()).toBe('idle');
  });
});
