import { provideHttpClient } from '@angular/common/http';
import {
  HttpTestingController,
  provideHttpClientTesting,
} from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';

import {
  API_ERROR_CODES,
  API_ERROR_TYPES,
  AccountProfileDto,
  AuthSessionResponse,
  ChangePasswordResponse,
  TODO_API_ROUTES,
  TodoApiError,
} from '../../../core/models/todo.models';
import { AuthService } from '../../../core/services/auth.service';
import { AccountService } from './account.service';

describe('AccountService', () => {
  let service: AccountService;
  let authService: AuthService;
  let httpMock: HttpTestingController;

  const initialSession: AuthSessionResponse = {
    accessToken: 'initial-jwt-token',
    tokenType: 'Bearer',
    expiresAtUtc: '2026-12-15T10:15:00.000Z',
    sessionExpiresAtUtc: '2026-12-29T10:00:00.000Z',
    rememberMe: true,
    user: {
      id: 'user-1',
      email: 'alice@example.com',
    },
  };

  const sampleProfile: AccountProfileDto = {
    id: 'user-1',
    email: 'alice@example.com',
    displayName: 'Alice',
    phoneNumber: '+15551234567',
    createdAtUtc: '2026-12-15T08:00:00.000Z',
    activeSessionCount: 2,
  };

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });

    service = TestBed.inject(AccountService);
    authService = TestBed.inject(AuthService);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('fetches authenticated profile from GET /api/account/me', () => {
    let actual: AccountProfileDto | undefined;
    service.getProfile().subscribe((profile) => {
      actual = profile;
    });

    const req = httpMock.expectOne(TODO_API_ROUTES.accountMe);
    expect(req.request.method).toBe('GET');
    req.flush(sampleProfile);

    expect(actual).toEqual(sampleProfile);
  });

  it('updates profile via PUT /api/account/profile and syncs AuthService user email', () => {
    authService.applyRefreshedSession(initialSession);

    const updatedProfile: AccountProfileDto = {
      ...sampleProfile,
      email: 'alice.updated@example.com',
      displayName: 'Alice Updated',
    };

    let actual: AccountProfileDto | undefined;
    service
      .updateProfile({
        displayName: 'Alice Updated',
        email: 'alice.updated@example.com',
        phoneNumber: '+15551234567',
      })
      .subscribe((profile) => {
        actual = profile;
      });

    const req = httpMock.expectOne(TODO_API_ROUTES.accountProfile);
    expect(req.request.method).toBe('PUT');
    req.flush(updatedProfile);

    expect(actual).toEqual(updatedProfile);
    expect(authService.currentUser()?.email).toBe('alice.updated@example.com');
  });

  it('changes password via POST /api/account/change-password and applies rotated session', () => {
    authService.applyRefreshedSession(initialSession);

    const rotatedSession: AuthSessionResponse = {
      ...initialSession,
      accessToken: 'rotated-jwt-token',
    };
    const responsePayload: ChangePasswordResponse = {
      message: 'Password changed successfully. Prior sessions have been revoked.',
      revokedSessionCount: 2,
      session: rotatedSession,
    };

    let actual: ChangePasswordResponse | undefined;
    service
      .changePassword({
        currentPassword: 'Password123!',
        newPassword: 'NewPassword456!',
      })
      .subscribe((res) => {
        actual = res;
      });

    const req = httpMock.expectOne(TODO_API_ROUTES.accountChangePassword);
    expect(req.request.method).toBe('POST');
    expect(req.request.withCredentials).toBeTrue();
    expect(req.request.body).toEqual({
      currentPassword: 'Password123!',
      newPassword: 'NewPassword456!',
      rememberMe: true,
    });
    req.flush(responsePayload);

    expect(actual).toEqual(responsePayload);
    expect(authService.getAccessToken()).toBe('rotated-jwt-token');
    expect(authService.isAuthenticated()).toBeTrue();
  });

  it('maps ProblemDetails validation errors to TodoApiError', () => {
    let capturedError: unknown;
    service
      .changePassword({
        currentPassword: 'WrongPassword!',
        newPassword: 'NewPassword456!',
      })
      .subscribe({
        error: (err: unknown) => {
          capturedError = err;
        },
      });

    const req = httpMock.expectOne(TODO_API_ROUTES.accountChangePassword);
    req.flush(
      {
        type: API_ERROR_TYPES.validationFailed,
        title: 'One or more validation errors occurred.',
        status: 400,
        detail: 'See the errors property for field-level validation failures.',
        errorCode: API_ERROR_CODES.validationError,
        errors: {
          currentPassword: ['Current password is incorrect.'],
        },
      },
      { status: 400, statusText: 'Bad Request' }
    );

    expect(capturedError).toBeInstanceOf(TodoApiError);
    const apiError = capturedError as TodoApiError;
    expect(apiError.status).toBe(400);
    expect(apiError.validationErrors?.['currentPassword']).toEqual([
      'Current password is incorrect.',
    ]);
  });
});
