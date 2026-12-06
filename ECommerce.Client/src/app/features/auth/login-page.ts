import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { finalize, map } from 'rxjs';
import { postAuthDestination } from '../../core/auth/auth-navigation';
import { AuthService } from '../../core/auth/auth.service';
import { ApiError, normalizeHttpError } from '../../core/http/api-error';
import { fieldMessage, nonBlank } from './auth-form-validation';
import { AuthField } from './ui/auth-field';
import { AuthFrame } from './ui/auth-frame';

@Component({
  selector: 'app-login-page',
  imports: [AuthField, AuthFrame, ReactiveFormsModule, RouterLink],
  templateUrl: './login-page.html',
  styleUrl: './auth-page.scss',
})
export class LoginPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly passwordChanged =
    this.router.currentNavigation()?.extras.state?.['passwordChanged'] === true;
  protected readonly returnUrl = toSignal(
    inject(ActivatedRoute).queryParamMap.pipe(map((params) => params.get('returnUrl'))),
    { initialValue: null },
  );
  protected readonly pending = signal(false);
  protected readonly error = signal<ApiError | null>(null);
  protected readonly fieldMessage = fieldMessage;
  protected readonly form = inject(NonNullableFormBuilder).group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', nonBlank],
  });

  constructor() {
    this.form.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => this.error.set(null));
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
    const { email, password } = this.form.getRawValue();
    this.auth
      .login({ email: email.trim(), password })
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
