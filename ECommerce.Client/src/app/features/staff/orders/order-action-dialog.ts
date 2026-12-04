import {
  Component,
  ElementRef,
  afterNextRender,
  computed,
  input,
  output,
  viewChild,
} from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { GelPrice } from '../../catalog/components/product-price';
import {
  OrderDto,
  OrderStatus,
  PaymentStatus,
  orderStatusLabels,
  paymentStatusLabels,
} from '../../orders/order.models';
import { OrderAction, requiresPaymentConfirmation } from './order-fulfillment';

@Component({
  selector: 'app-order-action-dialog',
  imports: [GelPrice, ReactiveFormsModule],
  templateUrl: './order-action-dialog.html',
  styleUrl: './order-action-dialog.scss',
})
export class OrderActionDialog {
  readonly order = input.required<OrderDto>();
  readonly action = input.required<OrderAction>();
  readonly confirmed = output<boolean>();
  readonly dismissed = output<void>();
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private readonly back = viewChild.required<ElementRef<HTMLButtonElement>>('back');
  protected readonly paymentReceived = new FormControl(false, {
    nonNullable: true,
    validators: Validators.requiredTrue,
  });
  protected readonly requiresPayment = computed(() =>
    requiresPaymentConfirmation(this.order(), this.action()),
  );
  protected readonly alreadyPaid = computed(
    () => this.order().paymentStatus === PaymentStatus.Paid,
  );
  protected readonly statusLabels = orderStatusLabels;
  protected readonly paymentLabels = paymentStatusLabels;
  protected readonly delivered = OrderStatus.Delivered;

  constructor() {
    afterNextRender(() => {
      this.dialog().nativeElement.showModal();
      this.back().nativeElement.focus();
    });
  }

  protected dismiss(event?: Event): void {
    event?.preventDefault();
    this.dialog().nativeElement.close();
    this.dismissed.emit();
  }

  protected confirm(): void {
    if (this.requiresPayment() && this.paymentReceived.invalid) return;
    this.dialog().nativeElement.close();
    this.confirmed.emit(this.requiresPayment() && this.paymentReceived.value);
  }
}
