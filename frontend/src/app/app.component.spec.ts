import { Location } from '@angular/common';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';

import { AppComponent } from './app.component';
import { routes } from './app.routes';
import { THEME_STORAGE_KEY, ThemeService } from './core/services/theme.service';

describe('AppComponent', () => {
  beforeEach(async () => {
    window.localStorage.removeItem(THEME_STORAGE_KEY);

    await TestBed.configureTestingModule({
      imports: [AppComponent],
      providers: [provideRouter(routes)],
    }).compileComponents();
  });

  afterEach(() => {
    window.localStorage.removeItem(THEME_STORAGE_KEY);
  });

  it('renders the responsive shell landmarks and navigation links', () => {
    const fixture = TestBed.createComponent(AppComponent);
    fixture.detectChanges();
    const compiled = fixture.nativeElement as HTMLElement;

    expect(compiled.querySelector('.brand-title')?.textContent?.trim()).toBe('TodoApp');
    expect(compiled.querySelector('main#main-content')).not.toBeNull();
    expect(compiled.querySelector('footer.app-footer')).not.toBeNull();

    const navLinks = Array.from(compiled.querySelectorAll('.desktop-nav .nav-link')).map((el) =>
      el.textContent?.trim()
    );
    expect(navLinks).toEqual(['Todos', 'Statistics']);
  });

  it('redirects root path to /todos and navigates to /statistics', async () => {
    const fixture = TestBed.createComponent(AppComponent);
    const router = TestBed.inject(Router);
    const location = TestBed.inject(Location);

    fixture.detectChanges();
    await router.navigateByUrl('/');
    fixture.detectChanges();
    await fixture.whenStable();

    expect(location.path()).toBe('/todos');
    expect((fixture.nativeElement as HTMLElement).querySelector('#todos-heading')?.textContent).toContain(
      'Todos'
    );

    await router.navigateByUrl('/statistics');
    fixture.detectChanges();
    await fixture.whenStable();

    expect(location.path()).toBe('/statistics');
    expect(
      (fixture.nativeElement as HTMLElement).querySelector('#statistics-heading')?.textContent
    ).toContain('Statistics');
  });

  it('toggles theme preference and persists it in localStorage', () => {
    const fixture = TestBed.createComponent(AppComponent);
    const themeService = TestBed.inject(ThemeService);
    themeService.setTheme('light');
    fixture.detectChanges();

    const toggleButton = (fixture.nativeElement as HTMLElement).querySelector(
      '.theme-toggle'
    ) as HTMLButtonElement;
    toggleButton.click();
    fixture.detectChanges();

    expect(themeService.theme()).toBe('dark');
    expect(window.localStorage.getItem(THEME_STORAGE_KEY)).toBe('dark');
  });

  it('toggles the mobile navigation menu open and closed', () => {
    const fixture = TestBed.createComponent(AppComponent);
    fixture.detectChanges();
    const host = fixture.nativeElement as HTMLElement;

    expect(host.querySelector('#mobile-navigation')).toBeNull();

    const menuButton = host.querySelector('.menu-toggle') as HTMLButtonElement;
    menuButton.click();
    fixture.detectChanges();

    expect(host.querySelector('#mobile-navigation')).not.toBeNull();

    const mobileLink = host.querySelector('.mobile-nav-link') as HTMLAnchorElement;
    mobileLink.click();
    fixture.detectChanges();

    expect(host.querySelector('#mobile-navigation')).toBeNull();
  });
});
