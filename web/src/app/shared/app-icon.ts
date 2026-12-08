import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { ICON_PATHS, IconName } from './icons';

/** Inline SVG line icon that inherits the text colour (`currentColor`). */
@Component({
  selector: 'app-icon',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <svg
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      stroke-width="1.9"
      stroke-linecap="round"
      stroke-linejoin="round"
      aria-hidden="true"
      focusable="false"
      [attr.width]="size()"
      [attr.height]="size()"
    >
      <path [attr.d]="path()" />
    </svg>
  `,
  styles: `
    :host { display: inline-flex; line-height: 0; flex: none; }
  `,
})
export class AppIcon {
  readonly name = input.required<IconName>();
  readonly size = input(22);
  protected readonly path = computed(() => ICON_PATHS[this.name()]);
}
