import { DOCUMENT } from '@angular/common';
import { TestBed } from '@angular/core/testing';

import { THEME_STORAGE_KEY, ThemeService } from './theme.service';

describe('ThemeService', () => {
  let service: ThemeService;
  let doc: Document;

  const mockMatchMedia = (matches: boolean): jasmine.Spy =>
    spyOn(window, 'matchMedia').and.returnValue({
      matches,
      media: '(prefers-color-scheme: dark)',
      onchange: null,
      addListener: () => undefined,
      removeListener: () => undefined,
      addEventListener: () => undefined,
      removeEventListener: () => undefined,
      dispatchEvent: () => false,
    });

  beforeEach(() => {
    window.localStorage.removeItem(THEME_STORAGE_KEY);
    TestBed.configureTestingModule({});
    service = TestBed.inject(ThemeService);
    doc = TestBed.inject(DOCUMENT);
    doc.documentElement.removeAttribute('data-theme');
    doc.documentElement.style.colorScheme = '';
  });

  afterEach(() => {
    window.localStorage.removeItem(THEME_STORAGE_KEY);
    doc.documentElement.removeAttribute('data-theme');
    doc.documentElement.style.colorScheme = '';
  });

  it('defaults to light theme when storage is empty and dark preference is false', () => {
    mockMatchMedia(false);

    service.initialize();

    expect(service.theme()).toBe('light');
    expect(service.isDark()).toBeFalse();
    expect(doc.documentElement.getAttribute('data-theme')).toBe('light');
    expect(doc.documentElement.style.colorScheme).toBe('light');
  });

  it('defaults to dark theme when storage is empty and prefers-color-scheme is dark', () => {
    mockMatchMedia(true);

    service.initialize();

    expect(service.theme()).toBe('dark');
    expect(service.isDark()).toBeTrue();
    expect(doc.documentElement.getAttribute('data-theme')).toBe('dark');
    expect(doc.documentElement.style.colorScheme).toBe('dark');
  });

  it('restores persisted dark theme from localStorage on initialize', () => {
    window.localStorage.setItem(THEME_STORAGE_KEY, 'dark');

    service.initialize();

    expect(service.theme()).toBe('dark');
    expect(service.isDark()).toBeTrue();
    expect(doc.documentElement.getAttribute('data-theme')).toBe('dark');
    expect(doc.documentElement.style.colorScheme).toBe('dark');
  });

  it('prefers persisted light theme in localStorage over system dark preference', () => {
    window.localStorage.setItem(THEME_STORAGE_KEY, 'light');
    mockMatchMedia(true);

    service.initialize();

    expect(service.theme()).toBe('light');
    expect(service.isDark()).toBeFalse();
    expect(doc.documentElement.getAttribute('data-theme')).toBe('light');
    expect(doc.documentElement.style.colorScheme).toBe('light');
  });

  it('ignores invalid localStorage values and falls back safely', () => {
    window.localStorage.setItem(THEME_STORAGE_KEY, 'sepia');
    mockMatchMedia(false);

    service.initialize();

    expect(service.theme()).toBe('light');
    expect(doc.documentElement.getAttribute('data-theme')).toBe('light');
  });

  it('persists theme changes to localStorage and toggles between light and dark', () => {
    service.setTheme('light');
    expect(window.localStorage.getItem(THEME_STORAGE_KEY)).toBe('light');

    const toggled = service.toggleTheme();

    expect(toggled).toBe('dark');
    expect(service.theme()).toBe('dark');
    expect(window.localStorage.getItem(THEME_STORAGE_KEY)).toBe('dark');
    expect(doc.documentElement.getAttribute('data-theme')).toBe('dark');
    expect(doc.documentElement.style.colorScheme).toBe('dark');
  });

  it('persists light and dark modes across re-initialization (reload simulation)', () => {
    service.setTheme('dark');

    TestBed.resetTestingModule();
    TestBed.configureTestingModule({});
    doc = TestBed.inject(DOCUMENT);
    doc.documentElement.removeAttribute('data-theme');
    doc.documentElement.style.colorScheme = '';

    const reloadedDarkService = TestBed.inject(ThemeService);
    reloadedDarkService.initialize();

    expect(reloadedDarkService.theme()).toBe('dark');
    expect(reloadedDarkService.isDark()).toBeTrue();
    expect(doc.documentElement.getAttribute('data-theme')).toBe('dark');

    reloadedDarkService.toggleTheme();

    TestBed.resetTestingModule();
    TestBed.configureTestingModule({});
    doc = TestBed.inject(DOCUMENT);
    doc.documentElement.removeAttribute('data-theme');
    doc.documentElement.style.colorScheme = '';

    const reloadedLightService = TestBed.inject(ThemeService);
    reloadedLightService.initialize();

    expect(reloadedLightService.theme()).toBe('light');
    expect(reloadedLightService.isDark()).toBeFalse();
    expect(doc.documentElement.getAttribute('data-theme')).toBe('light');
  });

  it('handles localStorage read and write errors gracefully', () => {
    mockMatchMedia(false);
    spyOn(Storage.prototype, 'getItem').and.throwError('Storage unavailable');
    spyOn(Storage.prototype, 'setItem').and.throwError('Storage quota exceeded');

    expect(() => service.initialize()).not.toThrow();
    expect(service.theme()).toBe('light');

    expect(() => service.setTheme('dark')).not.toThrow();
    expect(service.theme()).toBe('dark');
    expect(doc.documentElement.getAttribute('data-theme')).toBe('dark');
  });
});
