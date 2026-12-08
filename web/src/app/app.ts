import { ChangeDetectionStrategy, Component, OnInit, inject } from '@angular/core';
import { ConnectPage } from './features/connect/connect.page';
import { MirrorPage } from './features/mirror/mirror.page';
import { SecureTip } from './features/tip/secure-tip';
import { MirrorSession } from './core/session/mirror-session';

/** Zero-config: connects on load; shows the video as soon as the phone streams, the waiting screen otherwise. */
@Component({
  selector: 'app-root',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ConnectPage, MirrorPage, SecureTip],
  template: `
    <app-secure-tip />
    @if (session.streaming()) {
      <app-mirror-page />
    } @else {
      <app-connect-page />
    }
  `,
})
export class App implements OnInit {
  protected readonly session = inject(MirrorSession);

  ngOnInit(): void {
    this.session.start();
  }
}
