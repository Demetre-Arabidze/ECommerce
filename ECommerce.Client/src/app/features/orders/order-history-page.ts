import { DatePipe } from '@angular/common';
import { Component, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, ParamMap, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import { customerResource } from '../../core/auth/customer-resource';
import { ContentState } from '../../shared/ui/content-state/content-state';
import { PageHeading } from '../../shared/ui/page-heading/page-heading';
import { GelPrice } from '../catalog/components/product-price';
import {
  orderDateTime,
  orderStatusLabels,
  paymentMethodLabels,
  paymentStatusLabels,
} from './order.models';
import { OrdersApi } from './orders-api';

function pageNumber(params: ParamMap): number {
  const value = params.get('page');
  const page = Number(value);
  return value && /^\d+$/.test(value) && page > 0 && (page - 1) * 10 <= 2_147_483_647 ? page : 1;
}

@Component({
  selector: 'app-order-history-page',
  imports: [ContentState, DatePipe, GelPrice, PageHeading, RouterLink],
  templateUrl: './order-history-page.html',
  styleUrl: './order-history-page.scss',
})
export class OrderHistoryPage {
  private readonly route = inject(ActivatedRoute);
  private readonly api = inject(OrdersApi);
  private readonly page = toSignal(this.route.queryParamMap.pipe(map(pageNumber)), {
    initialValue: pageNumber(this.route.snapshot.queryParamMap),
  });
  protected readonly orders = customerResource(this.page, (page) => this.api.listMine(page));
  protected readonly status = orderStatusLabels;
  protected readonly payment = paymentStatusLabels;
  protected readonly method = paymentMethodLabels;
  protected readonly dateTime = orderDateTime;
}
