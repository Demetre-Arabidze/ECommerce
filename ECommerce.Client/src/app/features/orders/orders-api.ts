import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { environment } from '../../../environments/environment';
import { PagedResult } from '../../shared/models/paged-result';
import { CreateOrderDto, OrderDto, OrderSummaryDto } from './order.models';

@Injectable({ providedIn: 'root' })
export class OrdersApi {
  private readonly http = inject(HttpClient);
  private readonly url = environment.apiBaseUrl + '/orders';

  create(request: CreateOrderDto) {
    return this.http.post<OrderDto>(this.url, request);
  }

  listMine(pageNumber: number, pageSize = 10) {
    return this.http.get<PagedResult<OrderSummaryDto>>(this.url + '/my', {
      params: { pageNumber, pageSize },
    });
  }

  getMine(id: number) {
    return this.http.get<OrderDto>(this.url + '/my/' + id);
  }

  cancelMine(id: number) {
    return this.http.put<OrderDto>(this.url + '/my/' + id + '/cancel', null);
  }
}
