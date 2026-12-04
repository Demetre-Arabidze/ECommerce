import { Component, DestroyRef, computed, inject, linkedSignal, viewChild } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { CanDeactivateFn, Router, RouterLink } from '@angular/router';
import { LucideBanknote, LucideLockKeyhole } from '@lucide/angular';
import { filter, finalize, take, takeUntil } from 'rxjs';
import { SessionUser } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { customerUser } from '../../core/auth/customer-resource';
import { ApiError, normalizeHttpError } from '../../core/http/api-error';
import { ContentState } from '../../shared/ui/content-state/content-state';
import { PageHeading } from '../../shared/ui/page-heading/page-heading';
import { GelPrice } from '../catalog/components/product-price';
import { OrderPlacement, PaymentMethod } from '../orders/order.models';
import { OrdersApi } from '../orders/orders-api';
import { CartStore } from '../shopping/cart/cart-store';
import { CartDto } from '../shopping/cart/cart.models';
import { ShippingAddresses } from './shipping-addresses';

interface CheckoutIssue {
  readonly error: ApiError;
  readonly uncertain: boolean;
  readonly previousTotal: number;
}

@Component({
  selector: 'app-checkout-page',
  imports: [
    ContentState,
    GelPrice,
    LucideBanknote,
    LucideLockKeyhole,
    PageHeading,
    RouterLink,
    ShippingAddresses,
  ],
  templateUrl: './checkout-page.html',
  styleUrl: './checkout-page.scss',
})
export class CheckoutPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly orders = inject(OrdersApi);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly customer = customerUser();
  private readonly customer$ = toObservable(this.customer);
  protected readonly cart = inject(CartStore);
  private readonly shipping = viewChild(ShippingAddresses);
  readonly placing = linkedSignal({ source: this.customer, computation: () => false });
  protected readonly issue = linkedSignal<SessionUser | null, CheckoutIssue | null>({
    source: this.customer,
    computation: () => null,
  });
  protected readonly confirmedCart = linkedSignal<CartDto | null, CartDto | null>({
    source: this.cart.cart,
    computation: () => null,
  });
  protected readonly canPlace = computed(() => {
    const cart = this.cart.cart();
    const issue = this.issue();
    return (
      !!this.customer() &&
      !!cart?.canCheckout &&
      cart.items.length > 0 &&
      !this.cart.busy() &&
      !this.placing() &&
      !!this.shipping()?.selected() &&
      !issue?.uncertain &&
      (issue?.error.status !== 409 || this.confirmedCart() === cart)
    );
  });

  constructor() {
    if (this.cart.state().mutation?.status === 'pending') {
      toObservable(this.cart.busy)
        .pipe(
          filter((busy) => !busy),
          take(1),
          takeUntilDestroyed(),
        )
        .subscribe(() => this.cart.refresh());
    } else {
      this.cart.refresh();
    }
  }

  protected placeOrder(reviewed: CartDto): void {
    const owner = this.customer();
    const address = this.shipping()?.selected();
    const cart = this.cart.cart();
    if (
      !owner ||
      !address ||
      cart !== reviewed ||
      !this.canPlace() ||
      this.auth.activeSession()?.user !== owner
    )
      return;

    this.placing.set(true);
    this.issue.set(null);
    this.confirmedCart.set(null);
    this.cart
      .submitCheckout(cart, () =>
        this.orders.create({
          addressId: address.id,
          paymentMethod: PaymentMethod.CashOnDelivery,
          expectedTotalAmount: cart.totalPrice,
        }),
      )
      .pipe(
        takeUntilDestroyed(this.destroyRef),
        takeUntil(this.customer$.pipe(filter(() => this.customer() !== owner))),
        finalize(() => {
          if (this.customer() === owner) this.placing.set(false);
        }),
      )
      .subscribe({
        next: (order) => {
          if (this.customer() !== owner) return;
          this.placing.set(false);
          void this.router.navigate(['/orders', order.id, 'confirmation'], {
            info: { owner, order } satisfies OrderPlacement,
            replaceUrl: true,
          });
        },
        error: (failure: unknown) => {
          if (this.customer() !== owner) return;
          const error = normalizeHttpError(failure);
          const status = error.status;
          const uncertain =
            status === null ||
            status === 0 ||
            status === 408 ||
            status >= 500 ||
            (status >= 200 && status < 300);
          this.issue.set({ error, uncertain, previousTotal: cart.totalPrice });
          if (status === 404) this.shipping()?.invalidate();
        },
      });
  }
}

export const checkoutSubmissionGuard: CanDeactivateFn<CheckoutPage> = (page) => !page.placing();
