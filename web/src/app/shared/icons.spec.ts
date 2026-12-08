import { TestBed } from '@angular/core/testing';
import { AppIcon } from './app-icon';
import { ICON_PATHS, IconName } from './icons';

describe('icons', () => {
  it('every path is SVG path data starting with a move-to', () => {
    for (const [name, d] of Object.entries(ICON_PATHS)) {
      expect(d, name).toMatch(/^M/);
      expect(d, name).toMatch(/^[MmLlHhVvCcSsQqTtAaZz0-9eE\s,.-]+$/);
    }
  });

  it('has the icons the UI uses', () => {
    for (const name of ['back', 'home', 'apps', 'volume-up', 'volume-down', 'keyboard', 'fullscreen', 'settings', 'close', 'wifi', 'link', 'bell', 'cast', 'check', 'alert']) {
      expect(ICON_PATHS, name).toHaveProperty(name);
    }
  });

  it('renders an inline svg with the right path, size and currentColor stroke', () => {
    const fixture = TestBed.createComponent(AppIcon);
    fixture.componentRef.setInput('name', 'home');
    fixture.componentRef.setInput('size', 30);
    fixture.detectChanges();
    const svg = fixture.nativeElement.querySelector('svg')!;
    expect(svg.getAttribute('width')).toBe('30');
    expect(svg.getAttribute('stroke')).toBe('currentColor');
    expect(svg.getAttribute('aria-hidden')).toBe('true');
    expect(svg.querySelector('path')!.getAttribute('d')).toBe(ICON_PATHS.home);
  });
});
