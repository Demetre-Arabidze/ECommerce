import { Component, input } from '@angular/core';
import { PromotionStatus, promotionLabels } from './discount.models';

@Component({
  selector: 'app-promotion-badge',
  template: `<span [attr.data-status]="status()">{{ labels[status()] }}</span>`,
  styles: `
    span {
      display: inline-flex;
      padding: var(--space-1) var(--space-2);
      border-radius: var(--radius-control);
      background: var(--color-surface-muted);
      font-size: var(--font-size-small);
      font-weight: 650;
    }
    [data-status='active'] {
      color: var(--color-success);
    }
    [data-status='scheduled'] {
      color: var(--color-link);
      background: var(--color-accent-surface);
    }
    [data-status='expired'] {
      color: var(--color-warning);
    }
    [data-status='disabled'] {
      color: var(--color-muted);
    }
  `,
})
export class PromotionBadge {
  readonly status = input.required<PromotionStatus>();
  protected readonly labels = promotionLabels;
}
