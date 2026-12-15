import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import {
  AbstractControl,
  FormBuilder,
  ReactiveFormsModule,
  ValidationErrors,
  Validators,
} from '@angular/forms';
import { Router, RouterLink } from '@angular/router';

import {
  TODO_VALIDATION_LIMITS,
  TodoApiError,
} from '../../../../core/models/todo.models';
import { AuthService } from '../../../../core/services/auth.service';

function passwordsMatchValidator(control: AbstractControl): ValidationErrors | null {
  const password = control.get('password')?.value as string | undefined;
  const confirmPassword = control.get('confirmPassword')?.value as string | undefined;

  if (!password || !confirmPassword) {
    return null;
  }

  return password === confirmPassword ? null : { passwordMismatch: true };
}

@Component({
  selector: 'app-register',
  standalone: true,
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './register.component.html',
  styleUrl: './register.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RegisterComponent {
  private readonly fb = inject(FormBuilder);
  private readonly authService = inject(AuthService);
  private readonly router = inject(Router);

  readonly submitting = signal(false);
  readonly errorMessage = signal<string | null>(null);

  readonly form = this.fb.nonNullable.group(
    {
      email: [
        '',
        [
          Validators.required,
          Validators.email,
          Validators.maxLength(TODO_VALIDATION_LIMITS.emailMaxLength),
        ],
      ],
      password: [
        '',
        [
          Validators.required,
          Validators.minLength(TODO_VALIDATION_LIMITS.passwordMinLength),
          Validators.maxLength(TODO_VALIDATION_LIMITS.passwordMaxLength),
          Validators.pattern(/^(?=.*[a-z])(?=.*[A-Z])(?=.*\d).+$/),
        ],
      ],
      confirmPassword: ['', [Validators.required]],
      rememberMe: [false],
    },
    { validators: passwordsMatchValidator }
  );

  submit(): void {
    this.errorMessage.set(null);

    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const { email, password, rememberMe } = this.form.getRawValue();
    this.submitting.set(true);

    this.authService
      .register({
        email: email.trim(),
        password,
        rememberMe,
      })
      .subscribe({
        next: () => {
          this.submitting.set(false);
          void this.router.navigateByUrl('/todos');
        },
        error: (err: unknown) => {
          this.submitting.set(false);
          this.errorMessage.set(this.formatErrorMessage(err));
        },
      });
  }

  private formatErrorMessage(err: unknown): string {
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

    return 'Registration failed. Please check your details and try again.';
  }
}
