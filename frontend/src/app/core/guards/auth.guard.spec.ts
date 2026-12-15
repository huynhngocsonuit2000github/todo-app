import { TestBed } from '@angular/core/testing';
import {
  ActivatedRouteSnapshot,
  Router,
  RouterStateSnapshot,
  UrlTree,
  provideRouter,
} from '@angular/router';

import { AuthService } from '../services/auth.service';
import { authGuard, guestGuard, sanitizeReturnUrl } from './auth.guard';

describe('authGuard and guestGuard', () => {
  let router: Router;
  let mockAuthService: {
    ensureSessionInitialized: jasmine.Spy;
    isAuthenticated: jasmine.Spy;
  };

  beforeEach(() => {
    mockAuthService = {
      ensureSessionInitialized: jasmine.createSpy('ensureSessionInitialized'),
      isAuthenticated: jasmine.createSpy('isAuthenticated'),
    };

    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: AuthService, useValue: mockAuthService },
      ],
    });

    router = TestBed.inject(Router);
  });

  it('allows authenticated users through authGuard', async () => {
    mockAuthService.ensureSessionInitialized.and.returnValue(Promise.resolve(true));
    mockAuthService.isAuthenticated.and.returnValue(true);

    const result = await TestBed.runInInjectionContext(() =>
      authGuard({} as ActivatedRouteSnapshot, { url: '/kanban' } as RouterStateSnapshot)
    );

    expect(result).toBeTrue();
  });

  it('redirects unauthenticated users from authGuard to /login with safe returnUrl', async () => {
    mockAuthService.ensureSessionInitialized.and.returnValue(Promise.resolve(false));
    mockAuthService.isAuthenticated.and.returnValue(false);

    const result = await TestBed.runInInjectionContext(() =>
      authGuard({} as ActivatedRouteSnapshot, { url: '/calendar' } as RouterStateSnapshot)
    );

    expect(result).toBeInstanceOf(UrlTree);
    expect(router.serializeUrl(result as UrlTree)).toBe('/login?returnUrl=%2Fcalendar');
  });

  it('sanitizes unsafe returnUrl values', () => {
    expect(sanitizeReturnUrl('https://evil.example')).toBe('/todos');
    expect(sanitizeReturnUrl('//evil.example')).toBe('/todos');
    expect(sanitizeReturnUrl('/login')).toBe('/todos');
    expect(sanitizeReturnUrl('/todos?status=active')).toBe('/todos?status=active');
  });

  it('redirects authenticated users away from guest routes via guestGuard', async () => {
    mockAuthService.ensureSessionInitialized.and.returnValue(Promise.resolve(true));
    mockAuthService.isAuthenticated.and.returnValue(true);

    const result = await TestBed.runInInjectionContext(() =>
      guestGuard({} as ActivatedRouteSnapshot, { url: '/login' } as RouterStateSnapshot)
    );

    expect(result).toBeInstanceOf(UrlTree);
    expect(router.serializeUrl(result as UrlTree)).toBe('/todos');
  });

  it('allows unauthenticated users to enter guest routes via guestGuard', async () => {
    mockAuthService.ensureSessionInitialized.and.returnValue(Promise.resolve(false));
    mockAuthService.isAuthenticated.and.returnValue(false);

    const result = await TestBed.runInInjectionContext(() =>
      guestGuard({} as ActivatedRouteSnapshot, { url: '/login' } as RouterStateSnapshot)
    );

    expect(result).toBeTrue();
  });
});
