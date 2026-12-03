import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { environment } from '../../../../environments/environment';
import { WishlistDto, WishlistItemExistsDto } from './wishlist.models';

@Injectable({ providedIn: 'root' })
export class WishlistApi {
  private readonly http = inject(HttpClient);
  private readonly url = environment.apiBaseUrl + '/wishlist';

  get() {
    return this.http.get<WishlistDto>(this.url);
  }

  add(productId: number) {
    return this.http.post<WishlistDto>(this.url + '/' + productId, null);
  }

  remove(productId: number) {
    return this.http.delete<void>(this.url + '/' + productId);
  }

  exists(productId: number) {
    return this.http.get<WishlistItemExistsDto>(this.url + '/' + productId + '/exists');
  }

  clear() {
    return this.http.delete<void>(this.url);
  }
}
