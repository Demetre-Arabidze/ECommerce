import { Component, DestroyRef, effect, inject, linkedSignal, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import {
  AbstractControl,
  NonNullableFormBuilder,
  ReactiveFormsModule,
  ValidationErrors,
} from '@angular/forms';
import { filter, finalize, takeUntil } from 'rxjs';
import { AuthService } from '../../core/auth/auth.service';
import { ApiError, normalizeHttpError } from '../../core/http/api-error';
import { PageHeading } from '../../shared/ui/page-heading/page-heading';
import {
  fieldMessage,
  identityPassword,
  matchingPasswords,
  nonBlank,
  passwordHint,
} from '../auth/auth-form-validation';
import { AuthField } from '../auth/ui/auth-field';

function differentPasswords(form: AbstractControl): ValidationErrors | null {
  const password = form.get('password')?.value;
  return password && password === form.get('currentPassword')?.value
    ? { samePassword: true }
    : null;
}

@Component({
  selector: 'app-security-page',
  imports: [AuthField, PageHeading, ReactiveFormsModule],
  templateUrl: './security-page.html',
  styleUrl: './account-forms.scss',
})
export class SecurityPage {
  private readonly auth = inject(AuthService);
  private readonly user$ = toObservable(this.auth.user);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly maskVersion = signal(0);
  protected readonly saving = linkedSignal({ source: this.auth.user, computation: () => false });
  protected readonly message = linkedSignal<ReturnType<typeof this.auth.user>, string | null>({
    source: this.auth.user,
    computation: () => null,
  });
  protected readonly error = linkedSignal<ReturnType<typeof this.auth.user>, ApiError | null>({
    source: this.auth.user,
    computation: () => null,
  });
  protected readonly passwordHint = passwordHint;
  protected readonly form = inject(NonNullableFormBuilder).group(
    {
      currentPassword: ['', nonBlank],
      password: ['', [nonBlank, identityPassword]],
      confirmPassword: ['', nonBlank],
    },
    { validators: [matchingPasswords, differentPasswords] },
  );

  constructor() {
    effect(() => {
      this.auth.user();
      this.clearPasswords();
    });
    this.destroyRef.onDestroy(() => this.form.reset(undefined, { emitEvent: false }));
    this.form.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => {
      this.error.set(null);
      this.message.set(null);
    });
  }

  protected currentError(): string | undefined {
    const error = this.error();
    if (error?.status === 400 && error.message === 'Current password is incorrect.')
      return error.message;
    return fieldMessage(
      this.form.controls.currentPassword,
      'Current password',
      'currentPassword',
      error,
    );
  }

  protected newError(): string | undefined {
    const field = this.form.controls.password;
    return (
      fieldMessage(field, 'New password', 'newPassword', this.error()) ??
      (field.touched && this.form.hasError('samePassword')
        ? 'Choose a different password.'
        : undefined)
    );
  }

  protected confirmationError(): string | undefined {
    const field = this.form.controls.confirmPassword;
    return (
      fieldMessage(field, 'Confirm new password', 'confirmNewPassword', this.error()) ??
      (field.touched && this.form.hasError('passwordMismatch')
        ? 'The passwords do not match.'
        : undefined)
    );
  }

  protected submit(): void {
    const owner = this.auth.activeSession()?.user;
    if (!owner || this.saving()) return;
    this.form.markAllAsTouched();
    if (this.form.invalid) return;
    this.error.set(null);
    this.message.set(null);
    this.saving.set(true);
    const { currentPassword, password, confirmPassword } = this.form.getRawValue();
    this.auth
      .changePassword({
        currentPassword,
        newPassword: password,
        confirmNewPassword: confirmPassword,
      })
      .pipe(
        takeUntilDestroyed(this.destroyRef),
        takeUntil(this.user$.pipe(filter(() => this.auth.user() !== owner))),
        finalize(() => {
          if (this.auth.user() === owner) this.saving.set(false);
        }),
      )
      .subscribe({
        next: ({ message }) => {
          if (this.auth.activeSession()?.user !== owner) return;
          this.clearPasswords();
          this.message.set(message);
        },
        error: (error: unknown) => {
          if (this.auth.activeSession()?.user === owner) this.error.set(normalizeHttpError(error));
        },
      });
  }

  private clearPasswords(): void {
    this.form.reset(undefined, { emitEvent: false });
    this.maskVersion.update((version) => version + 1);
  }
}
