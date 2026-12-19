import { DOCUMENT } from '@angular/common';
import { provideHttpClient } from '@angular/common/http';
import {
  HttpTestingController,
  provideHttpClientTesting,
} from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';

import { AuthSessionResponse, TODO_API_ROUTES } from '../models/todo.models';
import { AuthService, CSRF_COOKIE_NAME, CSRF_HEADER_NAME } from './auth.service';
import { WorkspaceStateService } from './workspace-state.service';

describe('AuthService', () => {
  let service: AuthService;
  let httpMock: HttpTestingController;
  let doc: Document;

  const sampleSession: AuthSessionResponse = {
    accessToken: 'jwt-access-token',
    tokenType: 'Bearer',
    expiresAtUtc: '2026-12-15T10:15:00.000Z',
    sessionExpiresAtUtc: '2026-12-29T10:00:00.000Z',
    rememberMe: true,
    user: {
      id: 'user-1',
      email: 'alice@example.com',
    },
  };

  beforeEach(() => {
    window.localStorage.clear();
    window.sessionStorage.clear();

    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });

    service = TestBed.inject(AuthService);
    httpMock = TestBed.inject(HttpTestingController);
    doc = TestBed.inject(DOCUMENT);
    doc.cookie = `${CSRF_COOKIE_NAME}=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/`;
  });

  afterEach(() => {
    httpMock.verify();
    doc.cookie = `${CSRF_COOKIE_NAME}=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/`;
    window.localStorage.clear();
    window.sessionStorage.clear();
  });

  it('registers with credentials and stores access token only in memory', () => {
    let actual: AuthSessionResponse | undefined;
    service
      .register({ email: 'alice@example.com', password: 'Password123!', rememberMe: true })
      .subscribe((res) => {
        actual = res;
      });

    const req = httpMock.expectOne(TODO_API_ROUTES.authRegister);
    expect(req.request.method).toBe('POST');
    expect(req.request.withCredentials).toBeTrue();
    expect(req.request.body).toEqual({
      email: 'alice@example.com',
      password: 'Password123!',
      rememberMe: true,
    });
    req.flush(sampleSession);

    expect(actual).toEqual(sampleSession);
    expect(service.isAuthenticated()).toBeTrue();
    expect(service.getAccessToken()).toBe('jwt-access-token');
    expect(service.rememberMe()).toBeTrue();
    expect(window.localStorage.length).toBe(0);
    expect(window.sessionStorage.length).toBe(0);
  });

  it('logs in and tracks rememberMe state', () => {
    const sessionOnly: AuthSessionResponse = {
      ...sampleSession,
      rememberMe: false,
    };

    service
      .login({ email: 'alice@example.com', password: 'Password123!', rememberMe: false })
      .subscribe();

    const req = httpMock.expectOne(TODO_API_ROUTES.authLogin);
    expect(req.request.method).toBe('POST');
    expect(req.request.withCredentials).toBeTrue();
    req.flush(sessionOnly);

    expect(service.isAuthenticated()).toBeTrue();
    expect(service.rememberMe()).toBeFalse();
    expect(service.currentUser()?.email).toBe('alice@example.com');
  });

  it('deduplicates concurrent refreshSession calls and sends CSRF header', () => {
    doc.cookie = `${CSRF_COOKIE_NAME}=csrf-secret-123; path=/`;

    const results: AuthSessionResponse[] = [];
    service.refreshSession().subscribe((res) => results.push(res));
    service.refreshSession().subscribe((res) => results.push(res));

    const req = httpMock.expectOne(TODO_API_ROUTES.authRefresh);
    expect(req.request.method).toBe('POST');
    expect(req.request.withCredentials).toBeTrue();
    expect(req.request.headers.get(CSRF_HEADER_NAME)).toBe('csrf-secret-123');
    req.flush(sampleSession);

    expect(results.length).toBe(2);
    expect(service.getAccessToken()).toBe('jwt-access-token');
  });

  it('restores session safely on startup and returns false when refresh fails', async () => {
    const restorePromise = service.restoreSession();

    const req = httpMock.expectOne(TODO_API_ROUTES.authRefresh);
    req.flush(
      {
        type: 'https://todo-app.contracts/errors/unauthorized',
        title: 'Authentication required.',
        status: 401,
        detail: 'Missing refresh cookie.',
      },
      { status: 401, statusText: 'Unauthorized' }
    );

    const restored = await restorePromise;
    expect(restored).toBeFalse();
    expect(service.isAuthenticated()).toBeFalse();
    expect(service.getAccessToken()).toBeNull();
  });

  it('logs out via POST /api/auth/logout with CSRF header and clears in-memory session', () => {
    service
      .login({ email: 'alice@example.com', password: 'Password123!', rememberMe: true })
      .subscribe();
    httpMock.expectOne(TODO_API_ROUTES.authLogin).flush(sampleSession);

    doc.cookie = `${CSRF_COOKIE_NAME}=csrf-logout-token; path=/`;

    service.logout().subscribe();
    const logoutReq = httpMock.expectOne(TODO_API_ROUTES.authLogout);
    expect(logoutReq.request.method).toBe('POST');
    expect(logoutReq.request.withCredentials).toBeTrue();
    expect(logoutReq.request.headers.get(CSRF_HEADER_NAME)).toBe('csrf-logout-token');
    logoutReq.flush(null, { status: 204, statusText: 'No Content' });

    expect(service.isAuthenticated()).toBeFalse();
    expect(service.getAccessToken()).toBeNull();
    expect(service.currentUser()).toBeNull();
  });

  it('resets initializationPromise to false when clearSession is called after login', async () => {
    service
      .login({ email: 'alice@example.com', password: 'Password123!', rememberMe: true })
      .subscribe();
    httpMock.expectOne(TODO_API_ROUTES.authLogin).flush(sampleSession);

    expect(await service.ensureSessionInitialized()).toBeTrue();

    service.clearSession();

    expect(service.isAuthenticated()).toBeFalse();
    expect(await service.ensureSessionInitialized()).toBeFalse();
  });

  it('skips /api/auth/refresh in ensureSessionInitialized when no CSRF cookie exists, avoiding guest 401 console errors', async () => {
    const initialized = await service.ensureSessionInitialized();
    expect(initialized).toBeFalse();
    httpMock.expectNone(TODO_API_ROUTES.authRefresh);
  });

  it('attempts session restore in ensureSessionInitialized when a CSRF session cookie exists', async () => {
    doc.cookie = `${CSRF_COOKIE_NAME}=csrf-remember-me; path=/`;
    const promise = service.ensureSessionInitialized();
    const req = httpMock.expectOne(TODO_API_ROUTES.authRefresh);
    req.flush(sampleSession);
    expect(await promise).toBeTrue();
    expect(service.isAuthenticated()).toBeTrue();
  });

  it('clears per-user workspace state on logout and account switch', () => {
    const workspaceState = TestBed.inject(WorkspaceStateService);
    const resetSpy = jasmine.createSpy('resetSpy');
    workspaceState.registerResetHandler(resetSpy);

    service
      .login({ email: 'alice@example.com', password: 'Password123!', rememberMe: false })
      .subscribe();
    httpMock.expectOne(TODO_API_ROUTES.authLogin).flush(sampleSession);

    expect(workspaceState.activeUserId()).toBe('user-1');
    const generationAfterUser1 = workspaceState.sessionGeneration();

    // Logging in as a second user clears User 1 state and updates activeUserId
    const secondUserSession: AuthSessionResponse = {
      ...sampleSession,
      accessToken: 'jwt-user-2',
      user: { id: 'user-2', email: 'bob@example.com' },
    };
    service
      .login({ email: 'bob@example.com', password: 'Password123!', rememberMe: false })
      .subscribe();
    httpMock.expectOne(TODO_API_ROUTES.authLogin).flush(secondUserSession);

    expect(workspaceState.activeUserId()).toBe('user-2');
    expect(workspaceState.sessionGeneration()).toBeGreaterThan(generationAfterUser1);
    expect(resetSpy.calls.count()).toBeGreaterThanOrEqual(2);

    // Logout clears workspace state back to null
    service.logout().subscribe();
    httpMock
      .expectOne(TODO_API_ROUTES.authLogout)
      .flush(null, { status: 204, statusText: 'No Content' });

    expect(workspaceState.activeUserId()).toBeNull();
    expect(service.currentUser()).toBeNull();
  });
});
