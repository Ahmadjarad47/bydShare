import { TestBed } from '@angular/core/testing';
import { Packet, PacketType } from '../protocol/packet';
import { FakeSocket, parseSent, socketFactory } from '../../testing/fakes';
import { PacketSocket, SOCKET_FACTORY } from './packet-socket';

describe('PacketSocket', () => {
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

  it('starts idle, connects with an arraybuffer socket', () => {
    expect(socket.state()).toBe('idle');
    socket.connect('ws://phone/ws');
    expect(socket.state()).toBe('connecting');
    expect(factory.sockets[0].url).toBe('ws://phone/ws');
    expect(factory.sockets[0].binaryType).toBe('arraybuffer');
  });

  it('open: becomes open, resets failures and notifies', () => {
    const opened = vi.fn();
    socket.onOpen = opened;
    socket.connect('ws://phone/ws');
    factory.sockets[0].open();
    expect(socket.state()).toBe('open');
    expect(socket.failures()).toBe(0);
    expect(opened).toHaveBeenCalledOnce();
  });

  it('delivers decoded packets and ignores malformed or non-binary messages', () => {
    const received: Packet[] = [];
    socket.onPacket = (p) => received.push(p);
    socket.connect('ws://phone/ws');
    const s = factory.sockets[0];
    s.open();

    s.receivePacket(PacketType.Video, 1, 99, Uint8Array.of(1, 2, 3));
    s.receive(new ArrayBuffer(3)); // too short: ignored
    s.receive('text frame'); // not binary: ignored
    s.receivePacket(PacketType.Ping);

    expect(received.map((p) => p.type)).toEqual([PacketType.Video, PacketType.Ping]);
    expect(received[0].ptsUs).toBe(99);
    expect(Array.from(received[0].payload)).toEqual([1, 2, 3]);
    expect(socket.state()).toBe('open'); // the link survives garbage
  });

  it('reconnects with growing backoff and counts failures', () => {
    const closed = vi.fn();
    socket.onClose = closed;
    socket.connect('ws://phone/ws');
    factory.sockets[0].remoteClose();
    expect(socket.state()).toBe('waiting');
    expect(socket.failures()).toBe(1);
    expect(closed).toHaveBeenCalledOnce();

    vi.advanceTimersByTime(499);
    expect(factory.sockets.length).toBe(1);
    vi.advanceTimersByTime(1);
    expect(factory.sockets.length).toBe(2);
    expect(socket.state()).toBe('connecting');

    factory.sockets[1].remoteClose(); // second failure: 800 ms
    vi.advanceTimersByTime(799);
    expect(factory.sockets.length).toBe(2);
    vi.advanceTimersByTime(1);
    expect(factory.sockets.length).toBe(3);
    expect(socket.failures()).toBe(2);
  });

  it('a successful open resets backoff and failures', () => {
    socket.connect('ws://phone/ws');
    factory.sockets[0].remoteClose();
    vi.advanceTimersByTime(500);
    factory.sockets[1].open();
    expect(socket.failures()).toBe(0);
    factory.sockets[1].remoteClose();
    vi.advanceTimersByTime(500); // back to the initial delay
    expect(factory.sockets.length).toBe(3);
  });

  it('retryAfter() overrides the next backoff once (busy phone: knock slowly), then backoff resumes', () => {
    socket.connect('ws://phone/ws');
    factory.sockets[0].open();
    socket.retryAfter(5000);
    factory.sockets[0].remoteClose();
    vi.advanceTimersByTime(4999);
    expect(factory.sockets).toHaveLength(1);
    vi.advanceTimersByTime(2);
    expect(factory.sockets).toHaveLength(2);
    factory.sockets[1].remoteClose(); // plain failure: normal 500 ms backoff again
    vi.advanceTimersByTime(501);
    expect(factory.sockets).toHaveLength(3);
  });

  it('wake() skips the current wait', () => {
    socket.connect('ws://phone/ws');
    factory.sockets[0].remoteClose();
    socket.wake();
    expect(factory.sockets.length).toBe(2);
    expect(socket.state()).toBe('connecting');
  });

  it('wake() is a no-op unless waiting', () => {
    socket.wake();
    socket.connect('ws://phone/ws');
    socket.wake();
    expect(factory.sockets.length).toBe(1);
  });

  it('gives up on a connection attempt after 5 seconds and retries', () => {
    socket.connect('ws://phone/ws');
    vi.advanceTimersByTime(5000);
    expect(factory.sockets[0].closed).toBe(true);
    expect(socket.state()).toBe('waiting');
    vi.advanceTimersByTime(500);
    expect(factory.sockets.length).toBe(2);
  });

  it('an error event closes the socket and triggers the retry path', () => {
    socket.connect('ws://phone/ws');
    factory.sockets[0].onerror?.();
    expect(factory.sockets[0].closed).toBe(true);
    expect(socket.state()).toBe('waiting');
  });

  it('disconnect stops everything: no retry, socket closed, state idle', () => {
    socket.connect('ws://phone/ws');
    const first = factory.sockets[0];
    first.open();
    socket.disconnect();
    expect(first.closed).toBe(true);
    expect(socket.state()).toBe('idle');
    vi.advanceTimersByTime(60_000);
    expect(factory.sockets.length).toBe(1);
  });

  it('events from a stale socket are ignored', () => {
    const received: Packet[] = [];
    socket.onPacket = (p) => received.push(p);
    socket.connect('ws://phone/ws');
    const old = factory.sockets[0];
    socket.connect('ws://phone/ws'); // replaces it
    old.receivePacket(PacketType.Ping);
    old.open();
    expect(received.length).toBe(0);
    expect(socket.state()).toBe('connecting');
  });

  it('a throwing factory schedules a retry instead of crashing', () => {
    let calls = 0;
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      providers: [{ provide: SOCKET_FACTORY, useValue: (url: string): FakeSocket => { if (calls++ === 0) throw new Error('boom'); return new FakeSocket(url); } }],
    });
    const s = TestBed.inject(PacketSocket);
    s.connect('ws://phone/ws');
    expect(s.state()).toBe('waiting');
    vi.advanceTimersByTime(500);
    expect(s.state()).toBe('connecting');
    s.disconnect();
  });

  describe('send', () => {
    it('returns false when not open and encodes the packet when open', () => {
      expect(socket.send(PacketType.Ping)).toBe(false);
      socket.connect('ws://phone/ws');
      expect(socket.send(PacketType.Ping)).toBe(false); // still connecting
      factory.sockets[0].open();
      expect(socket.send(PacketType.Key, 0, 5, Uint8Array.of(1))).toBe(true);
      const sent = parseSent(factory.sockets[0].sent[0]);
      expect(sent.type).toBe(PacketType.Key);
      expect(sent.ptsUs).toBe(5);
      expect(Array.from(sent.payload)).toEqual([1]);
    });
  });
});
