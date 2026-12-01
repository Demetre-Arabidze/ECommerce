import { AbstractControl, FormControl, ValidationErrors } from '@angular/forms';
import { ApiError } from '../../core/http/api-error';

export const passwordHint =
  'Use at least 8 characters, including an uppercase letter, a lowercase letter, and a number.';

export function nonBlank(control: AbstractControl): ValidationErrors | null {
  return typeof control.value === 'string' && control.value.trim() === ''
    ? { required: true }
    : null;
}

export function identityPassword(control: AbstractControl): ValidationErrors | null {
  const value: unknown = control.value;
  if (typeof value !== 'string' || !value) {
    return null;
  }
  return value.length >= 8 && /[A-Z]/.test(value) && /[a-z]/.test(value) && /[0-9]/.test(value)
    ? null
    : { identityPassword: true };
}

export function matchingPasswords(control: AbstractControl): ValidationErrors | null {
  return control.get('password')?.value === control.get('confirmPassword')?.value
    ? null
    : { passwordMismatch: true };
}

export function fieldMessage(
  field: FormControl<string>,
  label: string,
  name: string,
  error: ApiError | null,
): string | undefined {
  const serverMessage = Object.entries(error?.fieldErrors ?? {}).find(([key]) => {
    return key.toLowerCase().replace(/^\$\./, '') === name.toLowerCase();
  });
  if (serverMessage) {
    return serverMessage[1].join(' ');
  }

  if (!field.touched) {
    return;
  }

  if (field.hasError('required')) {
    return label + ' is required.';
  }
  if (field.hasError('email')) {
    return 'Enter a valid email address.';
  }
  if (field.hasError('maxlength')) {
    return label + ' must be 50 characters or fewer.';
  }
  if (field.hasError('identityPassword')) {
    return passwordHint;
  }
  return undefined;
}
