import { DatePipe } from '@angular/common';
import {
  Component,
  ElementRef,
  computed,
  effect,
  inject,
  linkedSignal,
  viewChild,
} from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { finalize, map, of } from 'rxjs';
import { customerResource, customerUser } from '../../core/auth/customer-resource';
import { normalizeHttpError } from '../../core/http/api-error';
import { ContentState } from '../../shared/ui/content-state/content-state';
import { PageHeading } from '../../shared/ui/page-heading/page-heading';
import { AddressText } from '../addresses/address-text';
import { GelPrice } from '../catalog/components/product-price';
import {
  OrderDto,
  OrderPlacement,
  OrderStatus,
  PaymentStatus,
  orderDateTime,
  orderStatusLabels,
  paymentMethodLabels,
  paymentStatusLabels,
} from './order.models';
import { OrdersApi } from './orders-api';

function parseOrderId(value: string | null): number | null {
  const id = Number(value);
  return value && /^\d+$/.test(value) && id > 0 && id <= 2_147_483_647 ? id : null;
}

@Component({
  selector: 'app-order-detail-page',
  imports: [AddressText, ContentState, DatePipe, GelPrice, PageHeading, RouterLink],
  templateUrl: './order-detail-page.html',
  styleUrl: './order-detail-page.scss',
})
export class OrderDetailPage {
  private readonly route = inject(ActivatedRoute);
  private readonly api = inject(OrdersApi);
  private readonly user = customerUser();
  protected readonly id = toSignal(
    this.route.paramMap.pipe(map((params) => parseOrderId(params.get('id')))),
    {
      initialValue: parseOrderId(this.route.snapshot.paramMap.get('id')),
    },
  );
  protected readonly confirmation = this.route.snapshot.data['confirmation'] === true;
  private placement = this.confirmation
    ? (inject(Router).currentNavigation()?.extras.info as OrderPlacement | undefined)
    : undefined;
  protected readonly resource = customerResource(this.id, (id, owner) => {
    const placed = this.placement;
    this.placement = undefined;
    return placed?.owner === owner && placed.order.id === id
      ? of(placed.order)
      : this.api.getMine(id);
  });
  private readonly identity = computed(() => ({ owner: this.user(), id: this.id() }));
  protected readonly notice = linkedSignal<
    ReturnType<typeof this.identity>,
    { error: boolean; message: string } | null
  >({
    source: this.identity,
    computation: () => null,
  });
  protected readonly confirming = linkedSignal({
    source: this.resource.scope,
    computation: () => false,
  });
  protected readonly cancelling = linkedSignal({
    source: this.resource.scope,
    computation: () => false,
  });
  private readonly cancelTrigger = viewChild<ElementRef<HTMLButtonElement>>('cancelTrigger');
  private readonly keepOrder = viewChild<ElementRef<HTMLButtonElement>>('keepOrder');
  protected readonly status = orderStatusLabels;
  protected readonly payment = paymentStatusLabels;
  protected readonly method = paymentMethodLabels;
  protected readonly dateTime = orderDateTime;
  protected readonly orderStatus = OrderStatus;
  protected readonly steps = [
    OrderStatus.Pending,
    OrderStatus.Confirmed,
    OrderStatus.Processing,
    OrderStatus.Shipped,
    OrderStatus.Delivered,
  ] as const;

  constructor() {
    effect(() => this.keepOrder()?.nativeElement.focus());
  }

  protected keepExistingOrder(): void {
    this.confirming.set(false);
    this.cancelTrigger()?.nativeElement.focus();
  }

  protected canCancel(order: OrderDto): boolean {
    return (
      !this.confirmation &&
      (order.status === OrderStatus.Pending || order.status === OrderStatus.Confirmed) &&
      order.paymentStatus !== PaymentStatus.Paid &&
      order.paymentStatus !== PaymentStatus.Refunded
    );
  }

  protected cancelOrder(): void {
    const scope = this.resource.scope();
    const state = this.resource.state();
    if (
      !scope ||
      state.status !== 'loaded' ||
      !this.canCancel(state.value) ||
      !this.confirming() ||
      this.cancelling()
    )
      return;
    this.cancelling.set(true);
    this.notice.set(null);
    this.resource
      .whileCurrent(scope, this.api.cancelMine(scope.key))
      .pipe(
        finalize(() => {
          if (this.resource.scope() === scope) this.cancelling.set(false);
        }),
      )
      .subscribe({
        next: (order) => {
          this.resource.replace(scope, order);
          this.confirming.set(false);
          this.notice.set({ error: false, message: 'Order cancelled.' });
        },
        error: (failure: unknown) => {
          if (this.resource.scope() !== scope) return;
          const error = normalizeHttpError(failure);
          this.confirming.set(false);
          const uncertain = error.status === 0 || error.status === null || error.status >= 500;
          const message = uncertain
            ? 'The cancellation could not be confirmed. ' + error.message
            : error.message;
          this.notice.set({ error: true, message });
          if (uncertain || error.status === 409 || error.status === 404) this.resource.refresh();
        },
      });
  }
}
