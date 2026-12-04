import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { environment } from '../../../../environments/environment';
import { PagedResult } from '../../../shared/models/paged-result';
import { OrderDto, OrderStatus, OrderSummaryDto } from '../../orders/order.models';
import { StaffOrderQuery } from './staff-order-query';

export interface UpdateOrderStatusDto {
  readonly status: OrderStatus;
  readonly paymentReceived?: boolean;
}

@Injectable({ providedIn: 'root' })
export class StaffOrdersApi {
  private readonly http = inject(HttpClient);
  private readonly url = environment.apiBaseUrl + '/orders';

  list({ pageNumber, pageSize, userId, status, paymentStatus, fromDate, toDate }: StaffOrderQuery) {
    return this.http.get<PagedResult<OrderSummaryDto>>(this.url, {
      params: {
        pageNumber,
        pageSize,
        ...(userId !== undefined ? { userId } : {}),
        ...(status !== undefined ? { status } : {}),
        ...(paymentStatus !== undefined ? { paymentStatus } : {}),
        ...(fromDate ? { fromDate } : {}),
        ...(toDate ? { toDate } : {}),
      },
    });
  }

  get(id: number) {
    return this.http.get<OrderDto>(this.url + '/' + id);
  }

  updateStatus(id: number, request: UpdateOrderStatusDto) {
    return this.http.put<OrderDto>(this.url + '/' + id + '/status', request);
  }

  cancel(id: number) {
    return this.http.put<OrderDto>(this.url + '/' + id + '/cancel', null);
  }
}
