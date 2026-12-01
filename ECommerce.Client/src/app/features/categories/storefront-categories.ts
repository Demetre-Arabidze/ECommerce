import { Injectable, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { Subject, catchError, map, of, startWith, switchMap } from 'rxjs';
import { ApiError, normalizeHttpError } from '../../core/http/api-error';
import { CategoriesApi, CategoryDto } from './categories-api';

export type CategoriesState =
  | { readonly status: 'loading' }
  | { readonly status: 'loaded'; readonly categories: readonly CategoryDto[] }
  | { readonly status: 'error'; readonly error: ApiError };

@Injectable()
export class StorefrontCategories {
  private readonly api = inject(CategoriesApi);
  private readonly refreshRequests = new Subject<void>();

  readonly state = toSignal(
    this.refreshRequests.pipe(
      startWith(undefined),
      switchMap(() =>
        this.api.getAll().pipe(
          map((categories): CategoriesState => ({ status: 'loaded', categories })),
          catchError((error: unknown) =>
            of<CategoriesState>({ status: 'error', error: normalizeHttpError(error) }),
          ),
          startWith({ status: 'loading' } as const),
        ),
      ),
    ),
    { requireSync: true },
  );

  refresh(): void {
    this.refreshRequests.next();
  }
}
