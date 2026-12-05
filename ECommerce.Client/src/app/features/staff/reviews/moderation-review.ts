import { DatePipe } from '@angular/common';
import { Component, input, output } from '@angular/core';
import { LucideBadgeCheck, LucideEye, LucideEyeOff, LucideTrash2 } from '@lucide/angular';
import { ManageProductReviewDto } from '../../catalog/reviews/review.models';
import { ReviewStars } from '../../catalog/reviews/review-stars';

export type ModerationAction = 'hide' | 'restore' | 'delete';

@Component({
  selector: 'app-moderation-review',
  imports: [DatePipe, LucideBadgeCheck, LucideEye, LucideEyeOff, LucideTrash2, ReviewStars],
  templateUrl: './moderation-review.html',
  styleUrl: './moderation-review.scss',
})
export class ModerationReview {
  readonly review = input.required<ManageProductReviewDto>();
  readonly disabled = input(false);
  readonly canDelete = input(false);
  readonly requested = output<{ kind: ModerationAction; trigger: HTMLButtonElement }>();

  protected utc(value: string): string {
    // Review dates are stored as UTC and may be serialized without an offset.
    return /(?:z|[+-]\d{2}:\d{2})$/i.test(value) ? value : value + 'Z';
  }
}
