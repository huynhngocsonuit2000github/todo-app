import { DOCUMENT, isPlatformBrowser } from '@angular/common';
import { Injectable, PLATFORM_ID, computed, inject, signal } from '@angular/core';

export type ThemeMode = 'light' | 'dark';

export const THEME_STORAGE_KEY = 'todoapp.theme';

/**
 * Manages the active CSS variable theme and persists user preference in localStorage.
 */
@Injectable({
  providedIn: 'root',
})
export class ThemeService {
  private readonly document = inject(DOCUMENT);
  private readonly platformId = inject(PLATFORM_ID);
  private readonly themeSignal = signal<ThemeMode>('light');

  readonly theme = this.themeSignal.asReadonly();
  readonly isDark = computed(() => this.themeSignal() === 'dark');

  initialize(): void {
    const resolvedTheme = this.resolveInitialTheme();
    this.applyTheme(resolvedTheme);
  }

  setTheme(theme: ThemeMode): void {
    this.applyTheme(theme);
    this.writeStoredTheme(theme);
  }

  toggleTheme(): ThemeMode {
    const nextTheme: ThemeMode = this.themeSignal() === 'dark' ? 'light' : 'dark';
    this.setTheme(nextTheme);
    return nextTheme;
  }

  private resolveInitialTheme(): ThemeMode {
    const stored = this.readStoredTheme();
    if (stored !== null) {
      return stored;
    }

    if (isPlatformBrowser(this.platformId)) {
      try {
        const prefersDark =
          typeof window !== 'undefined' &&
          typeof window.matchMedia === 'function' &&
          window.matchMedia('(prefers-color-scheme: dark)').matches;
        if (prefersDark) {
          return 'dark';
        }
      } catch {
        return 'light';
      }
    }

    return 'light';
  }

  private applyTheme(theme: ThemeMode): void {
    this.themeSignal.set(theme);

    const rootElement = this.document?.documentElement;
    if (rootElement) {
      rootElement.setAttribute('data-theme', theme);
      rootElement.style.colorScheme = theme;
    }
  }

  private readStoredTheme(): ThemeMode | null {
    if (!isPlatformBrowser(this.platformId)) {
      return null;
    }

    try {
      const value = window.localStorage.getItem(THEME_STORAGE_KEY);
      if (value === 'light' || value === 'dark') {
        return value;
      }
      return null;
    } catch {
      return null;
    }
  }

  private writeStoredTheme(theme: ThemeMode): void {
    if (!isPlatformBrowser(this.platformId)) {
      return;
    }

    try {
      window.localStorage.setItem(THEME_STORAGE_KEY, theme);
    } catch {
      // Ignore storage quota or security restrictions in constrained browser contexts.
    }
  }
}
