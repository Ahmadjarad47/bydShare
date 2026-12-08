import { DOCUMENT } from '@angular/common';
import {
  ChangeDetectionStrategy, Component, ElementRef, OnDestroy, afterNextRender, computed, inject, signal, viewChild,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { ResolvedApp } from '../../core/apps/app-catalog';
import { AudioPlayer } from '../../core/audio/audio-player';
import { mapTouch, NormalizedPoint, placeVideo, Rect } from '../../core/display/display-mode';
import { TouchTracker } from '../../core/input/touch-tracker';
import { KeyCode } from '../../core/protocol/payloads';
import { MirrorSession } from '../../core/session/mirror-session';
import { SettingsService } from '../../core/settings/settings.service';
import { VideoPipeline } from '../../core/video/video-pipeline';
import { SettingsDialog } from '../dialogs/settings.dialog';
import { TextDialog } from '../dialogs/text.dialog';

const CHROME_HIDE_MS = 4000;
const NO_RECT: Rect = { x: 0, y: 0, width: 0, height: 0 };

/**
 * The full-screen mirror. Everything except the picture is hidden until the user touches the bottom edge, and
 * hides again by itself. Touches on the picture go straight to the phone.
 */
@Component({
  selector: 'app-mirror-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButtonModule],
  templateUrl: './mirror.page.html',
  styleUrl: './mirror.page.scss',
})
export class MirrorPage implements OnDestroy {
  protected readonly session = inject(MirrorSession);
  protected readonly settings = inject(SettingsService);
  protected readonly audio = inject(AudioPlayer);
  private readonly video = inject(VideoPipeline);
  private readonly dialog = inject(MatDialog);
  private readonly document = inject(DOCUMENT);

  private readonly stage = viewChild.required<ElementRef<HTMLElement>>('stage');
  private readonly canvas = viewChild.required<ElementRef<HTMLCanvasElement>>('canvas');
  private readonly videoElement = viewChild.required<ElementRef<HTMLVideoElement>>('video');

  protected readonly KeyCode = KeyCode;
  protected readonly chromeVisible = signal(false);
  protected readonly fullscreen = signal(false);
  private readonly stageSize = signal({ width: 0, height: 0 });

  /** Where the picture sits inside the stage (CSS px), per display mode. */
  protected readonly placement = computed<Rect>(() => {
    const config = this.session.config();
    const { width, height } = this.stageSize();
    return config ? placeVideo(this.settings.displayMode(), width, height, config.width, config.height) : NO_RECT;
  });

  protected readonly showAudioPrompt = computed(() => this.session.audioAvailable() && this.settings.audio() && !this.audio.enabled());

  protected readonly statsText = computed(() => {
    const s = this.session.stats();
    const c = this.session.config();
    const parts = [
      c ? `${c.width}×${c.height}` : '',
      `${s.fps.toFixed(0)} fps`,
      `${(s.bitrateKbps / 1000).toFixed(1)} Mbps`,
      s.rttMs >= 0 ? `RTT ${s.rttMs} ms` : '',
      `decode ${s.decodeMs.toFixed(1)} ms`,
      `drops ${s.droppedFrames}`,
      this.session.rendererKind(),
    ];
    return parts.filter(Boolean).join(' · ');
  });

  private readonly tracker = new TouchTracker((action, id, x, y) => this.session.sendTouch(action, id, x, y));
  private readonly point: NormalizedPoint = { x: 0, y: 0 };
  private hideTimer: ReturnType<typeof setTimeout> | undefined;
  private stageLeft = 0;
  private stageTop = 0;
  private readonly onResize = (): void => this.measure();
  private readonly onFullscreenChange = (): void => {
    this.fullscreen.set(this.document.fullscreenElement !== null);
    this.measure();
  };

  constructor() {
    afterNextRender(() => {
      this.video.attach(
        this.canvas().nativeElement,
        this.videoElement().nativeElement,
        () => this.session.requestKeyFrame(),
        (kind) => this.session.rendererKind.set(kind),
      );
      this.measure();
      const view = this.document.defaultView;
      view?.addEventListener('resize', this.onResize);
      this.document.addEventListener('fullscreenchange', this.onFullscreenChange);
    });
  }

  ngOnDestroy(): void {
    clearTimeout(this.hideTimer);
    this.tracker.cancel();
    this.video.detach();
    this.document.defaultView?.removeEventListener('resize', this.onResize);
    this.document.removeEventListener('fullscreenchange', this.onFullscreenChange);
  }

  // ---- touch on the picture ----

  protected onPointerDown(event: PointerEvent): void {
    this.enableAudioOnGesture();
    this.stage().nativeElement.setPointerCapture?.(event.pointerId);
    if (this.map(event)) this.tracker.down(event.pointerId, this.point.x, this.point.y);
  }

  protected onPointerMove(event: PointerEvent): void {
    this.map(event);
    this.tracker.move(event.pointerId, this.point.x, this.point.y, event.timeStamp);
  }

  protected onPointerUp(event: PointerEvent): void {
    this.map(event);
    this.tracker.up(event.pointerId, this.point.x, this.point.y);
  }

  protected onPointerCancel(): void {
    this.tracker.cancel();
  }

  private map(event: PointerEvent): boolean {
    const config = this.session.config();
    if (!config) return false;
    const { width, height } = this.stageSize();
    return mapTouch(
      event.clientX - this.stageLeft, event.clientY - this.stageTop, width, height,
      config.width, config.height, this.settings.displayMode(), this.point,
    );
  }

  // ---- control bar ----

  protected showChrome(): void {
    this.enableAudioOnGesture();
    this.chromeVisible.set(true);
    clearTimeout(this.hideTimer);
    this.hideTimer = setTimeout(() => this.chromeVisible.set(false), CHROME_HIDE_MS);
  }

  protected key(code: KeyCode): void {
    this.session.sendKey(code);
    this.showChrome();
  }

  protected launch(app: ResolvedApp): void {
    this.session.launchApp(app);
    this.showChrome();
  }

  protected enableAudio(): void {
    void this.audio.enable();
    this.showChrome();
  }

  protected toggleFullscreen(): void {
    if (this.document.fullscreenElement) void this.document.exitFullscreen();
    else void this.document.documentElement.requestFullscreen?.().catch(() => undefined);
    this.showChrome();
  }

  protected openKeyboard(): void {
    clearTimeout(this.hideTimer); // keep the bar while the dialog is open
    this.dialog
      .open(TextDialog, { autoFocus: 'textarea', maxWidth: '92vw' })
      .afterClosed()
      .subscribe((text?: string) => {
        if (text) this.session.sendText(text);
        this.showChrome();
      });
  }

  protected openSettings(): void {
    clearTimeout(this.hideTimer);
    this.dialog
      .open(SettingsDialog, { autoFocus: false, maxWidth: '92vw' })
      .afterClosed()
      .subscribe(() => this.showChrome());
  }

  private enableAudioOnGesture(): void {
    if (this.settings.audio() && this.session.audioAvailable() && !this.audio.enabled()) void this.audio.enable();
  }

  private measure(): void {
    const el = this.stage().nativeElement;
    const rect = el.getBoundingClientRect();
    this.stageLeft = rect.left;
    this.stageTop = rect.top;
    this.stageSize.set({ width: el.clientWidth, height: el.clientHeight });
  }
}
