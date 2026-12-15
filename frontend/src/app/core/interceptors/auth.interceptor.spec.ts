import {
  HttpClient,
  HttpErrorResponse,
  provideHttpClient,
  withInterceptors,
} from '@angular/common/http';
import {
  HttpTestingController,
  provideHttpClientTesting,
} from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';

import { AuthSessionResponse, TODO_API_ROUTES } from '../models/todo.models';
import { AuthService } from '../services/auth.service';
import { authInterceptor, isProtectedApiUrl } from './auth.interceptor';

describe('authInterceptor', () => {
  let http: HttpClient;
  let httpMock: HttpTestingController;
  let authService: AuthService;
  let router: Router;

  const initialSession: AuthSessionResponse = {
    accessToken: 'token-initial',
    tokenType: 'Bearer',
    expiresAtUtc: '2026-12-15T10:15:00.000Z',
    sessionExpiresAtUtc: '2026-12-29T10:00:00.000Z',
    rememberMe: true,
    user: { id: 'user-1', email: 'user@example.com' },
  };

  const refreshedSession: AuthSessionResponse = {
    ...initialSession,
    accessToken: 'token-refreshed',
  };

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
      ],
    });

    http = TestBed.inject(HttpClient);
    httpMock = TestBed.inject(HttpTestingController);
    authService = TestBed.inject(AuthService);
    router = TestBed.inject(Router);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('scopes Authorization header strictly to protected API URLs', () => {
    expect(isProtectedApiUrl('/api/todos', '')).toBeTrue();
    expect(isProtectedApiUrl('/api/auth/me', '')).toBeTrue();
    expect(isProtectedApiUrl('/api/account/me', '')).toBeTrue();
    expect(isProtectedApiUrl('/api/account/profile', '')).toBeTrue();
    expect(isProtectedApiUrl('/api/account/change-password', '')).toBeTrue();
    expect(isProtectedApiUrl('/api/auth/login', '')).toBeFalse();
    expect(isProtectedApiUrl('/api/auth/register', '')).toBeFalse();
    expect(isProtectedApiUrl('/api/auth/refresh', '')).toBeFalse();
    expect(isProtectedApiUrl('/api/auth/logout', '')).toBeFalse();
    expect(isProtectedApiUrl('/api/health', '')).toBeFalse();
    expect(isProtectedApiUrl('/health', '')).toBeFalse();
    expect(isProtectedApiUrl('https://external.example/api/todos', '')).toBeFalse();
    expect(isProtectedApiUrl('//external.example/api/todos', '')).toBeFalse();
  });

  it('attaches Bearer token to protected /api/todos requests and omits it for external and auth endpoints', () => {
    authService
      .login({ email: 'user@example.com', password: 'Password123!' })
      .subscribe();
    const loginReq = httpMock.expectOne(TODO_API_ROUTES.authLogin);
    expect(loginReq.request.headers.has('Authorization')).toBeFalse();
    loginReq.flush(initialSession);

    http.get(TODO_API_ROUTES.todos).subscribe();
    const todosReq = httpMock.expectOne(TODO_API_ROUTES.todos);
    expect(todosReq.request.headers.get('Authorization')).toBe('Bearer token-initial');
    todosReq.flush({ items: [], totalCount: 0 });

    http.get('https://external.example/api/todos').subscribe();
    const externalReq = httpMock.expectOne('https://external.example/api/todos');
    expect(externalReq.request.headers.has('Authorization')).toBeFalse();
    externalReq.flush({});
  });

  it('refreshes expired token on 401 and retries protected request once', () => {
    authService
      .login({ email: 'user@example.com', password: 'Password123!' })
      .subscribe();
    httpMock.expectOne(TODO_API_ROUTES.authLogin).flush(initialSession);

    let responsePayload: unknown;
    http.get(TODO_API_ROUTES.todos).subscribe((res) => {
      responsePayload = res;
    });

    const firstAttempt = httpMock.expectOne(TODO_API_ROUTES.todos);
    expect(firstAttempt.request.headers.get('Authorization')).toBe('Bearer token-initial');
    firstAttempt.flush({ status: 401 }, { status: 401, statusText: 'Unauthorized' });

    const refreshReq = httpMock.expectOne(TODO_API_ROUTES.authRefresh);
    refreshReq.flush(refreshedSession);

    const retryAttempt = httpMock.expectOne(TODO_API_ROUTES.todos);
    expect(retryAttempt.request.headers.get('Authorization')).toBe('Bearer token-refreshed');
    retryAttempt.flush({ items: [], totalCount: 0 });

    expect(responsePayload).toEqual({ items: [], totalCount: 0 });
  });

  it('clears session and navigates to /login when refresh fails after 401', () => {
    const navigateSpy = spyOn(router, 'navigate').and.returnValue(Promise.resolve(true));

    authService
      .login({ email: 'user@example.com', password: 'Password123!' })
      .subscribe();
    httpMock.expectOne(TODO_API_ROUTES.authLogin).flush(initialSession);

    let capturedStatus: number | undefined;
    http.get(TODO_API_ROUTES.todos).subscribe({
      error: (err: HttpErrorResponse) => {
        capturedStatus = err.status;
      },
    });

    httpMock
      .expectOne(TODO_API_ROUTES.todos)
      .flush({ status: 401 }, { status: 401, statusText: 'Unauthorized' });

    httpMock
      .expectOne(TODO_API_ROUTES.authRefresh)
      .flush({ status: 401 }, { status: 401, statusText: 'Unauthorized' });

    expect(capturedStatus).toBe(401);
    expect(authService.isAuthenticated()).toBeFalse();
    expect(navigateSpy).toHaveBeenCalledWith(['/login'], jasmine.any(Object));
  });

  it('preserves session and propagates retried non-401 error after successful refresh', () => {
    const navigateSpy = spyOn(router, 'navigate').and.returnValue(Promise.resolve(true));

    authService
      .login({ email: 'user@example.com', password: 'Password123!' })
      .subscribe();
    httpMock.expectOne(TODO_API_ROUTES.authLogin).flush(initialSession);

    let capturedError: HttpErrorResponse | undefined;
    http.get(TODO_API_ROUTES.todoById(999)).subscribe({
      error: (err: HttpErrorResponse) => {
        capturedError = err;
      },
    });

    httpMock
      .expectOne(TODO_API_ROUTES.todoById(999))
      .flush({ status: 401 }, { status: 401, statusText: 'Unauthorized' });

    httpMock.expectOne(TODO_API_ROUTES.authRefresh).flush(refreshedSession);

    const retryAttempt = httpMock.expectOne(TODO_API_ROUTES.todoById(999));
    expect(retryAttempt.request.headers.get('Authorization')).toBe('Bearer token-refreshed');
    retryAttempt.flush(
      { status: 404, detail: 'Todo not found.' },
      { status: 404, statusText: 'Not Found' }
    );

    expect(capturedError?.status).toBe(404);
    expect(capturedError?.error).toEqual({ status: 404, detail: 'Todo not found.' });
    expect(authService.isAuthenticated()).toBeTrue();
    expect(authService.getAccessToken()).toBe('token-refreshed');
    expect(navigateSpy).not.toHaveBeenCalled();
  });

  it('clears session, navigates to /login, and propagates retried 401 when retry also fails with 401', () => {
    const navigateSpy = spyOn(router, 'navigate').and.returnValue(Promise.resolve(true));

    authService
      .login({ email: 'user@example.com', password: 'Password123!' })
      .subscribe();
    httpMock.expectOne(TODO_API_ROUTES.authLogin).flush(initialSession);

    let capturedError: HttpErrorResponse | undefined;
    http.get(TODO_API_ROUTES.todos).subscribe({
      error: (err: HttpErrorResponse) => {
        capturedError = err;
      },
    });

    httpMock
      .expectOne(TODO_API_ROUTES.todos)
      .flush({ status: 401, detail: 'Expired token.' }, { status: 401, statusText: 'Unauthorized' });

    httpMock.expectOne(TODO_API_ROUTES.authRefresh).flush(refreshedSession);

    httpMock
      .expectOne(TODO_API_ROUTES.todos)
      .flush({ status: 401, detail: 'Still unauthorized.' }, { status: 401, statusText: 'Unauthorized' });

    expect(capturedError?.status).toBe(401);
    expect(capturedError?.error).toEqual({ status: 401, detail: 'Still unauthorized.' });
    expect(authService.isAuthenticated()).toBeFalse();
    expect(authService.getAccessToken()).toBeNull();
    expect(navigateSpy).toHaveBeenCalledWith(['/login'], jasmine.any(Object));
  });
});
