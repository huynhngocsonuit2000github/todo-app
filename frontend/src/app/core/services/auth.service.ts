import { DOCUMENT } from '@angular/common';
import { HttpClient, HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import {
  Observable,
  catchError,
  finalize,
  firstValueFrom,
  of,
  shareReplay,
  tap,
  throwError,
} from 'rxjs';

import { environment } from '../../../environments/environment';
import {
  API_ERROR_CODES,
  API_ERROR_TYPES,
  ApiErrorResponse,
  ApiValidationErrorResponse,
  AuthSessionResponse,
  AuthUserDto,
  LoginRequest,
  RegisterRequest,
  TODO_API_ROUTES,
  TodoApiError,
} from '../models/todo.models';
import { WorkspaceStateService } from './workspace-state.service';

export const CSRF_COOKIE_NAME = 'todoapp_csrf';
export const CSRF_HEADER_NAME = 'X-CSRF-TOKEN';

/**
 * Manages authentication state, in-memory JWT access tokens, CSRF-protected cookie refresh
 * rotation, Remember Me session restoration, and logout.
 */
@Injectable({
  providedIn: 'root',
})
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly document = inject(DOCUMENT);
  private readonly workspaceState = inject(WorkspaceStateService);
  private readonly baseUrl = environment.apiBaseUrl.replace(/\/+$/, '');

  private accessToken: string | null = null;
  private refreshInFlight$: Observable<AuthSessionResponse> | null = null;
  private initializationPromise: Promise<boolean> | null = null;

  private readonly hasTokenSignal = signal(false);
  private readonly userSignal = signal<AuthUserDto | null>(null);
  private readonly rememberMeSignal = signal(false);
  private readonly expiresAtUtcSignal = signal<string | null>(null);
  private readonly sessionExpiresAtUtcSignal = signal<string | null>(null);

  readonly currentUser = this.userSignal.asReadonly();
  readonly rememberMe = this.rememberMeSignal.asReadonly();
  readonly expiresAtUtc = this.expiresAtUtcSignal.asReadonly();
  readonly sessionExpiresAtUtc = this.sessionExpiresAtUtcSignal.asReadonly();
  readonly isAuthenticated = computed(
    () => this.userSignal() !== null && this.hasTokenSignal()
  );

  getAccessToken(): string | null {
    return this.accessToken;
  }

  register(request: RegisterRequest): Observable<AuthSessionResponse> {
    return this.http
      .post<AuthSessionResponse>(
        this.buildUrl(TODO_API_ROUTES.authRegister),
        request,
        { withCredentials: true }
      )
      .pipe(
        tap((session) => this.applySession(session)),
        catchError((error: unknown) => this.handleError(error))
      );
  }

  login(request: LoginRequest): Observable<AuthSessionResponse> {
    return this.http
      .post<AuthSessionResponse>(
        this.buildUrl(TODO_API_ROUTES.authLogin),
        request,
        { withCredentials: true }
      )
      .pipe(
        tap((session) => this.applySession(session)),
        catchError((error: unknown) => this.handleError(error))
      );
  }

  refreshSession(): Observable<AuthSessionResponse> {
    if (this.refreshInFlight$ !== null) {
      return this.refreshInFlight$;
    }

    const headers = this.buildCsrfHeaders();
    const request$ = this.http
      .post<AuthSessionResponse>(
        this.buildUrl(TODO_API_ROUTES.authRefresh),
        {},
        { withCredentials: true, headers }
      )
      .pipe(
        tap((session) => this.applySession(session)),
        catchError((error: unknown) => {
          this.clearSession();
          return this.handleError(error);
        }),
        finalize(() => {
          this.refreshInFlight$ = null;
        }),
        shareReplay(1)
      );

    this.refreshInFlight$ = request$;
    return request$;
  }

  ensureSessionInitialized(): Promise<boolean> {
    if (this.isAuthenticated()) {
      return Promise.resolve(true);
    }

    if (this.initializationPromise !== null) {
      return this.initializationPromise;
    }

    this.initializationPromise = this.restoreSession();
    return this.initializationPromise;
  }

  async restoreSession(): Promise<boolean> {
    if (this.isAuthenticated()) {
      return true;
    }

    if (environment.useMockApi) {
      return false;
    }

    try {
      await firstValueFrom(this.refreshSession());
      return true;
    } catch {
      this.clearSession();
      return false;
    }
  }

  logout(): Observable<void> {
    const headers = this.buildCsrfHeaders();
    return this.http
      .post<void>(
        this.buildUrl(TODO_API_ROUTES.authLogout),
        {},
        { withCredentials: true, headers }
      )
      .pipe(
        catchError(() => of(void 0)),
        finalize(() => {
          this.clearSession();
        })
      );
  }

  clearSession(): void {
    this.accessToken = null;
    this.hasTokenSignal.set(false);
    this.userSignal.set(null);
    this.rememberMeSignal.set(false);
    this.expiresAtUtcSignal.set(null);
    this.sessionExpiresAtUtcSignal.set(null);
    this.initializationPromise = Promise.resolve(false);
    this.workspaceState.clearWorkspaceState();
  }

  private applySession(session: AuthSessionResponse): void {
    this.workspaceState.syncUser(session.user.id);
    this.accessToken = session.accessToken;
    this.hasTokenSignal.set(true);
    this.userSignal.set(session.user);
    this.rememberMeSignal.set(session.rememberMe);
    this.expiresAtUtcSignal.set(session.expiresAtUtc);
    this.sessionExpiresAtUtcSignal.set(session.sessionExpiresAtUtc);
    this.initializationPromise = Promise.resolve(true);
  }

  private buildUrl(route: string): string {
    return `${this.baseUrl}${route}`;
  }

  private buildCsrfHeaders(): HttpHeaders {
    const csrfToken = this.readCookie(CSRF_COOKIE_NAME);
    return csrfToken ? new HttpHeaders({ [CSRF_HEADER_NAME]: csrfToken }) : new HttpHeaders();
  }

  private readCookie(name: string): string | null {
    const cookieString = this.document?.cookie ?? '';
    if (!cookieString) {
      return null;
    }

    const prefix = `${name}=`;
    for (const part of cookieString.split(';')) {
      const trimmed = part.trim();
      if (trimmed.startsWith(prefix)) {
        const value = trimmed.slice(prefix.length);
        try {
          return decodeURIComponent(value);
        } catch {
          return value;
        }
      }
    }

    return null;
  }

  private handleError(error: unknown): Observable<never> {
    if (error instanceof TodoApiError) {
      return throwError(() => error);
    }

    if (error instanceof HttpErrorResponse) {
      return throwError(() => new TodoApiError(this.extractErrorResponse(error)));
    }

    return throwError(
      () =>
        new TodoApiError({
          type: API_ERROR_TYPES.internalServerError,
          title: 'Unexpected authentication error',
          status: 500,
          detail:
            error instanceof Error
              ? error.message
              : 'An unexpected error occurred.',
          errorCode: API_ERROR_CODES.internalServerError,
        })
    );
  }

  private extractErrorResponse(
    error: HttpErrorResponse
  ): ApiErrorResponse | ApiValidationErrorResponse {
    const payload = error.error;
    if (
      typeof payload === 'object' &&
      payload !== null &&
      'title' in payload &&
      'status' in payload &&
      typeof payload.title === 'string' &&
      typeof payload.status === 'number'
    ) {
      return payload as ApiErrorResponse | ApiValidationErrorResponse;
    }

    return {
      type:
        error.status === 401
          ? API_ERROR_TYPES.unauthorized
          : error.status === 429
            ? API_ERROR_TYPES.rateLimitExceeded
            : API_ERROR_TYPES.internalServerError,
      title: error.statusText || 'Authentication request failed',
      status: error.status || 500,
      detail: error.message || 'Unable to complete authentication request.',
      errorCode:
        error.status === 401
          ? API_ERROR_CODES.unauthorized
          : error.status === 429
            ? API_ERROR_CODES.rateLimitExceeded
            : API_ERROR_CODES.internalServerError,
    };
  }
}
