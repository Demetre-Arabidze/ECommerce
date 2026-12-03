import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { environment } from '../../../../environments/environment';
import { AddCartItemDto, CartDto, UpdateCartItemDto } from './cart.models';

@Injectable({ providedIn: 'root' })
export class CartApi {
  private readonly http = inject(HttpClient);
  private readonly url = environment.apiBaseUrl + '/cart';

  get() {
    return this.http.get<CartDto>(this.url);
  }

  add(request: AddCartItemDto) {
    return this.http.post<CartDto>(this.url + '/items', request);
  }

  update(itemId: number, request: UpdateCartItemDto) {
    return this.http.put<CartDto>(this.url + '/items/' + itemId, request);
  }

  remove(itemId: number) {
    return this.http.delete<void>(this.url + '/items/' + itemId);
  }

  clear() {
    return this.http.delete<void>(this.url);
  }
}
