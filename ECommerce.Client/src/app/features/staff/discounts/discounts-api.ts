import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, map, throwError } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { decimalAmount, decimalCents } from './discount-money';
import { DiscountDto, SaveDiscountDto } from './discount.models';

function decodeDiscounts<T>(request: Observable<string>): Observable<T> {
  return request.pipe(
    map(
      (body) =>
        JSON.parse(body, (key, value: unknown, context?: { source?: string }) => {
          if (key !== 'value' || typeof value !== 'number') return value;
          // Preserve all digits in SQL decimal(18,2); parsing as a JS number alone can lose cents.
          const digits = context?.source ?? (Math.abs(value) < 10 ** 13 ? String(value) : '');
          if (decimalCents(digits) === null)
            throw new Error('The discount amount could not be read exactly.');
          return digits;
        }) as T,
    ),
    catchError((failure: unknown) => {
      if (!(failure instanceof HttpErrorResponse) || typeof failure.error !== 'string')
        return throwError(() => failure);
      try {
        const error: unknown = JSON.parse(failure.error);
        return throwError(
          () =>
            new HttpErrorResponse({
              error,
              headers: failure.headers,
              status: failure.status,
              statusText: failure.statusText,
              url: failure.url ?? undefined,
            }),
        );
      } catch {
        return throwError(() => failure);
      }
    }),
  );
}

function encodeDiscount({ value, ...fields }: SaveDiscountDto): string {
  // Only a verified decimal literal bypasses JSON.stringify. All text fields are escaped normally.
  const cents = decimalCents(value);
  if (cents === null) throw new Error('Invalid discount value.');
  return JSON.stringify(fields).slice(0, -1) + ',"value":' + decimalAmount(cents) + '}';
}

@Injectable({ providedIn: 'root' })
export class DiscountsApi {
  private readonly http = inject(HttpClient);
  private readonly url = environment.apiBaseUrl + '/discounts';
  private readonly json = {
    responseType: 'text' as const,
    headers: { 'Content-Type': 'application/json' },
  };

  list() {
    return decodeDiscounts<readonly DiscountDto[]>(
      this.http.get(this.url, { responseType: 'text' }),
    );
  }

  get(id: number) {
    return decodeDiscounts<DiscountDto>(
      this.http.get(this.url + '/' + id, { responseType: 'text' }),
    );
  }

  create(request: SaveDiscountDto) {
    return decodeDiscounts<DiscountDto>(
      this.http.post(this.url, encodeDiscount(request), this.json),
    );
  }

  update(id: number, request: SaveDiscountDto) {
    return decodeDiscounts<DiscountDto>(
      this.http.put(this.url + '/' + id, encodeDiscount(request), this.json),
    );
  }

  delete(id: number) {
    return this.http.delete<void>(this.url + '/' + id);
  }
}
