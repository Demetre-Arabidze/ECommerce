import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { LucidePlus, LucideRefreshCw } from '@lucide/angular';
import { ContentState } from '../../../shared/ui/content-state/content-state';
import { PageHeading } from '../../../shared/ui/page-heading/page-heading';
import { GelPrice } from '../../catalog/components/product-price';
import { staffResource } from '../staff-resource';
import { discountTime, promotionClock, promotionStatus } from './discount-schedule';
import {
  DiscountTarget,
  DiscountType,
  PromotionStatus,
  discountTarget,
  promotionLabels,
  targetLabel,
} from './discount.models';
import { DiscountsApi } from './discounts-api';
import { PromotionBadge } from './promotion-badge';

const defaultFilters = { search: '', type: null, target: null, status: null };
const pageSize = 10;

@Component({
  selector: 'app-discount-list',
  imports: [
    ContentState,
    DatePipe,
    DecimalPipe,
    GelPrice,
    LucidePlus,
    LucideRefreshCw,
    PageHeading,
    PromotionBadge,
    ReactiveFormsModule,
    RouterLink,
  ],
  templateUrl: './discount-list.html',
  styleUrl: './discount-list.scss',
})
export class DiscountList {
  private readonly api = inject(DiscountsApi);
  private readonly builder = inject(FormBuilder);
  private readonly now = promotionClock();
  protected readonly discounts = staffResource(signal(true), () => this.api.list());
  protected readonly type = DiscountType;
  protected readonly targetLabel = targetLabel;
  protected readonly discountTarget = discountTarget;
  protected readonly dateTime = discountTime;
  protected readonly zone = Intl.DateTimeFormat().resolvedOptions().timeZone;
  protected readonly statuses = Object.entries(promotionLabels);
  protected readonly form = this.builder.group({
    search: this.builder.nonNullable.control(''),
    type: this.builder.control<DiscountType | null>(null),
    target: this.builder.control<DiscountTarget | null>(null),
    status: this.builder.control<PromotionStatus | null>(null),
  });
  private readonly filters = signal(this.form.getRawValue());
  private readonly requestedPage = signal(1);
  protected readonly matching = computed(() => {
    const result = this.discounts.state();
    if (result.status !== 'loaded') return [];
    const { search, type, target, status } = this.filters();
    const name = search.trim().toLowerCase();
    const now = this.now();
    return result.value
      .filter(
        (item) =>
          (!name || item.name.toLowerCase().includes(name)) &&
          (type === null || type === item.type) &&
          (target === null || target === discountTarget(item)),
      )
      .map((item) => ({ item, status: promotionStatus(item, now) }))
      .filter((row) => status === null || status === row.status);
  });
  protected readonly totalPages = computed(() =>
    Math.max(1, Math.ceil(this.matching().length / pageSize)),
  );
  protected readonly currentPage = computed(() =>
    Math.min(this.requestedPage(), this.totalPages()),
  );
  protected readonly rows = computed(() => {
    const offset = (this.currentPage() - 1) * pageSize;
    return this.matching().slice(offset, offset + pageSize);
  });

  protected apply(): void {
    this.filters.set(this.form.getRawValue());
    this.requestedPage.set(1);
  }

  protected clear(): void {
    this.form.reset(defaultFilters);
    this.apply();
  }

  protected changePage(amount: number): void {
    this.requestedPage.set(this.currentPage() + amount);
  }
}
