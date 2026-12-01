import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { finalize, map } from 'rxjs';
import { postAuthDestination } from '../../core/auth/auth-navigation';
import { AuthService } from '../../core/auth/auth.service';
import { ApiError, normalizeHttpError } from '../../core/http/api-error';
import {
  fieldMessage,
  identityPassword,
  matchingPasswords,
  nonBlank,
  passwordHint,
} from './auth-form-validation';
import { AuthField } from './ui/auth-field';
import { AuthFrame } from './ui/auth-frame';

@Component({
  selector: 'app-register-page',
  imports: [AuthField, AuthFrame, ReactiveFormsModule, RouterLink],
  templateUrl: './register-page.html',
  styleUrl: './auth-page.scss',
})
export class RegisterPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly returnUrl = toSignal(
    inject(ActivatedRoute).queryParamMap.pipe(map((params) => params.get('returnUrl'))),
    { initialValue: null },
  );
  protected readonly pending = signal(false);
  protected readonly error = signal<ApiError | null>(null);
  protected readonly fieldMessage = fieldMessage;
  protected readonly passwordHint = passwordHint;
  protected readonly form = inject(NonNullableFormBuilder).group(
    {
      firstName: ['', [nonBlank, Validators.maxLength(50)]],
      lastName: ['', [nonBlank, Validators.maxLength(50)]],
      email: ['', [Validators.required, Validators.email]],
      password: ['', [nonBlank, identityPassword]],
      confirmPassword: ['', nonBlank],
    },
    { validators: matchingPasswords },
  );

  constructor() {
    this.form.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => this.error.set(null));
  }

  protected confirmationError(): string | undefined {
    const field = this.form.controls.confirmPassword;
    const message = fieldMessage(field, 'Confirm password', 'confirmPassword', this.error());
    return (
      message ??
      (field.touched && this.form.hasError('passwordMismatch')
        ? 'The passwords do not match.'
        : undefined)
    );
  }

  protected submit(): void {
    if (this.pending()) {
      return;
    }

    this.form.markAllAsTouched();
    if (this.form.invalid) {
      return;
    }

    this.error.set(null);
    this.pending.set(true);
    const values = this.form.getRawValue();
    this.auth
      .register({
        ...values,
        email: values.email.trim(),
        firstName: values.firstName.trim(),
        lastName: values.lastName.trim(),
      })
      .pipe(
        takeUntilDestroyed(this.destroyRef),
        finalize(() => this.pending.set(false)),
      )
      .subscribe({
        next: () => {
          this.form.reset();
          void this.router.navigateByUrl(
            postAuthDestination(this.router, this.auth.roles(), this.returnUrl()),
            {
              replaceUrl: true,
            },
          );
        },
        error: (error: unknown) => this.error.set(normalizeHttpError(error)),
      });
  }
}
