import { DecimalPipe } from '@angular/common';
import { Component, computed, input } from '@angular/core';
import { LucideStar } from '@lucide/angular';
import { ProductRatingSummaryDto } from './review.models';

@Component({
  selector: 'app-rating-summary',
  imports: [DecimalPipe, LucideStar],
  template: `
    @let rating = summary();
    @if (rating.totalReviews > 0) {
      <div class="average">
        <svg lucideStar aria-hidden="true"></svg>
        <strong>{{ rating.averageRating | number: '1.1-1' }}</strong>
        <span>out of 5</span>
      </div>
      <p class="review-total">
        {{ rating.totalReviews }} {{ rating.totalReviews === 1 ? 'review' : 'reviews' }}
      </p>
      <ul aria-label="Rating distribution">
        @for (row of distribution(); track row.stars) {
          <li>
            <span
              >{{ row.stars }} <span class="visually-hidden">stars</span
              ><svg lucideStar aria-hidden="true"></svg
            ></span>
            <span class="bar" aria-hidden="true">
              <span class="fill" [style.width.%]="(row.count / rating.totalReviews) * 100"></span>
            </span>
            <span class="count">{{ row.count }}</span>
          </li>
        }
      </ul>
    } @else {
      <p class="empty">No reviews yet</p>
    }
  `,
  styleUrl: './rating-summary.scss',
})
export class RatingSummary {
  readonly summary = input.required<ProductRatingSummaryDto>();
  protected readonly distribution = computed(() => {
    const summary = this.summary();
    return [
      { stars: 5, count: summary.fiveStarCount },
      { stars: 4, count: summary.fourStarCount },
      { stars: 3, count: summary.threeStarCount },
      { stars: 2, count: summary.twoStarCount },
      { stars: 1, count: summary.oneStarCount },
    ];
  });
}
