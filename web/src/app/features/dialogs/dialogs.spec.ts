import { TestBed } from '@angular/core/testing';
import { MatDialogRef } from '@angular/material/dialog';
import { MirrorSession } from '../../core/session/mirror-session';
import { SettingsService } from '../../core/settings/settings.service';
import { MemorySettings } from '../../testing/memory-settings';
import { SettingsDialog } from './settings.dialog';
import { TextDialog } from './text.dialog';

describe('SettingsDialog', () => {
  const session = { restart: vi.fn() };
  let ref: { close: ReturnType<typeof vi.fn> };
  let settings: SettingsService;
  let el: HTMLElement;

  beforeEach(async () => {
    session.restart.mockClear();
    ref = { close: vi.fn() };
    TestBed.configureTestingModule({
      providers: [
        { provide: MirrorSession, useValue: session },
        { provide: MatDialogRef, useValue: ref },
        MemorySettings,
      ],
    });
    settings = TestBed.inject(SettingsService);
    const fixture = TestBed.createComponent(SettingsDialog);
    fixture.detectChanges();
    await fixture.whenStable();
    el = fixture.nativeElement;
  });

  it('is titled الإعدادات and offers the four display modes (auto first)', () => {
    expect(el.querySelector('h2')?.textContent).toContain('الإعدادات');
    const labels = Array.from(el.querySelectorAll('mat-button-toggle')).map((t) => t.textContent?.trim());
    expect(labels).toEqual(['تلقائي', '720p', '1080p', 'الأصلية', 'تلقائي', 'ملاءمة', 'ملء', 'تمدد']);
  });

  it('choosing a display mode saves it', () => {
    const toggle = Array.from(el.querySelectorAll('mat-button-toggle button')).find((b) => b.textContent?.includes('تمدد')) as HTMLButtonElement;
    toggle.click();
    expect(settings.displayMode()).toBe('stretch');
  });

  it('offers the four resolutions; choosing one saves it and reconnects immediately', () => {
    const labels = Array.from(el.querySelectorAll('mat-button-toggle-group')[0].querySelectorAll('mat-button-toggle')).map((t) => t.textContent?.trim());
    expect(labels).toEqual(['تلقائي', '720p', '1080p', 'الأصلية']);

    const toggle = Array.from(el.querySelectorAll('mat-button-toggle button')).find((b) => b.textContent?.includes('1080p')) as HTMLButtonElement;
    toggle.click();
    expect(settings.resolution()).toBe('1080p');
    expect(session.restart).toHaveBeenCalledOnce();
  });

  it('audio and stats toggles save their state', () => {
    const toggles = Array.from(el.querySelectorAll('mat-slide-toggle button')) as HTMLButtonElement[];
    expect(toggles.length).toBe(2);
    toggles[0].click();
    expect(settings.audio()).toBe(false);
    toggles[1].click();
    expect(settings.showStats()).toBe(true);
  });

  it('keeps the manual address inside the folded "advanced" section', () => {
    const advanced = el.querySelector('details.advanced')!;
    expect(advanced.querySelector('input')).not.toBeNull();
    expect(advanced.hasAttribute('open')).toBe(false);
  });

  it('saving the address stores it and reconnects', () => {
    const input = el.querySelector('details input') as HTMLInputElement;
    input.value = ' 192.168.1.50:27184 ';
    (Array.from(el.querySelectorAll('details button')).find((b) => b.textContent?.includes('حفظ')) as HTMLButtonElement).click();
    expect(settings.host()).toBe('192.168.1.50:27184');
    expect(session.restart).toHaveBeenCalledOnce();
  });

  it('has a big "تم" button that closes the dialog', () => {
    const done = Array.from(el.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'تم') as HTMLButtonElement;
    expect(done.classList.contains('big')).toBe(true);
    done.click();
    expect(ref.close).toHaveBeenCalled();
  });
});

describe('TextDialog', () => {
  it('sends the typed text when "إرسال" is pressed and nothing when cancelled', async () => {
    const ref = { close: vi.fn() };
    TestBed.configureTestingModule({ providers: [{ provide: MatDialogRef, useValue: ref }] });
    const fixture = TestBed.createComponent(TextDialog);
    fixture.detectChanges();
    await fixture.whenStable();
    const el: HTMLElement = fixture.nativeElement;

    const box = el.querySelector('textarea') as HTMLTextAreaElement;
    box.value = 'مرحبا';
    box.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    const buttons = Array.from(el.querySelectorAll('button'));
    buttons.find((b) => b.textContent?.includes('إرسال'))!.click();
    expect(ref.close).toHaveBeenLastCalledWith('مرحبا');

    buttons.find((b) => b.textContent?.includes('إلغاء'))!.click();
    expect(ref.close).toHaveBeenLastCalledWith(''); // empty result: the page sends nothing
  });
});
