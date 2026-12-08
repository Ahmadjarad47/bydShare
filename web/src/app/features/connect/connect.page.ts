import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { MirrorSession } from '../../core/session/mirror-session';
import { AppIcon } from '../../shared/app-icon';
import { SettingsDialog } from '../dialogs/settings.dialog';

/**
 * The waiting screen: one big status line, at most one primary action ("try again", only after a few
 * failures), a three-step hint, and a single "الإعدادات" entry. Connecting itself needs no input.
 */
@Component({
  selector: 'app-connect-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [AppIcon],
  template: `
    <main class="connect" [attr.data-tone]="status().tone" role="status" aria-live="polite">
      <img class="logo" src="logo.svg" alt="" width="112" height="112" />
      <h1 class="headline">{{ status().headline }}</h1>
      @if (status().detail) {
        <p class="detail">{{ status().detail }}</p>
      }
      @if (status().busy) {
        <div class="dots" aria-hidden="true"><i></i><i></i><i></i></div>
      }
      @if (status().canRetry) {
        <button class="btn btn--hero big retry" (click)="session.retryNow()">أعد المحاولة</button>
      }
      @if (status().canTakeOver) {
        <button class="btn btn--hero big takeover" (click)="session.takeOver()">اعرض هنا</button>
      }
      @if (status().tone !== 'error') {
        <ol class="steps">
          <li><app-icon name="wifi" [size]="26" /><span>فعّل هوتسبوت الجوال</span></li>
          <li><app-icon name="link" [size]="26" /><span>تتصل الشاشة تلقائياً</span></li>
          <li><app-icon name="bell" [size]="26" /><span>اضغط الإشعار على الجوال</span></li>
        </ol>
      }
    </main>
    <button class="btn btn--ghost big settings" (click)="openSettings()">
      <app-icon name="settings" [size]="20" /><span>الإعدادات</span>
    </button>
    <a class="lite-link" href="legacy/index.html">النسخة الخفيفة</a>
    <p class="credit">تطوير: أحمد جراد (Ahmad Jarad)</p>
  `,
  styleUrl: './connect.page.scss',
})
export class ConnectPage {
  protected readonly session = inject(MirrorSession);
  private readonly dialog = inject(MatDialog);
  protected readonly status = this.session.status;

  protected openSettings(): void {
    this.dialog.open(SettingsDialog, { autoFocus: false, maxWidth: '92vw' });
  }
}
