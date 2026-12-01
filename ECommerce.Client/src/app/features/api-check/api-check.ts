import { Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { catchError, map, of, startWith, Subject, switchMap } from 'rxjs';
import { ApiError, normalizeHttpError } from '../../core/http/api-error';
import { CategoriesApi } from '../categories/categories-api';

type CheckState =
  | { readonly status: 'loading' }
  | { readonly status: 'connected'; readonly categoryCount: number }
  | { readonly status: 'error'; readonly error: ApiError };

@Component({
  selector: 'app-api-check',
  imports: [RouterLink],
  templateUrl: './api-check.html',
  styleUrl: './api-check.scss',
})
export class ApiCheck {
  private readonly categoriesApi = inject(CategoriesApi);
  private readonly checkRequests = new Subject<void>();

  protected readonly endpoint = this.categoriesApi.endpoint;
  protected readonly result = toSignal(
    this.checkRequests.pipe(
      startWith(undefined),
      switchMap(() =>
        this.categoriesApi.getAll().pipe(
          map((categories): CheckState => ({
            status: 'connected',
            categoryCount: categories.length,
          })),
          catchError((error: unknown) =>
            of<CheckState>({ status: 'error', error: normalizeHttpError(error) }),
          ),
          startWith({ status: 'loading' } as const),
        ),
      ),
    ),
    { requireSync: true },
  );

  protected checkAgain(): void {
    this.checkRequests.next();
  }
}
