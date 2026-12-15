import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';

import {
  API_ERROR_CODES,
  API_ERROR_TYPES,
  AccountProfileDto,
  AuthSessionResponse,
  ChangePasswordResponse,
  TodoApiError,
} from '../../../../core/models/todo.models';
import { AuthService } from '../../../../core/services/auth.service';
import { AccountService } from '../../services/account.service';
import { AccountManagementComponent } from './account-management.component';

describe('AccountManagementComponent', () => {
  let fixture: ComponentFixture<AccountManagementComponent>;
  let component: AccountManagementComponent;
  let host: HTMLElement;
  let accountServiceSpy: jasmine.SpyObj<AccountService>;
  let rememberMeSignal: ReturnType<typeof signal<boolean>>;

  const sampleProfile: AccountProfileDto = {
    id: 'user-1',
    email: 'alice@example.com',
    displayName: 'Alice',
    phoneNumber: '+15551234567',
    createdAtUtc: '2026-12-15T08:00:00.000Z',
    activeSessionCount: 2,
  };

  const sampleSession: AuthSessionResponse = {
    accessToken: 'fresh-jwt',
    tokenType: 'Bearer',
    expiresAtUtc: '2026-12-15T10:15:00.000Z',
    sessionExpiresAtUtc: '2026-12-29T10:00:00.000Z',
    rememberMe: true,
    user: { id: 'user-1', email: 'alice@example.com' },
  };

  beforeEach(async () => {
    accountServiceSpy = jasmine.createSpyObj<AccountService>('AccountService', [
      'getProfile',
      'updateProfile',
      'changePassword',
    ]);
    accountServiceSpy.getProfile.and.returnValue(of(sampleProfile));
    rememberMeSignal = signal(true);

    await TestBed.configureTestingModule({
      imports: [AccountManagementComponent],
      providers: [
        { provide: AccountService, useValue: accountServiceSpy },
        {
          provide: AuthService,
          useValue: {
            rememberMe: rememberMeSignal.asReadonly(),
          },
        },
      ],
    }).compileComponents();

    fixture = TestBed.createComponent(AccountManagementComponent);
    component = fixture.componentInstance;
    host = fixture.nativeElement as HTMLElement;
    fixture.detectChanges();
  });

  function setInput(selector: string, value: string): void {
    const input = host.querySelector(selector) as HTMLInputElement;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
  }

  it('loads and displays account overview and populates profile form', () => {
    expect(accountServiceSpy.getProfile).toHaveBeenCalledTimes(1);
    expect(host.querySelector('[data-testid="account-email"]')?.textContent?.trim()).toBe(
      'alice@example.com'
    );
    expect(host.querySelector('[data-testid="account-display-name"]')?.textContent?.trim()).toBe(
      'Alice'
    );
    expect(host.querySelector('[data-testid="account-active-sessions"]')?.textContent?.trim()).toBe(
      '2'
    );
    expect(host.querySelector('[data-testid="account-remember-me"]')?.textContent?.trim()).toBe(
      'Remember me enabled'
    );
    expect(component.profileForm.controls.displayName.value).toBe('Alice');
    expect(component.profileForm.controls.email.value).toBe('alice@example.com');
  });

  it('validates profile form inputs before submitting', () => {
    setInput('#profile-email', 'not-an-email');
    setInput('#profile-phone', 'abc');

    const profileSubmit = host.querySelectorAll('button[type="submit"]')[0] as HTMLButtonElement;
    profileSubmit.click();
    fixture.detectChanges();

    expect(accountServiceSpy.updateProfile).not.toHaveBeenCalled();
    expect(host.querySelectorAll('.field-error').length).toBeGreaterThanOrEqual(2);
  });

  it('updates personal profile and renders confirmation banner', () => {
    const updated: AccountProfileDto = {
      ...sampleProfile,
      displayName: 'Alice Johnson',
      email: 'alice.j@example.com',
      phoneNumber: '+15559876543',
    };
    accountServiceSpy.updateProfile.and.returnValue(of(updated));

    setInput('#profile-display-name', '  Alice Johnson  ');
    setInput('#profile-email', '  alice.j@example.com  ');
    setInput('#profile-phone', '  +15559876543  ');

    const profileSubmit = host.querySelectorAll('button[type="submit"]')[0] as HTMLButtonElement;
    profileSubmit.click();
    fixture.detectChanges();

    expect(accountServiceSpy.updateProfile).toHaveBeenCalledWith({
      displayName: 'Alice Johnson',
      email: 'alice.j@example.com',
      phoneNumber: '+15559876543',
    });
    expect(host.querySelector('.banner-success')?.textContent?.trim()).toBe(
      'Profile updated successfully.'
    );
    expect(host.querySelector('[data-testid="account-display-name"]')?.textContent?.trim()).toBe(
      'Alice Johnson'
    );
  });

  it('sends empty string when clearing phone number so backend clears persisted phone', () => {
    const clearedProfile: AccountProfileDto = {
      ...sampleProfile,
      phoneNumber: null,
    };
    accountServiceSpy.updateProfile.and.returnValue(of(clearedProfile));

    setInput('#profile-phone', '   ');

    const profileSubmit = host.querySelectorAll('button[type="submit"]')[0] as HTMLButtonElement;
    profileSubmit.click();
    fixture.detectChanges();

    expect(accountServiceSpy.updateProfile).toHaveBeenCalledWith({
      displayName: 'Alice',
      email: 'alice@example.com',
      phoneNumber: '',
    });
    expect(host.querySelector('.banner-success')?.textContent?.trim()).toBe(
      'Profile updated successfully.'
    );
    expect(host.querySelector('[data-testid="account-phone"]')?.textContent?.trim()).toBe(
      'Not set'
    );
    expect(component.profileForm.controls.phoneNumber.value).toBe('');
  });

  it('validates password change mismatch, same-password, and complexity rules before submitting', () => {
    setInput('#current-password', 'Password123!');
    setInput('#new-password', 'Password123!');
    setInput('#confirm-new-password', 'Different123!');

    const passwordSubmit = host.querySelectorAll('button[type="submit"]')[1] as HTMLButtonElement;
    passwordSubmit.click();
    fixture.detectChanges();

    expect(accountServiceSpy.changePassword).not.toHaveBeenCalled();
    expect(component.passwordForm.hasError('passwordMismatch')).toBeTrue();
    expect(component.passwordForm.hasError('sameAsCurrentPassword')).toBeTrue();
  });

  it('submits valid password change, resets form, updates active sessions, and shows revocation message', () => {
    const changeResponse: ChangePasswordResponse = {
      message: 'Password changed successfully. Prior sessions have been revoked.',
      revokedSessionCount: 2,
      session: sampleSession,
    };
    accountServiceSpy.changePassword.and.returnValue(of(changeResponse));

    setInput('#current-password', 'Password123!');
    setInput('#new-password', 'NewStrongPass456!');
    setInput('#confirm-new-password', 'NewStrongPass456!');

    const passwordSubmit = host.querySelectorAll('button[type="submit"]')[1] as HTMLButtonElement;
    passwordSubmit.click();
    fixture.detectChanges();

    expect(accountServiceSpy.changePassword).toHaveBeenCalledWith({
      currentPassword: 'Password123!',
      newPassword: 'NewStrongPass456!',
      rememberMe: true,
    });
    expect(component.passwordForm.controls.currentPassword.value).toBe('');
    expect(component.passwordForm.controls.newPassword.value).toBe('');
    expect(host.querySelector('[data-testid="account-active-sessions"]')?.textContent?.trim()).toBe(
      '1'
    );
    expect(host.querySelector('.banner-success')?.textContent?.trim()).toBe(
      'Password updated. 2 prior sessions revoked.'
    );
  });

  it('displays server error when current password is incorrect', () => {
    accountServiceSpy.changePassword.and.returnValue(
      throwError(
        () =>
          new TodoApiError({
            type: API_ERROR_TYPES.validationFailed,
            title: 'One or more validation errors occurred.',
            status: 400,
            detail: 'See the errors property for field-level validation failures.',
            errorCode: API_ERROR_CODES.validationError,
            errors: {
              currentPassword: ['Current password is incorrect.'],
            },
          })
      )
    );

    setInput('#current-password', 'WrongPass123!');
    setInput('#new-password', 'NewStrongPass456!');
    setInput('#confirm-new-password', 'NewStrongPass456!');

    const passwordSubmit = host.querySelectorAll('button[type="submit"]')[1] as HTMLButtonElement;
    passwordSubmit.click();
    fixture.detectChanges();

    expect(host.querySelector('.banner-error')?.textContent?.trim()).toBe(
      'Current password is incorrect.'
    );
  });
});
