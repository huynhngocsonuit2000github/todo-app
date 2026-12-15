import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';

import { sanitizeReturnUrl } from '../../../../core/guards/auth.guard';
import {
  TODO_VALIDATION_LIMITS,
  TodoApiError,
} from '../../../../core/models/todo.models';
import { AuthService } from '../../../../core/services/auth.service';

@Component({
  selector: 'app-login',
  standalone: true,
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './login.component.html',
  styleUrl: './login.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LoginComponent {
  private readonly fb = inject(FormBuilder);
  private readonly authService = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  readonly submitting = signal(false);
  readonly errorMessage = signal<string | null>(null);

  readonly form = this.fb.nonNullable.group({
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
        Validators.maxLength(TODO_VALIDATION_LIMITS.passwordMaxLength),
      ],
    ],
    rememberMe: [false],
  });

  submit(): void {
    this.errorMessage.set(null);

    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const { email, password, rememberMe } = this.form.getRawValue();
    this.submitting.set(true);

    this.authService
      .login({
        email: email.trim(),
        password,
        rememberMe,
      })
      .subscribe({
        next: () => {
          this.submitting.set(false);
          const returnUrl = sanitizeReturnUrl(
            this.route.snapshot.queryParamMap.get('returnUrl')
          );
          void this.router.navigateByUrl(returnUrl);
        },
        error: (err: unknown) => {
          this.submitting.set(false);
          this.errorMessage.set(this.formatErrorMessage(err));
        },
      });
  }

  private formatErrorMessage(err: unknown): string {
    if (err instanceof TodoApiError) {
      return err.errorResponse.detail ?? err.message;
    }

    if (err instanceof Error) {
      return err.message;
    }

    return 'Sign in failed. Please check your credentials and try again.';
  }
}
