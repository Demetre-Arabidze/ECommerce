import { Component, input } from '@angular/core';
import { OrderStatus, orderStatusLabels } from './order.models';

@Component({
  selector: 'app-order-progress',
  template: `
    @if (status() === cancelled) {
      <p class="cancelled">This order was cancelled.</p>
    } @else if (status() >= steps[0] && status() <= steps[4]) {
      <ol class="progress" aria-label="Order progress">
        @for (step of steps; track step) {
          <li
            [class.reached]="step <= status()"
            [attr.aria-current]="step === status() ? 'step' : null"
          >
            {{ labels[step] }}
          </li>
        }
      </ol>
    }
  `,
  styleUrl: './order-progress.scss',
})
export class OrderProgress {
  readonly status = input.required<OrderStatus>();
  protected readonly cancelled = OrderStatus.Cancelled;
  protected readonly labels = orderStatusLabels;
  protected readonly steps = [
    OrderStatus.Pending,
    OrderStatus.Confirmed,
    OrderStatus.Processing,
    OrderStatus.Shipped,
    OrderStatus.Delivered,
  ] as const;
}
