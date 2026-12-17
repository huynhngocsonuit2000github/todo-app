import { DOCUMENT, Location } from '@angular/common';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { of } from 'rxjs';

import { AppComponent } from './app.component';
import { routes } from './app.routes';
import { AuthUserDto } from './core/models/todo.models';
import { AuthService } from './core/services/auth.service';
import { THEME_STORAGE_KEY, ThemeService } from './core/services/theme.service';
import { TODO_API_SERVICE } from './core/services/todo-api.token';
import { TodoMockService } from './core/services/todo-mock.service';

class StubAuthService {
  readonly userSignal = signal<AuthUserDto | null>({
    id: 'user-1',
    email: 'user@example.com',
  });
  readonly isAuthenticated = () => this.userSignal() !== null;
  readonly currentUser = this.userSignal.asReadonly();

  ensureSessionInitialized = jasmine
    .createSpy('ensureSessionInitialized')
    .and.callFake(() => Promise.resolve(this.isAuthenticated()));

  logout = jasmine.createSpy('logout').and.callFake(() => {
    this.userSignal.set(null);
    return of(void 0);
  });
}

describe('AppComponent', () => {
  let stubAuth: StubAuthService;

  beforeEach(async () => {
    window.localStorage.removeItem(THEME_STORAGE_KEY);
    stubAuth = new StubAuthService();

    await TestBed.configureTestingModule({
      imports: [AppComponent],
      providers: [
        provideRouter(routes),
        { provide: AuthService, useValue: stubAuth },
        { provide: TODO_API_SERVICE, useExisting: TodoMockService },
      ],
    }).compileComponents();
  });

  afterEach(() => {
    window.localStorage.removeItem(THEME_STORAGE_KEY);
    const doc = TestBed.inject(DOCUMENT);
    doc.documentElement.removeAttribute('data-theme');
    doc.documentElement.style.colorScheme = '';
  });

  it('renders the responsive shell landmarks and navigation links when authenticated', () => {
    const fixture = TestBed.createComponent(AppComponent);
    fixture.detectChanges();
    const compiled = fixture.nativeElement as HTMLElement;

    expect(compiled.querySelector('.brand-title')?.textContent?.trim()).toBe('TodoApp');
    expect(compiled.querySelector('main#main-content')).not.toBeNull();
    expect(compiled.querySelector('footer.app-footer')).not.toBeNull();
    expect(compiled.querySelector('.user-email')?.textContent?.trim()).toBe('user@example.com');
    expect(compiled.querySelector('.logout-button')?.textContent?.trim()).toBe('Logout');

    const navLinks = Array.from(compiled.querySelectorAll('.desktop-nav .nav-link')).map((el) =>
      el.textContent?.trim()
    );
    expect(navLinks).toEqual(['Todos', 'Projects', 'Kanban', 'Calendar', 'Statistics', 'Settings']);
  });

  it('redirects root path to /todos and navigates to /calendar and /statistics when authenticated', async () => {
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

    await router.navigateByUrl('/calendar');
    fixture.detectChanges();
    await fixture.whenStable();

    expect(location.path()).toBe('/calendar');
    expect(
      (fixture.nativeElement as HTMLElement).querySelector('#calendar-heading')?.textContent
    ).toContain('Calendar');

    await router.navigateByUrl('/statistics');
    fixture.detectChanges();
    await fixture.whenStable();

    expect(location.path()).toBe('/statistics');
    expect(
      (fixture.nativeElement as HTMLElement).querySelector('#statistics-heading')?.textContent
    ).toContain('Statistics');
  });

  it('redirects unauthenticated navigation to /login and logs out back to /login', async () => {
    const fixture = TestBed.createComponent(AppComponent);
    const router = TestBed.inject(Router);
    const location = TestBed.inject(Location);

    fixture.detectChanges();
    await router.navigateByUrl('/todos');
    fixture.detectChanges();
    await fixture.whenStable();
    expect(location.path()).toBe('/todos');

    const logoutButton = (fixture.nativeElement as HTMLElement).querySelector(
      '.logout-button'
    ) as HTMLButtonElement;
    logoutButton.click();
    fixture.detectChanges();
    await fixture.whenStable();

    expect(stubAuth.logout).toHaveBeenCalled();
    expect(location.path()).toBe('/login');
    expect((fixture.nativeElement as HTMLElement).querySelector('.desktop-nav')).toBeNull();
    expect((fixture.nativeElement as HTMLElement).querySelector('.guest-nav')).not.toBeNull();

    await router.navigateByUrl('/statistics');
    fixture.detectChanges();
    await fixture.whenStable();
    expect(location.path()).toBe('/login?returnUrl=%2Fstatistics');
  });

  it('toggles theme preference and persists it in localStorage', () => {
    const fixture = TestBed.createComponent(AppComponent);
    const themeService = TestBed.inject(ThemeService);
    const doc = TestBed.inject(DOCUMENT);
    themeService.setTheme('light');
    fixture.detectChanges();

    const host = fixture.nativeElement as HTMLElement;
    const toggleButton = host.querySelector('.theme-toggle') as HTMLButtonElement;
    expect(toggleButton.getAttribute('aria-pressed')).toBe('false');
    expect(toggleButton.getAttribute('aria-label')).toBe('Switch to dark theme');
    expect(host.querySelector('.footer-meta')?.textContent?.trim()).toBe('Theme: light');

    toggleButton.click();
    fixture.detectChanges();

    expect(themeService.theme()).toBe('dark');
    expect(window.localStorage.getItem(THEME_STORAGE_KEY)).toBe('dark');
    expect(doc.documentElement.getAttribute('data-theme')).toBe('dark');
    expect(doc.documentElement.style.colorScheme).toBe('dark');
    expect(toggleButton.getAttribute('aria-pressed')).toBe('true');
    expect(toggleButton.getAttribute('aria-label')).toBe('Switch to light theme');
    expect(host.querySelector('.footer-meta')?.textContent?.trim()).toBe('Theme: dark');
  });

  it('restores persisted dark and light modes across simulated reloads', async () => {
    const firstFixture = TestBed.createComponent(AppComponent);
    const firstThemeService = TestBed.inject(ThemeService);
    firstThemeService.setTheme('light');
    firstFixture.detectChanges();

    (firstFixture.nativeElement as HTMLElement)
      .querySelector<HTMLButtonElement>('.theme-toggle')
      ?.click();
    firstFixture.detectChanges();
    expect(window.localStorage.getItem(THEME_STORAGE_KEY)).toBe('dark');

    TestBed.resetTestingModule();
    await TestBed.configureTestingModule({
      imports: [AppComponent],
      providers: [
        provideRouter(routes),
        { provide: AuthService, useValue: new StubAuthService() },
        { provide: TODO_API_SERVICE, useExisting: TodoMockService },
      ],
    }).compileComponents();

    const darkDoc = TestBed.inject(DOCUMENT);
    darkDoc.documentElement.removeAttribute('data-theme');
    darkDoc.documentElement.style.colorScheme = '';
    TestBed.inject(ThemeService).initialize();

    const reloadedDarkFixture = TestBed.createComponent(AppComponent);
    reloadedDarkFixture.detectChanges();
    const darkHost = reloadedDarkFixture.nativeElement as HTMLElement;

    expect(darkDoc.documentElement.getAttribute('data-theme')).toBe('dark');
    expect(darkHost.querySelector('.theme-toggle')?.getAttribute('aria-pressed')).toBe('true');
    expect(darkHost.querySelector('.footer-meta')?.textContent?.trim()).toBe('Theme: dark');

    darkHost.querySelector<HTMLButtonElement>('.theme-toggle')?.click();
    reloadedDarkFixture.detectChanges();
    expect(window.localStorage.getItem(THEME_STORAGE_KEY)).toBe('light');

    TestBed.resetTestingModule();
    await TestBed.configureTestingModule({
      imports: [AppComponent],
      providers: [
        provideRouter(routes),
        { provide: AuthService, useValue: new StubAuthService() },
        { provide: TODO_API_SERVICE, useExisting: TodoMockService },
      ],
    }).compileComponents();

    const lightDoc = TestBed.inject(DOCUMENT);
    lightDoc.documentElement.removeAttribute('data-theme');
    lightDoc.documentElement.style.colorScheme = '';
    TestBed.inject(ThemeService).initialize();

    const reloadedLightFixture = TestBed.createComponent(AppComponent);
    reloadedLightFixture.detectChanges();
    const lightHost = reloadedLightFixture.nativeElement as HTMLElement;

    expect(lightDoc.documentElement.getAttribute('data-theme')).toBe('light');
    expect(lightHost.querySelector('.theme-toggle')?.getAttribute('aria-pressed')).toBe('false');
    expect(lightHost.querySelector('.footer-meta')?.textContent?.trim()).toBe('Theme: light');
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
