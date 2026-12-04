import { Component, input } from '@angular/core';
import {
  OrderStatus,
  PaymentStatus,
  orderStatusLabels,
  paymentStatusLabels,
} from '../../orders/order.models';

@Component({
  selector: 'app-staff-order-status',
  template: `
    <span
      class="badge"
      [attr.data-state]="labels[status()]"
      [attr.aria-label]="'Order status: ' + (labels[status()] ?? 'Unknown')"
    >
      {{ labels[status()] ?? 'Unknown order status' }}
    </span>
    <span
      class="badge"
      [attr.data-state]="payments[payment()]"
      [attr.aria-label]="'Payment status: ' + (payments[payment()] ?? 'Unknown')"
    >
      {{
        payment() === pending
          ? 'Pending payment'
          : (payments[payment()] ?? 'Unknown payment status')
      }}
    </span>
  `,
  styles: `
    :host {
      display: flex;
      flex-wrap: wrap;
      gap: var(--space-1);
    }
    .badge {
      padding: var(--space-1) var(--space-2);
      border-radius: var(--radius-control);
      background: var(--color-surface-muted);
      font-size: var(--font-size-small);
      font-weight: 650;
    }
    [data-state='Pending'] {
      color: var(--color-warning);
    }
    [data-state='Confirmed'],
    [data-state='Processing'],
    [data-state='Shipped'] {
      background: var(--color-accent-surface);
      color: var(--color-link);
    }
    [data-state='Delivered'],
    [data-state='Paid'] {
      color: var(--color-success);
    }
    [data-state='Failed'],
    [data-state='Cancelled'] {
      color: var(--color-error);
    }
  `,
})
export class StaffOrderStatus {
  readonly status = input.required<OrderStatus>();
  readonly payment = input.required<PaymentStatus>();
  protected readonly labels = orderStatusLabels;
  protected readonly payments = paymentStatusLabels;
  protected readonly pending = PaymentStatus.Pending;
}
