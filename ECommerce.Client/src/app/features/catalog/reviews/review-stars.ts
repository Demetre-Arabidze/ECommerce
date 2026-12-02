import { Component, input } from '@angular/core';
import { LucideStar } from '@lucide/angular';

@Component({
  selector: 'app-review-stars',
  imports: [LucideStar],
  template: `
    <span class="stars" role="img" [attr.aria-label]="rating() + ' out of 5 stars'">
      @for (star of stars; track star) {
        <svg lucideStar [style.fill]="star <= rating() ? 'currentColor' : null" aria-hidden="true"></svg>
      }
    </span>
  `,
  styles: `
    .stars {
      display: inline-flex;
      align-items: center;
      gap: var(--space-1);
      color: var(--color-warning);
    }

    svg {
      width: 1rem;
      height: 1rem;
    }
  `,
})
export class ReviewStars {
  readonly rating = input.required<number>();
  protected readonly stars = [1, 2, 3, 4, 5] as const;
}
