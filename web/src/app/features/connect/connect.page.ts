import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MirrorSession } from '../../core/session/mirror-session';
import { SettingsDialog } from '../dialogs/settings.dialog';

/**
 * The waiting screen: one big status line, at most one primary action ("try again", only after a few
 * failures), and a single "الإعدادات" entry. Connecting itself needs no input.
 */
@Component({
  selector: 'app-connect-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButtonModule, MatProgressSpinnerModule],
  template: `
    <main class="connect" [attr.data-tone]="status().tone" role="status" aria-live="polite">
      <img class="logo" src="logo.svg" alt="" width="96" height="96" />
      <h1 class="headline">{{ status().headline }}</h1>
      @if (status().detail) {
        <p class="detail">{{ status().detail }}</p>
      }
      @if (status().busy) {
        <mat-progress-spinner mode="indeterminate" diameter="40" aria-label="جارٍ الاتصال" />
      }
      @if (status().canRetry) {
        <button mat-flat-button class="big retry" (click)="session.retryNow()">أعد المحاولة</button>
      }
    </main>
    <button mat-button class="big settings" (click)="openSettings()">الإعدادات</button>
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
