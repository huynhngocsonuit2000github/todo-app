import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';

import {
  API_ERROR_CODES,
  API_ERROR_TYPES,
  AuthSessionResponse,
  TodoApiError,
} from '../../../../core/models/todo.models';
import { AuthService } from '../../../../core/services/auth.service';
import { LoginComponent } from './login.component';

describe('LoginComponent', () => {
  let fixture: ComponentFixture<LoginComponent>;
  let host: HTMLElement;
  let authServiceSpy: jasmine.SpyObj<AuthService>;
  let router: Router;

  const sampleSession: AuthSessionResponse = {
    accessToken: 'jwt-token',
    tokenType: 'Bearer',
    expiresAtUtc: '2026-12-15T10:15:00.000Z',
    sessionExpiresAtUtc: '2026-12-29T10:00:00.000Z',
    rememberMe: true,
    user: { id: 'user-1', email: 'alice@example.com' },
  };

  beforeEach(async () => {
    authServiceSpy = jasmine.createSpyObj<AuthService>('AuthService', ['login']);

    await TestBed.configureTestingModule({
      imports: [LoginComponent],
      providers: [
        provideRouter([]),
        { provide: AuthService, useValue: authServiceSpy },
        {
          provide: ActivatedRoute,
          useValue: {
            snapshot: {
              queryParamMap: convertToParamMap({ returnUrl: '/calendar' }),
            },
          },
        },
      ],
    }).compileComponents();

    router = TestBed.inject(Router);
    fixture = TestBed.createComponent(LoginComponent);
    host = fixture.nativeElement as HTMLElement;
    fixture.detectChanges();
  });

  function setInput(selector: string, value: string): void {
    const input = host.querySelector(selector) as HTMLInputElement;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
  }

  it('validates required email and password before submitting', () => {
    const submitBtn = host.querySelector('button[type="submit"]') as HTMLButtonElement;
    submitBtn.click();
    fixture.detectChanges();

    expect(authServiceSpy.login).not.toHaveBeenCalled();
    expect(host.querySelectorAll('.field-error').length).toBe(2);
  });

  it('submits credentials with rememberMe and navigates to sanitized returnUrl', () => {
    const navigateSpy = spyOn(router, 'navigateByUrl').and.returnValue(Promise.resolve(true));
    authServiceSpy.login.and.returnValue(of(sampleSession));

    setInput('#login-email', '  alice@example.com  ');
    setInput('#login-password', 'Password123!');

    const rememberCheckbox = host.querySelector('input[formControlName="rememberMe"]') as HTMLInputElement;
    rememberCheckbox.click();
    fixture.detectChanges();

    (host.querySelector('button[type="submit"]') as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(authServiceSpy.login).toHaveBeenCalledWith({
      email: 'alice@example.com',
      password: 'Password123!',
      rememberMe: true,
    });
    expect(navigateSpy).toHaveBeenCalledWith('/calendar');
  });

  it('displays server error message when login fails', () => {
    authServiceSpy.login.and.returnValue(
      throwError(
        () =>
          new TodoApiError({
            type: API_ERROR_TYPES.unauthorized,
            title: 'Authentication required.',
            status: 401,
            detail: 'Invalid email or password.',
            errorCode: API_ERROR_CODES.unauthorized,
          })
      )
    );

    setInput('#login-email', 'alice@example.com');
    setInput('#login-password', 'WrongPass123');
    (host.querySelector('button[type="submit"]') as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(host.querySelector('.auth-error-banner')?.textContent?.trim()).toBe(
      'Invalid email or password.'
    );
  });
});
