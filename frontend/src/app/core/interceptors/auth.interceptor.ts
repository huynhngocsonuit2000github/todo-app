import { DOCUMENT } from '@angular/common';
import {
  HttpContextToken,
  HttpErrorResponse,
  HttpInterceptorFn,
} from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, switchMap, throwError } from 'rxjs';

import { environment } from '../../../environments/environment';
import { TODO_API_ROUTES } from '../models/todo.models';
import { AuthService } from '../services/auth.service';

export const AUTH_RETRY_ATTEMPTED = new HttpContextToken<boolean>(() => false);

const PUBLIC_API_PATHS = new Set<string>([
  TODO_API_ROUTES.healthPlain,
  TODO_API_ROUTES.health,
  TODO_API_ROUTES.authRegister,
  TODO_API_ROUTES.authLogin,
  TODO_API_ROUTES.authRefresh,
  TODO_API_ROUTES.authLogout,
]);

export function extractScopedApiPath(
  requestUrl: string,
  apiBaseUrl: string,
  currentOrigin?: string
): string | null {
  const withoutQuery = requestUrl.split('?')[0].split('#')[0];
  const normalizedBase = apiBaseUrl.replace(/\/+$/, '');

  if (withoutQuery.startsWith('/') && !withoutQuery.startsWith('//')) {
    return withoutQuery;
  }

  if (normalizedBase && withoutQuery.startsWith(`${normalizedBase}/`)) {
    return withoutQuery.slice(normalizedBase.length);
  }

  if (currentOrigin && withoutQuery.startsWith(`${currentOrigin}/`)) {
    return withoutQuery.slice(currentOrigin.length);
  }

  return null;
}

export function isProtectedApiUrl(
  requestUrl: string,
  apiBaseUrl: string,
  currentOrigin?: string
): boolean {
  const path = extractScopedApiPath(requestUrl, apiBaseUrl, currentOrigin);
  if (path === null) {
    return false;
  }

  if (!path.startsWith('/api/')) {
    return false;
  }

  return !PUBLIC_API_PATHS.has(path.toLowerCase());
}

/**
 * Scoped HTTP interceptor attaching Bearer access tokens strictly to protected TodoApp API
 * requests and performing single-flight refresh + one-time retry on 401 responses.
 */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const authService = inject(AuthService);
  const router = inject(Router);
  const document = inject(DOCUMENT);
  const currentOrigin = document.defaultView?.location?.origin;

  if (!isProtectedApiUrl(req.url, environment.apiBaseUrl, currentOrigin)) {
    return next(req);
  }

  const accessToken = authService.getAccessToken();
  const authenticatedReq = accessToken
    ? req.clone({
        setHeaders: {
          Authorization: `Bearer ${accessToken}`,
        },
      })
    : req;

  const handleAuthFailure = (): void => {
    authService.clearSession();
    const currentUrl = router.url;
    if (!currentUrl.startsWith('/login') && !currentUrl.startsWith('/register')) {
      void router.navigate(['/login'], {
        queryParams:
          currentUrl && currentUrl.startsWith('/') && !currentUrl.startsWith('//')
            ? { returnUrl: currentUrl }
            : undefined,
      });
    }
  };

  return next(authenticatedReq).pipe(
    catchError((error: unknown) => {
      if (
        !(error instanceof HttpErrorResponse) ||
        error.status !== 401 ||
        req.context.get(AUTH_RETRY_ATTEMPTED)
      ) {
        return throwError(() => error);
      }

      return authService.refreshSession().pipe(
        catchError(() => {
          handleAuthFailure();
          return throwError(() => error);
        }),
        switchMap((session) => {
          const retriedReq = req.clone({
            context: req.context.set(AUTH_RETRY_ATTEMPTED, true),
            setHeaders: {
              Authorization: `Bearer ${session.accessToken}`,
            },
          });
          return next(retriedReq).pipe(
            catchError((retryError: unknown) => {
              if (retryError instanceof HttpErrorResponse && retryError.status === 401) {
                handleAuthFailure();
              }
              return throwError(() => retryError);
            })
          );
        })
      );
    })
  );
};
