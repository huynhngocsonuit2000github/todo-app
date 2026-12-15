import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, tap, throwError } from 'rxjs';

import { environment } from '../../../../environments/environment';
import {
  AccountProfileDto,
  ChangePasswordRequest,
  ChangePasswordResponse,
  TODO_API_ROUTES,
  UpdateProfileRequest,
  toTodoApiError,
} from '../../../core/models/todo.models';
import { AuthService } from '../../../core/services/auth.service';

/**
 * Manages authenticated user profile retrieval/updates and password changes with
 * server-side session revocation.
 */
@Injectable({
  providedIn: 'root',
})
export class AccountService {
  private readonly http = inject(HttpClient);
  private readonly authService = inject(AuthService);
  private readonly baseUrl = environment.apiBaseUrl.replace(/\/+$/, '');

  getProfile(): Observable<AccountProfileDto> {
    return this.http
      .get<AccountProfileDto>(this.buildUrl(TODO_API_ROUTES.accountMe))
      .pipe(catchError((error: unknown) => this.handleError(error)));
  }

  updateProfile(request: UpdateProfileRequest): Observable<AccountProfileDto> {
    return this.http
      .put<AccountProfileDto>(
        this.buildUrl(TODO_API_ROUTES.accountProfile),
        request
      )
      .pipe(
        tap((profile) => {
          this.authService.updateCurrentUserEmail(profile.email);
        }),
        catchError((error: unknown) => this.handleError(error))
      );
  }

  changePassword(
    request: ChangePasswordRequest
  ): Observable<ChangePasswordResponse> {
    return this.http
      .post<ChangePasswordResponse>(
        this.buildUrl(TODO_API_ROUTES.accountChangePassword),
        {
          ...request,
          rememberMe: request.rememberMe ?? this.authService.rememberMe(),
        },
        { withCredentials: true }
      )
      .pipe(
        tap((response) => {
          if (response?.session) {
            this.authService.applyRefreshedSession(response.session);
          }
        }),
        catchError((error: unknown) => this.handleError(error))
      );
  }

  private buildUrl(route: string): string {
    return `${this.baseUrl}${route}`;
  }

  private handleError(error: unknown): Observable<never> {
    return throwError(
      () => toTodoApiError(error, 'Account request failed')
    );
  }
}
