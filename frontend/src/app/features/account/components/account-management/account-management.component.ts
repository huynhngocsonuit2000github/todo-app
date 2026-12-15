import { DatePipe } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  OnInit,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
  AbstractControl,
  FormBuilder,
  ReactiveFormsModule,
  ValidationErrors,
  Validators,
} from '@angular/forms';

import {
  AccountProfileDto,
  TODO_VALIDATION_LIMITS,
  TodoApiError,
} from '../../../../core/models/todo.models';
import { AuthService } from '../../../../core/services/auth.service';
import { AccountService } from '../../services/account.service';

const PHONE_PATTERN = /^\+?[\d\s\-().]{5,32}$/;

function optionalPhoneValidator(control: AbstractControl): ValidationErrors | null {
  const raw = control.value as string | null | undefined;
  if (!raw || raw.trim().length === 0) {
    return null;
  }

  const trimmed = raw.trim();
  const digitCount = trimmed.replace(/\D/g, '').length;
  if (!PHONE_PATTERN.test(trimmed) || digitCount < 5) {
    return { invalidPhone: true };
  }

  return null;
}

function passwordChangeValidator(control: AbstractControl): ValidationErrors | null {
  const currentPassword = control.get('currentPassword')?.value as string | undefined;
  const newPassword = control.get('newPassword')?.value as string | undefined;
  const confirmNewPassword = control.get('confirmNewPassword')?.value as string | undefined;

  const errors: ValidationErrors = {};
  if (newPassword && confirmNewPassword && newPassword !== confirmNewPassword) {
    errors['passwordMismatch'] = true;
  }

  if (currentPassword && newPassword && currentPassword === newPassword) {
    errors['sameAsCurrentPassword'] = true;
  }

  return Object.keys(errors).length > 0 ? errors : null;
}

@Component({
  selector: 'app-account-management',
  standalone: true,
  imports: [ReactiveFormsModule, DatePipe],
  templateUrl: './account-management.component.html',
  styleUrl: './account-management.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AccountManagementComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly accountService = inject(AccountService);
  readonly authService = inject(AuthService);
  private readonly destroyRef = inject(DestroyRef);

  readonly profile = signal<AccountProfileDto | null>(null);
  readonly loadingProfile = signal(false);
  readonly loadError = signal<string | null>(null);

  readonly savingProfile = signal(false);
  readonly profileError = signal<string | null>(null);
  readonly profileSuccess = signal<string | null>(null);

  readonly changingPassword = signal(false);
  readonly passwordError = signal<string | null>(null);
  readonly passwordSuccess = signal<string | null>(null);

  readonly limits = TODO_VALIDATION_LIMITS;

  readonly profileForm = this.fb.nonNullable.group({
    displayName: [
      '',
      [Validators.maxLength(TODO_VALIDATION_LIMITS.displayNameMaxLength)],
    ],
    email: [
      '',
      [
        Validators.required,
        Validators.email,
        Validators.maxLength(TODO_VALIDATION_LIMITS.emailMaxLength),
      ],
    ],
    phoneNumber: [
      '',
      [
        Validators.maxLength(TODO_VALIDATION_LIMITS.phoneNumberMaxLength),
        optionalPhoneValidator,
      ],
    ],
  });

  readonly passwordForm = this.fb.nonNullable.group(
    {
      currentPassword: ['', [Validators.required]],
      newPassword: [
        '',
        [
          Validators.required,
          Validators.minLength(TODO_VALIDATION_LIMITS.passwordMinLength),
          Validators.maxLength(TODO_VALIDATION_LIMITS.passwordMaxLength),
          Validators.pattern(/^(?=.*[a-z])(?=.*[A-Z])(?=.*\d).+$/),
        ],
      ],
      confirmNewPassword: ['', [Validators.required]],
    },
    { validators: passwordChangeValidator }
  );

  ngOnInit(): void {
    this.loadProfile();
  }

  loadProfile(): void {
    this.loadingProfile.set(true);
    this.loadError.set(null);

    this.accountService
      .getProfile()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (profile) => {
          this.applyProfile(profile);
          this.loadingProfile.set(false);
        },
        error: (err: unknown) => {
          this.loadingProfile.set(false);
          this.loadError.set(
            this.formatApiError(err, 'Failed to load account information.')
          );
        },
      });
  }

  saveProfile(): void {
    this.profileError.set(null);
    this.profileSuccess.set(null);

    if (this.profileForm.invalid) {
      this.profileForm.markAllAsTouched();
      return;
    }

    const { displayName, email, phoneNumber } = this.profileForm.getRawValue();
    this.savingProfile.set(true);

    this.accountService
      .updateProfile({
        displayName: displayName.trim(),
        email: email.trim(),
        phoneNumber: phoneNumber.trim() || null,
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (updated) => {
          this.applyProfile(updated);
          this.savingProfile.set(false);
          this.profileSuccess.set('Profile updated successfully.');
        },
        error: (err: unknown) => {
          this.savingProfile.set(false);
          this.profileError.set(
            this.formatApiError(err, 'Failed to update personal profile.')
          );
        },
      });
  }

  submitPasswordChange(): void {
    this.passwordError.set(null);
    this.passwordSuccess.set(null);

    if (this.passwordForm.invalid) {
      this.passwordForm.markAllAsTouched();
      return;
    }

    const { currentPassword, newPassword } = this.passwordForm.getRawValue();
    this.changingPassword.set(true);

    this.accountService
      .changePassword({
        currentPassword,
        newPassword,
        rememberMe: this.authService.rememberMe(),
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (response) => {
          this.changingPassword.set(false);
          this.passwordForm.reset({
            currentPassword: '',
            newPassword: '',
            confirmNewPassword: '',
          });
          this.profile.update((current) =>
            current ? { ...current, activeSessionCount: 1 } : current
          );
          const revokedLabel =
            response.revokedSessionCount === 1
              ? '1 prior session revoked.'
              : `${response.revokedSessionCount} prior sessions revoked.`;
          this.passwordSuccess.set(
            `Password updated. ${revokedLabel}`
          );
        },
        error: (err: unknown) => {
          this.changingPassword.set(false);
          this.passwordError.set(
            this.formatApiError(err, 'Failed to update password.')
          );
        },
      });
  }

  private applyProfile(profile: AccountProfileDto): void {
    this.profile.set(profile);
    this.profileForm.reset({
      displayName: profile.displayName ?? '',
      email: profile.email ?? '',
      phoneNumber: profile.phoneNumber ?? '',
    });
  }

  private formatApiError(err: unknown, fallback: string): string {
    if (err instanceof TodoApiError) {
      const validationErrors = err.validationErrors;
      if (validationErrors) {
        const firstMessage = Object.values(validationErrors).flat()[0];
        if (firstMessage) {
          return firstMessage;
        }
      }

      return err.errorResponse.detail ?? err.message;
    }

    if (err instanceof Error) {
      return err.message;
    }

    return fallback;
  }
}
