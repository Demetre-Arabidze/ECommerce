import { computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import {
  EMPTY,
  Observable,
  Subject,
  catchError,
  exhaustMap,
  of,
  startWith,
  switchMap,
  tap,
} from 'rxjs';
import { AuthService } from '../../core/auth/auth.service';
import { ApiError, normalizeHttpError } from '../../core/http/api-error';

type ShoppingOperation = 'add' | 'update' | 'remove' | 'clear';

interface MutationFeedback {
  readonly operation: ShoppingOperation;
  readonly productId: number | null;
  readonly status: 'pending' | 'success' | 'error';
  readonly message: string;
}

interface ShoppingState<T> {
  readonly data: T | null;
  readonly loading: boolean;
  readonly loadError: ApiError | null;
  readonly mutation: MutationFeedback | null;
}

interface Mutation<T> {
  readonly operation: ShoppingOperation;
  readonly productId: number | null;
  readonly successMessage: string;
  readonly write: () => Observable<T | void>;
}

const idle = { data: null, loading: false, loadError: null, mutation: null };
const loading = { ...idle, loading: true };

export function createShoppingState<T>(get: () => Observable<T>) {
  const auth = inject(AuthService);
  // AuthService replaces the user object on every new session, including repeat sign-ins.
  const customer = computed(() => (auth.hasCustomerAccess() ? auth.user() : null));
  const snapshot = signal<{
    owner: NonNullable<ReturnType<typeof customer>>;
    value: ShoppingState<T>;
  } | null>(null);
  const commands = new Subject<Mutation<T> | null>();
  const state = computed<ShoppingState<T>>(() => {
    const owner = customer();
    const current = snapshot();
    if (!owner) return idle;
    return current?.owner === owner ? current.value : loading;
  });
  const busy = computed(() => state().loading || state().mutation?.status === 'pending');

  toObservable(customer)
    .pipe(
      switchMap((owner) => {
        snapshot.set(null);
        if (!owner) return EMPTY;
        const isCurrent = () => auth.activeSession()?.user === owner;
        const publish = (value: ShoppingState<T>) => {
          if (isCurrent()) snapshot.set({ owner, value });
        };
        const read = (mutation: MutationFeedback | null) =>
          get().pipe(
            tap((data) => publish({ ...idle, data, mutation })),
            catchError((error: unknown) => {
              publish({ ...idle, loadError: normalizeHttpError(error), mutation });
              return EMPTY;
            }),
          );

        return commands.pipe(
          startWith(null),
          exhaustMap((command) => {
            if (!isCurrent()) return EMPTY;
            if (!command) {
              publish({ ...loading, data: state().data });
              return read(null);
            }
            const previous = state().data;
            const feedback = (
              status: MutationFeedback['status'],
              message: string,
            ): MutationFeedback => ({
              operation: command.operation,
              productId: command.productId,
              status,
              message,
            });
            publish({ ...idle, data: previous, mutation: feedback('pending', '') });
            return command.write().pipe(
              switchMap((data) => {
                const mutation = feedback('success', command.successMessage);
                if (!isCurrent()) return EMPTY;
                if (data == null) return read(mutation);
                publish({ ...idle, data, mutation });
                return of(data);
              }),
              catchError((error: unknown) => {
                if (!isCurrent()) return EMPTY;
                const normalized = normalizeHttpError(error);
                const message =
                  Object.values(normalized.fieldErrors).flat()[0] ?? normalized.message;
                const status = normalized.status;
                const uncertain =
                  status === null ||
                  status === 0 ||
                  status >= 500 ||
                  (status >= 200 && status < 300);
                const mutation = feedback(
                  'error',
                  uncertain ? 'The change could not be confirmed. ' + message : message,
                );
                if (uncertain || status === 404 || status === 409) return read(mutation);
                publish({ ...idle, data: previous, mutation });
                return EMPTY;
              }),
            );
          }),
        );
      }),
      takeUntilDestroyed(),
    )
    .subscribe();

  return {
    state,
    busy,
    refresh(): void {
      if (customer() && !busy()) commands.next(null);
    },
    mutate(command: Mutation<T>): void {
      if (customer() && state().data && !busy()) commands.next(command);
    },
  };
}
