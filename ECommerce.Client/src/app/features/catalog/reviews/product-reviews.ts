import { DatePipe } from '@angular/common';
import { Component, effect, inject, input, output } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { LucideBadgeCheck } from '@lucide/angular';
import {
  BehaviorSubject,
  Subject,
  combineLatest,
  distinctUntilChanged,
  startWith,
  switchMap,
} from 'rxjs';
import { ContentState } from '../../../shared/ui/content-state/content-state';
import { catalogResult } from '../catalog-result';
import { CustomerReviewPanel } from './customer-review-panel';
import { RatingSummary } from './rating-summary';
import { ProductRatingSummaryDto } from './review.models';
import { ReviewStars } from './review-stars';
import { ReviewsApi } from './reviews-api';

@Component({
  selector: 'app-product-reviews',
  imports: [
    ContentState,
    CustomerReviewPanel,
    DatePipe,
    LucideBadgeCheck,
    RatingSummary,
    ReviewStars,
  ],
  templateUrl: './product-reviews.html',
  styleUrl: './product-reviews.scss',
})
export class ProductReviews {
  readonly productId = input.required<number>();
  readonly ratingChange = output<ProductRatingSummaryDto>();

  private readonly api = inject(ReviewsApi);
  private readonly productChanges = toObservable(this.productId).pipe(distinctUntilChanged());
  private readonly pageRequests = new BehaviorSubject(1);
  private readonly summaryRetries = new Subject<void>();

  protected readonly reviews = toSignal(
    combineLatest([this.productChanges, this.pageRequests]).pipe(
      switchMap(([id, page]) => catalogResult(this.api.list(id, page))),
    ),
    { initialValue: { status: 'loading' } },
  );
  protected readonly summary = toSignal(
    combineLatest([this.productChanges, this.summaryRetries.pipe(startWith(undefined))]).pipe(
      switchMap(([id]) => catalogResult(this.api.summary(id))),
    ),
    { initialValue: { status: 'loading' } },
  );

  constructor() {
    effect(() => {
      const state = this.summary();
      if (state.status === 'loaded') {
        this.ratingChange.emit(state.value);
      }
    });
  }

  protected goToPage(page: number): void {
    const state = this.reviews();
    if (state.status === 'loaded' && page >= 1 && page <= state.value.totalPages) {
      this.pageRequests.next(page);
    }
  }

  protected retryList(): void {
    this.pageRequests.next(this.pageRequests.value);
  }

  protected retrySummary(): void {
    this.summaryRetries.next();
  }

  protected refreshAfterMutation(): void {
    this.pageRequests.next(1);
    this.retrySummary();
  }
}
