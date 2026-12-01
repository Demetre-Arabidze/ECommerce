import { Observable, catchError, map, of, startWith } from 'rxjs';
import { ApiError, normalizeHttpError } from '../../core/http/api-error';

export type CatalogResult<T> =
  | { readonly status: 'loading' }
  | { readonly status: 'loaded'; readonly value: T }
  | { readonly status: 'error'; readonly error: ApiError };

export function catalogResult<T>(request: Observable<T>): Observable<CatalogResult<T>> {
  return request.pipe(
    map((value): CatalogResult<T> => ({ status: 'loaded', value })),
    catchError((error: unknown) =>
      of<CatalogResult<T>>({ status: 'error', error: normalizeHttpError(error) }),
    ),
    startWith({ status: 'loading' } as const),
  );
}
