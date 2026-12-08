import { DOCUMENT } from '@angular/common';
import { Injectable, computed, inject, signal } from '@angular/core';
import { ResolvedApp, resolveApps } from '../apps/app-catalog';
import { AudioPlayer } from '../audio/audio-player';
import { PacketSocket } from '../net/packet-socket';
import { StalenessTracker } from '../net/staleness';
import { Packet, PacketType, PROTOCOL_VERSION } from '../protocol/packet';
import {
  Codecs, ConfigPayload, decodeAppList, decodeConfig, encodeHello, encodeKey, encodeLaunchApp, encodeText,
  encodeTouch, KeyCode, TouchAction,
} from '../protocol/payloads';
import { SettingsService } from '../settings/settings.service';
import { EMPTY_STATS, SessionStats, StatsCalculator } from '../stats/stats-calculator';
import { RendererKind, VideoPipeline, videoSupported } from '../video/video-pipeline';
import { targetBox } from './resolution';
import { describeStatus } from './status';

const PING_EVERY_TICKS = 2;
const TICK_MS = 1000;
/** The phone answers our pings; this much silence means the link is dead (phone or hotspot switched off). */
export const SILENCE_LIMIT_MS = 6000;

/**
 * One streaming session with the phone: connects (by default to the host that served this page), says Hello,
 * routes every packet to video / audio / UI state, and sends input. Reconnection lives in {@link PacketSocket}.
 */
@Injectable({ providedIn: 'root' })
export class MirrorSession {
  private readonly socket = inject(PacketSocket);
  private readonly video = inject(VideoPipeline);
  private readonly audio = inject(AudioPlayer);
  private readonly settings = inject(SettingsService);
  private readonly document = inject(DOCUMENT);

  private readonly stats$ = new StatsCalculator();
  private timer: ReturnType<typeof setInterval> | undefined;
  private ticks = 0;
  private bytes = 0;
  private rttMs = -1;
  private readonly silence = new StalenessTracker(SILENCE_LIMIT_MS);

  /** Set once the phone sent its Config: it is streaming. */
  readonly config = signal<ConfigPayload | null>(null);
  readonly apps = signal<ResolvedApp[]>([]);
  readonly stats = signal<SessionStats>(EMPTY_STATS);
  readonly audioAvailable = signal(false);
  readonly rendererKind = signal<RendererKind | ''>('');
  readonly supported = videoSupported();

  readonly streaming = computed(() => this.config() !== null && this.socket.state() === 'open');
  readonly status = computed(() =>
    describeStatus({
      link: this.socket.state(),
      failures: this.socket.failures(),
      configured: this.config() !== null,
      supported: this.supported,
    }),
  );

  start(): void {
    this.socket.onOpen = () => this.handleOpen();
    this.socket.onClose = () => this.handleClose();
    this.socket.onPacket = (packet) => this.handlePacket(packet);
    this.socket.connect(this.url());
  }

  /** Reconnect with the current settings (e.g. after the manual address changed). */
  restart(): void {
    this.handleClose();
    this.socket.connect(this.url());
  }

  stop(): void {
    this.socket.disconnect();
    this.handleClose();
  }

  retryNow(): void {
    this.socket.wake();
  }

  // ---- input ----

  sendTouch(action: TouchAction, pointerId: number, x: number, y: number): void {
    this.socket.send(PacketType.Touch, 0, 0, encodeTouch({ action, pointerId, x, y }));
  }

  sendKey(key: KeyCode): void {
    this.socket.send(PacketType.Key, 0, 0, encodeKey(key));
  }

  sendText(text: string): void {
    if (text.length > 0) this.socket.send(PacketType.Text, 0, 0, encodeText(text));
  }

  launchApp(app: ResolvedApp): void {
    this.socket.send(PacketType.LaunchApp, 0, 0, encodeLaunchApp(app.package));
  }

  requestKeyFrame(): void {
    this.socket.send(PacketType.RequestKeyframe);
  }

  // ---- socket events ----

  url(): string {
    const location = this.document.location;
    const scheme = location.protocol === 'https:' ? 'wss' : 'ws';
    const host = this.settings.host() || location.host;
    return `${scheme}://${host}/ws`;
  }

  private handleOpen(): void {
    const view = this.document.defaultView;
    const dpr = view?.devicePixelRatio ?? 1;
    const box = targetBox(this.settings.resolution(), (view?.innerWidth ?? 1280) * dpr, (view?.innerHeight ?? 720) * dpr);
    this.socket.send(
      PacketType.Hello,
      0,
      0,
      encodeHello({
        protocolVersion: PROTOCOL_VERSION,
        // Not only our screen: the box the phone fits its picture into, per the resolution setting.
        screenWidth: box.width,
        screenHeight: box.height,
        densityDpi: Math.round(96 * dpr),
        codecs: [Codecs.Avc], // browsers decode H.264 everywhere; HEVC support is patchy
        wantsAudio: this.settings.audio(),
      }),
    );
    this.bytes = 0;
    this.ticks = 0;
    this.rttMs = -1;
    this.silence.touch(performance.now());
    clearInterval(this.timer);
    this.timer = setInterval(() => this.tick(), TICK_MS);
  }

  private handleClose(): void {
    this.silence.stop();
    clearInterval(this.timer);
    this.timer = undefined;
    this.config.set(null);
    this.apps.set([]);
    this.audioAvailable.set(false);
    this.stats.set(EMPTY_STATS);
    this.audio.flush();
  }

  /** Hot path: runs for every packet (~60 video + ~100 audio per second). */
  private handlePacket(packet: Packet): void {
    this.silence.touch(performance.now()); // any packet proves the phone is alive
    switch (packet.type) {
      case PacketType.Video:
        this.bytes += packet.payload.length;
        this.video.feed(packet);
        break;
      case PacketType.Audio:
        if (!this.settings.audio()) break;
        if (!this.audioAvailable()) this.audioAvailable.set(true);
        this.audio.push(packet.payload);
        break;
      case PacketType.Config: {
        const config = decodeConfig(packet.payload);
        this.audio.flush();
        this.video.configure(config.width, config.height);
        this.config.set(config);
        break;
      }
      case PacketType.Pong:
        this.rttMs = Math.max(0, Math.round((this.nowUs() - packet.ptsUs) / 1000));
        break;
      case PacketType.AppList:
        this.apps.set(resolveApps(decodeAppList(packet.payload)));
        break;
      default:
        break; // Bye and anything unknown: the socket closing is what matters
    }
  }

  private tick(): void {
    if (this.silence.isStale(performance.now())) {
      this.silence.stop();
      this.socket.drop(); // reconnect instead of waiting minutes for the OS to notice
      return;
    }
    if (this.ticks++ % PING_EVERY_TICKS === 0) this.socket.send(PacketType.Ping, 0, this.nowUs());
    const render = this.video.stats;
    this.stats.set(
      this.stats$.update(performance.now(), render.framesRendered, this.bytes, render.framesDropped, this.rttMs, render.decodeMs),
    );
    const kind = this.video.kind;
    if (kind && this.rendererKind() !== kind) this.rendererKind.set(kind);
  }

  private nowUs(): number {
    return Math.round(performance.now() * 1000);
  }
}
