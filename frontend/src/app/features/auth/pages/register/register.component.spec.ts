import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';

import {
  API_ERROR_CODES,
  API_ERROR_TYPES,
  AuthSessionResponse,
  TodoApiError,
} from '../../../../core/models/todo.models';
import { AuthService } from '../../../../core/services/auth.service';
import { RegisterComponent } from './register.component';

describe('RegisterComponent', () => {
  let fixture: ComponentFixture<RegisterComponent>;
  let host: HTMLElement;
  let authServiceSpy: jasmine.SpyObj<AuthService>;
  let router: Router;

  const sampleSession: AuthSessionResponse = {
    accessToken: 'jwt-token',
    tokenType: 'Bearer',
    expiresAtUtc: '2026-12-15T10:15:00.000Z',
    sessionExpiresAtUtc: '2026-12-29T10:00:00.000Z',
    rememberMe: false,
    user: { id: 'user-1', email: 'bob@example.com' },
  };

  beforeEach(async () => {
    authServiceSpy = jasmine.createSpyObj<AuthService>('AuthService', ['register']);

    await TestBed.configureTestingModule({
      imports: [RegisterComponent],
      providers: [
        provideRouter([]),
        { provide: AuthService, useValue: authServiceSpy },
      ],
    }).compileComponents();

    router = TestBed.inject(Router);
    fixture = TestBed.createComponent(RegisterComponent);
    host = fixture.nativeElement as HTMLElement;
    fixture.detectChanges();
  });

  function setInput(selector: string, value: string): void {
    const input = host.querySelector(selector) as HTMLInputElement;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    input.dispatchEvent(new Event('blur'));
    fixture.detectChanges();
  }

  it('rejects weak passwords and mismatched confirmation passwords', () => {
    setInput('#register-email', 'bob@example.com');
    setInput('#register-password', 'weak');
    setInput('#register-confirm-password', 'different');

    (host.querySelector('button[type="submit"]') as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(authServiceSpy.register).not.toHaveBeenCalled();
    expect(host.textContent).toContain('Passwords must match.');
  });

  it('registers valid account with rememberMe and navigates to /todos', () => {
    const navigateSpy = spyOn(router, 'navigateByUrl').and.returnValue(Promise.resolve(true));
    authServiceSpy.register.and.returnValue(of(sampleSession));

    setInput('#register-email', '  bob@example.com  ');
    setInput('#register-password', 'Password123!');
    setInput('#register-confirm-password', 'Password123!');

    const rememberCheckbox = host.querySelector('input[formControlName="rememberMe"]') as HTMLInputElement;
    rememberCheckbox.click();
    fixture.detectChanges();

    (host.querySelector('button[type="submit"]') as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(authServiceSpy.register).toHaveBeenCalledWith({
      email: 'bob@example.com',
      password: 'Password123!',
      rememberMe: true,
    });
    expect(navigateSpy).toHaveBeenCalledWith('/todos');
  });

  it('shows conflict error when account already exists', () => {
    authServiceSpy.register.and.returnValue(
      throwError(
        () =>
          new TodoApiError({
            type: API_ERROR_TYPES.conflict,
            title: 'Resource conflict.',
            status: 409,
            detail: 'An account with this email already exists.',
            errorCode: API_ERROR_CODES.conflict,
          })
      )
    );

    setInput('#register-email', 'bob@example.com');
    setInput('#register-password', 'Password123!');
    setInput('#register-confirm-password', 'Password123!');

    (host.querySelector('button[type="submit"]') as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(host.querySelector('.auth-error-banner')?.textContent?.trim()).toBe(
      'An account with this email already exists.'
    );
  });
});
