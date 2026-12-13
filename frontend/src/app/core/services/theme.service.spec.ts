import { DOCUMENT } from '@angular/common';
import { TestBed } from '@angular/core/testing';

import { THEME_STORAGE_KEY, ThemeService } from './theme.service';

describe('ThemeService', () => {
  let service: ThemeService;
  let doc: Document;

  beforeEach(() => {
    window.localStorage.removeItem(THEME_STORAGE_KEY);
    TestBed.configureTestingModule({});
    service = TestBed.inject(ThemeService);
    doc = TestBed.inject(DOCUMENT);
    doc.documentElement.removeAttribute('data-theme');
  });

  afterEach(() => {
    window.localStorage.removeItem(THEME_STORAGE_KEY);
    doc.documentElement.removeAttribute('data-theme');
  });

  it('defaults to light theme when storage is empty and dark preference is false', () => {
    spyOn(window, 'matchMedia').and.returnValue({
      matches: false,
      media: '(prefers-color-scheme: dark)',
      onchange: null,
      addListener: () => undefined,
      removeListener: () => undefined,
      addEventListener: () => undefined,
      removeEventListener: () => undefined,
      dispatchEvent: () => false,
    });

    service.initialize();

    expect(service.theme()).toBe('light');
    expect(service.isDark()).toBeFalse();
    expect(doc.documentElement.getAttribute('data-theme')).toBe('light');
  });

  it('restores persisted dark theme from localStorage on initialize', () => {
    window.localStorage.setItem(THEME_STORAGE_KEY, 'dark');

    service.initialize();

    expect(service.theme()).toBe('dark');
    expect(service.isDark()).toBeTrue();
    expect(doc.documentElement.getAttribute('data-theme')).toBe('dark');
  });

  it('ignores invalid localStorage values and falls back safely', () => {
    window.localStorage.setItem(THEME_STORAGE_KEY, 'sepia');
    spyOn(window, 'matchMedia').and.returnValue({
      matches: false,
      media: '(prefers-color-scheme: dark)',
      onchange: null,
      addListener: () => undefined,
      removeListener: () => undefined,
      addEventListener: () => undefined,
      removeEventListener: () => undefined,
      dispatchEvent: () => false,
    });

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
  });
});
