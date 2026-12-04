import { Component, effect, inject, linkedSignal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, ValidatorFn } from '@angular/forms';
import { finalize } from 'rxjs';
import { UpdateUserProfileDto } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { ApiError, normalizeHttpError } from '../../core/http/api-error';
import { ContentState } from '../../shared/ui/content-state/content-state';
import { PageHeading } from '../../shared/ui/page-heading/page-heading';
import { fieldMessage, nonBlank } from '../auth/auth-form-validation';
import { AuthField } from '../auth/ui/auth-field';
import { AccountProfile } from './account-profile';

const nameLength: ValidatorFn = (control) => {
  const length = String(control.value).trim().length;
  if (length === 1) return { minlength: true };
  return length > 50 ? { maxlength: true } : null;
};

@Component({
  selector: 'app-profile-page',
  imports: [AuthField, ContentState, PageHeading, ReactiveFormsModule],
  templateUrl: './profile-page.html',
  styleUrl: './account-forms.scss',
})
export class ProfilePage {
  private readonly auth = inject(AuthService);
  private readonly account = inject(AccountProfile);
  protected readonly profile = this.account.resource;
  protected readonly form = inject(NonNullableFormBuilder).group({
    firstName: ['', [nonBlank, nameLength]],
    lastName: ['', [nonBlank, nameLength]],
  });
  protected readonly saving = this.account.saving;
  protected readonly saved = linkedSignal({ source: this.auth.user, computation: () => false });
  protected readonly error = linkedSignal<ReturnType<typeof this.auth.user>, ApiError | null>({
    source: this.auth.user,
    computation: () => null,
  });

  constructor() {
    effect(() => {
      const state = this.profile.state();
      if (state.status === 'loaded') this.form.reset(state.value);
      else this.form.reset();
    });
  }

  protected errorFor(field: keyof UpdateUserProfileDto, label: string): string | undefined {
    const control = this.form.controls[field];
    return (
      fieldMessage(control, label, field, this.error()) ??
      (control.touched && control.hasError('minlength')
        ? label + ' must be at least 2 characters.'
        : undefined)
    );
  }

  protected discard(): void {
    const state = this.profile.state();
    if (this.saving() || state.status !== 'loaded') return;
    this.form.reset(state.value);
    this.error.set(null);
    this.saved.set(false);
  }

  protected submit(): void {
    const scope = this.profile.scope();
    const state = this.profile.state();
    if (!scope || state.status !== 'loaded' || this.saving()) return;
    this.form.markAllAsTouched();
    this.saved.set(false);
    if (this.form.invalid) return;

    const { firstName, lastName } = this.form.getRawValue();
    this.error.set(null);
    this.saving.set(true);
    this.profile
      .whileCurrent(
        scope,
        this.auth.updateProfile({
          firstName: firstName.trim(),
          lastName: lastName.trim(),
        }),
      )
      .pipe(
        finalize(() => {
          if (this.profile.scope() === scope) this.saving.set(false);
        }),
      )
      .subscribe({
        next: (updated) => {
          this.profile.replace(scope, updated);
          this.saved.set(true);
        },
        error: (error: unknown) => {
          if (this.profile.scope() === scope) this.error.set(normalizeHttpError(error));
        },
      });
  }
}
