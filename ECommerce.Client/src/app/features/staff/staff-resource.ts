import { DestroyRef, Signal, computed, inject, linkedSignal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { Observable, filter, finalize, takeUntil } from 'rxjs';
import { SessionUser } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { sessionResource } from '../../core/auth/customer-resource';
import { ApiError, normalizeHttpError } from '../../core/http/api-error';

export function staffUser() {
  const auth = inject(AuthService);
  return computed(() => (auth.hasStaffAccess() ? auth.user() : null));
}

export function staffResource<K, T>(key: Signal<K | null>, read: (value: K) => Observable<T>) {
  return sessionResource(key, read, staffUser());
}

export type StaffWriteFeedback =
  | { readonly status: 'success'; readonly message: string }
  | { readonly status: 'error'; readonly error: ApiError; readonly uncertain: boolean };
type StaffWriteError = Extract<StaffWriteFeedback, { status: 'error' }>;

export function staffWrite(scope: Signal<object | null> = staffUser()) {
  const auth = inject(AuthService);
  const destroy = inject(DestroyRef);
  const changes = toObservable(scope);
  const busy = linkedSignal({ source: scope, computation: () => false });
  const feedback = linkedSignal<object | null, StaffWriteFeedback | null>({
    source: scope,
    computation: () => null,
  });
  const blocked = computed(() => {
    const result = feedback();
    return busy() || (result?.status === 'error' && result.uncertain);
  });

  function current(owner: SessionUser, key: object) {
    return scope() === key && auth.activeSession()?.user === owner && auth.hasStaffAccess();
  }

  return {
    busy: busy.asReadonly(),
    feedback: feedback.asReadonly(),
    blocked,
    reset(): void {
      if (!busy()) feedback.set(null);
    },
    run<T>(
      request: Observable<T>,
      message: string | null,
      done: (value: T) => void,
      failed?: (result: StaffWriteError) => void,
    ): void {
      const key = scope();
      const owner = auth.activeSession()?.user;
      if (!key || !owner || !current(owner, key) || blocked()) return;
      busy.set(true);
      feedback.set(null);
      request
        .pipe(
          takeUntilDestroyed(destroy),
          takeUntil(changes.pipe(filter(() => scope() !== key))),
          finalize(() => {
            if (scope() === key) busy.set(false);
          }),
        )
        .subscribe({
          next: (value) => {
            if (!current(owner, key)) return;
            if (message !== null) feedback.set({ status: 'success', message });
            done(value);
          },
          error: (failure: unknown) => {
            if (!current(owner, key)) return;
            const error = normalizeHttpError(failure);
            const status = error.status;
            const result: StaffWriteError = {
              status: 'error',
              error,
              uncertain:
                status === null ||
                status === 0 ||
                status === 408 ||
                status >= 500 ||
                (status >= 200 && status < 300),
            };
            feedback.set(result);
            failed?.(result);
          },
        });
    },
  };
}
