import { Component, input } from '@angular/core';

@Component({
  selector: 'app-stock-status',
  template: `
    @if (stock() === 0) {
      <span class="out">Out of stock</span>
    } @else if (isLowStock() ?? stock() <= minimumStock()) {
      <span class="low">Low stock</span>
    } @else {
      <span class="healthy">Healthy stock</span>
    }
  `,
  styles: `
    span {
      display: inline-flex;
      padding: var(--space-1) var(--space-2);
      border-radius: var(--radius-control);
      background: var(--color-surface-muted);
      font-weight: 650;
      font-size: var(--font-size-small);
    }
    .out {
      color: var(--color-error);
    }
    .low {
      color: var(--color-warning);
    }
    .healthy {
      color: var(--color-success);
    }
  `,
})
export class StockStatus {
  readonly stock = input.required<number>();
  readonly minimumStock = input.required<number>();
  readonly isLowStock = input<boolean>();
}
