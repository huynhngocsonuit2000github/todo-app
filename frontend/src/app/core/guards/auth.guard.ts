import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';

import { AuthService } from '../services/auth.service';

export function sanitizeReturnUrl(rawUrl: string | null | undefined): string {
  if (!rawUrl || !rawUrl.startsWith('/') || rawUrl.startsWith('//')) {
    return '/todos';
  }

  if (rawUrl.startsWith('/login') || rawUrl.startsWith('/register')) {
    return '/todos';
  }

  return rawUrl;
}

/**
 * Prevents unauthenticated users from entering protected workspace routes.
 */
export const authGuard: CanActivateFn = async (_route, state) => {
  const authService = inject(AuthService);
  const router = inject(Router);

  await authService.ensureSessionInitialized();
  if (authService.isAuthenticated()) {
    return true;
  }

  const returnUrl = sanitizeReturnUrl(state.url);
  return router.createUrlTree(['/login'], {
    queryParams: returnUrl === '/todos' ? undefined : { returnUrl },
  });
};

/**
 * Redirects authenticated users away from guest-only login and register pages.
 */
export const guestGuard: CanActivateFn = async () => {
  const authService = inject(AuthService);
  const router = inject(Router);

  await authService.ensureSessionInitialized();
  if (authService.isAuthenticated()) {
    return router.createUrlTree(['/todos']);
  }

  return true;
};
