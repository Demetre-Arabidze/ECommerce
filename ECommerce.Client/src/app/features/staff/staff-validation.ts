import { ValidatorFn } from '@angular/forms';

export const maxInt = 2_147_483_647;
export const storedImageUrlLimit = 500;

export function requiredText(min: number, max: number): ValidatorFn {
  return ({ value }) => {
    const length = typeof value === 'string' ? value.trim().length : 0;
    return length >= min && length <= max ? null : { textLength: true };
  };
}

export function integer(min: number): ValidatorFn {
  return ({ value }) =>
    Number.isInteger(value) && value >= min && value <= maxInt ? null : { integer: true };
}

export function safeImageUrl(value: string): string | null {
  const text = value.trim();
  if (text.length > storedImageUrlLimit || !/^https?:\/\//i.test(text)) return null;
  try {
    const url = new URL(text);
    return !url.username && !url.password ? text : null;
  } catch {
    return null;
  }
}

export function imageUrl(required: boolean): ValidatorFn {
  return ({ value }) =>
    (!required && !String(value).trim()) || safeImageUrl(String(value)) ? null : { imageUrl: true };
}

export function optionalText(value: string): string | null {
  return value.trim() || null;
}
