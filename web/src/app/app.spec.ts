import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { App } from './app';
import { MirrorSession } from './core/session/mirror-session';
import { ConnectPage } from './features/connect/connect.page';
import { MirrorPage } from './features/mirror/mirror.page';

@Component({ selector: 'app-connect-page', template: '<p class="connect">waiting</p>' })
class StubConnect {}

@Component({ selector: 'app-mirror-page', template: '<p class="mirror">video</p>' })
class StubMirror {}

describe('App', () => {
  const streaming = signal(false);
  const session = { streaming, start: vi.fn(), stop: vi.fn() };

  beforeEach(() => {
    streaming.set(false);
    session.start.mockClear();
    TestBed.configureTestingModule({ providers: [{ provide: MirrorSession, useValue: session }] });
    TestBed.overrideComponent(App, { remove: { imports: [ConnectPage, MirrorPage] }, add: { imports: [StubConnect, StubMirror] } });
  });

  it('connects by itself on load (zero configuration)', () => {
    TestBed.createComponent(App).detectChanges();
    expect(session.start).toHaveBeenCalledOnce();
  });

  it('shows the waiting screen until the phone streams', () => {
    const fixture = TestBed.createComponent(App);
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('.connect')).not.toBeNull();
    expect(fixture.nativeElement.querySelector('.mirror')).toBeNull();
  });

  it('switches to the video as soon as streaming starts, and back when it stops', () => {
    const fixture = TestBed.createComponent(App);
    fixture.detectChanges();

    streaming.set(true);
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('.mirror')).not.toBeNull();
    expect(fixture.nativeElement.querySelector('.connect')).toBeNull();

    streaming.set(false);
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('.connect')).not.toBeNull();
  });
});
