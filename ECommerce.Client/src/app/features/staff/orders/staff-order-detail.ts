import { DatePipe, DecimalPipe } from '@angular/common';
import {
  Component,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  inject,
  linkedSignal,
  viewChild,
} from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { LucideArrowRight, LucideRefreshCw } from '@lucide/angular';
import { ContentState } from '../../../shared/ui/content-state/content-state';
import { PageHeading } from '../../../shared/ui/page-heading/page-heading';
import { AddressText } from '../../addresses/address-text';
import { positiveInt } from '../../catalog/catalog-query';
import { GelPrice } from '../../catalog/components/product-price';
import { OrderProgress } from '../../orders/order-progress';
import {
  OrderDto,
  OrderStatus,
  PaymentMethod,
  PaymentStatus,
  orderDateTime,
  paymentMethodLabels,
} from '../../orders/order.models';
import { StaffFeedback } from '../staff-feedback';
import { staffResource, staffUser, staffWrite } from '../staff-resource';
import { OrderActionDialog } from './order-action-dialog';
import {
  OrderAction,
  canCancelOrder,
  nextOrderStep,
  requiresPaymentConfirmation,
} from './order-fulfillment';
import { StaffOrderStatus } from './staff-order-status';
import { StaffOrdersApi } from './staff-orders-api';

@Component({
  selector: 'app-staff-order-detail',
  imports: [
    AddressText,
    ContentState,
    DatePipe,
    DecimalPipe,
    GelPrice,
    LucideArrowRight,
    LucideRefreshCw,
    OrderActionDialog,
    OrderProgress,
    PageHeading,
    RouterLink,
    StaffFeedback,
    StaffOrderStatus,
  ],
  templateUrl: './staff-order-detail.html',
  styleUrl: './staff-order-detail.scss',
})
export class StaffOrderDetail {
  private readonly route = inject(ActivatedRoute);
  private readonly injector = inject(Injector);
  private readonly api = inject(StaffOrdersApi);
  private readonly user = staffUser();
  private readonly params = toSignal(this.route.paramMap, { requireSync: true });
  protected readonly id = computed(() => positiveInt(this.params().get('id')) ?? null);
  private readonly identity = computed(() => {
    const owner = this.user();
    const id = this.id();
    return owner && id !== null ? { owner, id } : null;
  });
  protected readonly order = staffResource(this.id, (id) => this.api.get(id));
  protected readonly write = staffWrite(this.identity);
  protected readonly selection = linkedSignal({
    source: this.order.scope,
    computation: (): { order: OrderDto; action: OrderAction; trigger: HTMLButtonElement } | null =>
      null,
  });
  protected readonly review = linkedSignal({
    source: this.identity,
    computation: (): string | null => null,
  });
  protected readonly next = nextOrderStep;
  protected readonly canCancel = canCancelOrder;
  protected readonly status = OrderStatus;
  protected readonly payment = PaymentStatus;
  protected readonly cash = PaymentMethod.CashOnDelivery;
  protected readonly methods = paymentMethodLabels;
  protected readonly dateTime = orderDateTime;
  private readonly heading = viewChild<ElementRef<HTMLElement>>('heading');

  protected open(action: OrderAction, trigger: HTMLButtonElement): void {
    const state = this.order.state();
    if (
      state.status !== 'loaded' ||
      this.blocked() ||
      this.selection() ||
      !this.allowed(state.value, action)
    )
      return;
    this.selection.set({ order: state.value, action, trigger });
  }

  protected dismiss(): void {
    const trigger = this.selection()?.trigger;
    this.selection.set(null);
    if (trigger) afterNextRender(() => trigger.focus(), { injector: this.injector });
  }

  protected refresh(): void {
    if (this.write.busy()) return;
    this.selection.set(null);
    this.order.refresh();
  }

  protected acknowledge(): void {
    if (this.order.state().status !== 'loaded' || this.write.busy()) return;
    this.review.set(null);
    this.write.reset();
    this.focusHeading();
  }

  protected blocked(): boolean {
    return this.write.blocked() || this.review() !== null;
  }

  protected submit(paymentReceived: boolean): void {
    const pending = this.selection();
    const scope = this.order.scope();
    const state = this.order.state();
    if (
      !pending ||
      !scope ||
      this.blocked() ||
      state.status !== 'loaded' ||
      state.value !== pending.order ||
      !this.allowed(state.value, pending.action)
    )
      return;
    const { action } = pending;
    const requiresPayment = requiresPaymentConfirmation(state.value, action);
    if (requiresPayment && !paymentReceived) return;

    this.selection.set(null);
    const request =
      action.kind === 'cancel'
        ? this.api.cancel(scope.key)
        : this.api.updateStatus(scope.key, {
            status: action.transition.status,
            ...(requiresPayment ? { paymentReceived: true } : {}),
          });
    this.write.run(
      request,
      action.kind === 'cancel' ? 'Order cancelled.' : 'Order status updated.',
      (result) => {
        this.order.replace(scope, result);
        this.focusHeading();
      },
      ({ error, uncertain }) => {
        if (uncertain || error.status === 409 || error.status === 400 || error.status === 404) {
          this.review.set(
            uncertain
              ? 'The operation may have succeeded. Review the refreshed order before starting another action.'
              : 'The server rejected the action. Review the latest order before choosing what to do next.',
          );
          this.order.refresh();
        }
      },
    );
  }

  private allowed(order: OrderDto, action: OrderAction): boolean {
    return action.kind === 'cancel'
      ? canCancelOrder(order)
      : nextOrderStep(order)?.status === action.transition.status;
  }

  private focusHeading(): void {
    afterNextRender(() => this.heading()?.nativeElement.focus(), { injector: this.injector });
  }
}
