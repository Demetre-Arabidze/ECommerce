import { DestroyRef, Signal, computed, inject, linkedSignal, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable, toSignal } from '@angular/core/rxjs-interop';
import {
  EMPTY,
  Observable,
  catchError,
  filter,
  map,
  of,
  startWith,
  switchMap,
  takeUntil,
} from 'rxjs';
import { ApiError, normalizeHttpError } from '../http/api-error';
import { SessionUser } from './auth.models';
import { AuthService } from './auth.service';

export function customerUser(): Signal<SessionUser | null> {
  const auth = inject(AuthService);
  return computed(() => (auth.hasCustomerAccess() ? auth.user() : null));
}

type ReadState<T> =
  | { readonly status: 'idle' | 'loading' }
  | { readonly status: 'loaded'; readonly value: T }
  | { readonly status: 'error'; readonly error: ApiError };

export function customerResource<K, T>(
  key: Signal<K | null>,
  read: (key: K, owner: SessionUser) => Observable<T>,
) {
  return sessionResource(key, read, customerUser());
}

export function sessionResource<K, T>(
  key: Signal<K | null>,
  read: (key: K, owner: SessionUser) => Observable<T>,
  user = inject(AuthService).user,
) {
  const auth = inject(AuthService);
  const destroyRef = inject(DestroyRef);
  const revision = signal(0);
  const scope = computed(() => {
    const owner = user();
    const value = key();
    return owner && value !== null ? { owner, key: value, revision: revision() } : null;
  });
  const scope$ = toObservable(scope);
  type Scope = NonNullable<ReturnType<typeof scope>>;
  const updated = linkedSignal<Scope | null, { scope: Scope; value: T } | null>({
    source: scope,
    computation: () => null,
  });
  const loaded = toSignal(
    scope$.pipe(
      switchMap((current) => {
        if (!current || auth.activeSession()?.user !== current.owner) return of(undefined);
        return read(current.key, current.owner).pipe(
          map((value) => ({ scope: current, state: { status: 'loaded', value } as const })),
          catchError((error: unknown) =>
            of({
              scope: current,
              state: { status: 'error', error: normalizeHttpError(error) } as const,
            }),
          ),
          startWith(undefined),
        );
      }),
    ),
  );
  const state = computed<ReadState<T>>(() => {
    const current = scope();
    if (!current) return { status: 'idle' };
    const replacement = updated();
    if (replacement?.scope === current) return { status: 'loaded', value: replacement.value };
    const result = loaded();
    return result?.scope === current ? result.state : { status: 'loading' };
  });

  return {
    state,
    scope,
    refresh(): void {
      updated.set(null);
      revision.update((value) => value + 1);
    },
    replace(current: Scope, value: T): void {
      if (scope() === current) updated.set({ scope: current, value });
    },
    whileCurrent<R>(current: Scope, request: Observable<R>): Observable<R> {
      if (scope() !== current || auth.activeSession()?.user !== current.owner) return EMPTY;
      return request.pipe(
        takeUntilDestroyed(destroyRef),
        takeUntil(scope$.pipe(filter(() => scope() !== current))),
        filter(() => scope() === current && auth.activeSession()?.user === current.owner),
      );
    },
  };
}
