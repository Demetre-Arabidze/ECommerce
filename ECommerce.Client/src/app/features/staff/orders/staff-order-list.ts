import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { ContentState } from '../../../shared/ui/content-state/content-state';
import { PageHeading } from '../../../shared/ui/page-heading/page-heading';
import { GelPrice } from '../../catalog/components/product-price';
import { orderDateTime, paymentMethodLabels } from '../../orders/order.models';
import { staffResource } from '../staff-resource';
import {
  emptyOrderFilters,
  orderOptions,
  parseOrderQuery,
  paymentOptions,
  readOrderFilters,
} from './staff-order-query';
import { StaffOrderStatus } from './staff-order-status';
import { StaffOrdersApi } from './staff-orders-api';

@Component({
  selector: 'app-staff-order-list',
  imports: [
    ContentState,
    DatePipe,
    DecimalPipe,
    GelPrice,
    PageHeading,
    ReactiveFormsModule,
    RouterLink,
    StaffOrderStatus,
  ],
  templateUrl: './staff-order-list.html',
  styleUrl: './staff-order-list.scss',
})
export class StaffOrderList {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly api = inject(StaffOrdersApi);
  private readonly params = toSignal(this.route.queryParamMap, { requireSync: true });
  private readonly filters = computed(() => readOrderFilters(this.params()));
  protected readonly parsed = computed(() =>
    parseOrderQuery(this.filters(), this.params().get('pageNumber'), this.params().get('pageSize')),
  );
  private readonly query = computed(() => this.parsed().query);
  protected readonly orders = staffResource(this.query, (query) => this.api.list(query));
  protected readonly orderOptions = orderOptions;
  protected readonly paymentOptions = paymentOptions;
  protected readonly methods = paymentMethodLabels;
  protected readonly dateTime = orderDateTime;
  protected readonly error = signal<string | null>(null);
  protected readonly form = inject(FormBuilder).nonNullable.group(emptyOrderFilters);

  constructor() {
    effect(() => {
      this.form.reset(this.filters());
      this.error.set(this.parsed().error);
    });
  }

  protected apply(): void {
    const filters = this.form.getRawValue();
    const result = parseOrderQuery(filters);
    this.error.set(result.error);
    if (result.query) {
      void this.router.navigate(['/staff/orders'], {
        queryParams: {
          userId: result.query.userId,
          status: result.query.status,
          paymentStatus: result.query.paymentStatus,
          fromDate: filters.fromDate || undefined,
          toDate: filters.toDate || undefined,
          pageSize: this.query()?.pageSize,
        },
      });
    }
  }

  protected clear(): void {
    this.form.reset(emptyOrderFilters);
    this.error.set(null);
    void this.router.navigate(['/staff/orders']);
  }

  protected page(pageNumber: number) {
    const filters = this.filters();
    return {
      userId: filters.userId || undefined,
      status: filters.status || undefined,
      paymentStatus: filters.paymentStatus || undefined,
      fromDate: filters.fromDate || undefined,
      toDate: filters.toDate || undefined,
      pageNumber,
      pageSize: this.query()?.pageSize,
    };
  }
}
