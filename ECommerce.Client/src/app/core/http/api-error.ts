import { HttpErrorResponse } from '@angular/common/http';

export interface ApiError {
  readonly status: number | null;
  readonly message: string;
  readonly fieldErrors: Readonly<Record<string, readonly string[]>>;
  readonly retryAfterSeconds?: number;
  readonly code?: string;
}

export function normalizeHttpError(error: unknown): ApiError {
  if (!(error instanceof HttpErrorResponse)) {
    return { status: null, message: 'An unexpected error occurred.', fieldErrors: {} };
  }

  if (error.status === 0) {
    return {
      status: 0,
      message:
        'The API could not be reached. Check that it is running and its HTTPS certificate is trusted.',
      fieldErrors: {},
    };
  }

  const body: unknown = error.error;
  const details = isRecord(body) ? body : {};
  const message = [details['Message'], details['detail'], details['title']].find(isMessage);
  const retryAfter = error.status === 429 ? error.headers.get('Retry-After') : null;
  const seconds = retryAfter !== null && /^\d+$/.test(retryAfter) ? Number(retryAfter) : NaN;

  return {
    status: error.status,
    message: message ?? `The API request failed (HTTP ${error.status}).`,
    fieldErrors: readFieldErrors(details['errors']),
    ...(isMessage(details['Code']) ? { code: details['Code'] } : {}),
    ...(Number.isSafeInteger(seconds) && seconds > 0 ? { retryAfterSeconds: seconds } : {}),
  };
}

function readFieldErrors(value: unknown): ApiError['fieldErrors'] {
  if (!isRecord(value)) {
    return {};
  }

  const entries: [string, string[]][] = [];
  for (const [field, messages] of Object.entries(value)) {
    if (Array.isArray(messages)) {
      const fieldMessages = messages.filter(isMessage);
      if (fieldMessages.length > 0) {
        entries.push([field, fieldMessages]);
      }
    }
  }

  return Object.fromEntries(entries);
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function isMessage(value: unknown): value is string {
  return typeof value === 'string' && value.trim().length > 0;
}
