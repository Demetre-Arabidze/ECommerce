import { Component, DOCUMENT, DestroyRef, computed, effect, inject, linkedSignal, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { CanDeactivateFn, Router, RouterLink } from '@angular/router';
import { LucideBanknote, LucideLockKeyhole } from '@lucide/angular';
import { filter, finalize, take, takeUntil } from 'rxjs';
import { environment } from '../../../environments/environment';
import { SessionUser } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { customerUser } from '../../core/auth/customer-resource';
import { ApiError, normalizeHttpError } from '../../core/http/api-error';
import { ContentState } from '../../shared/ui/content-state/content-state';
import { PageHeading } from '../../shared/ui/page-heading/page-heading';
import { GelPrice } from '../catalog/components/product-price';
import { CheckoutPreview, CreateOrderDto, OrderPlacement, PaymentMethod } from '../orders/order.models';
import { OrdersApi } from '../orders/orders-api';
import { CartStore } from '../shopping/cart/cart-store';
import { CartDto } from '../shopping/cart/cart.models';
import { ShippingAddresses } from './shipping-addresses';

interface PreviewSelection {
  readonly owner: SessionUser;
  readonly cart: CartDto;
  readonly addressId: number;
}

@Component({
  selector: 'app-checkout-page',
  imports: [
    ContentState, GelPrice, LucideBanknote, LucideLockKeyhole, PageHeading, RouterLink, ShippingAddresses,
  ],
  templateUrl: './checkout-page.html',
  styleUrl: './checkout-page.scss',
})
export class CheckoutPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly orders = inject(OrdersApi);
  private readonly destroyRef = inject(DestroyRef);
  private readonly window = inject(DOCUMENT).defaultView;
  protected readonly customer = customerUser();
  private readonly customer$ = toObservable(this.customer);
  protected readonly cart = inject(CartStore);
  private readonly shipping = viewChild(ShippingAddresses);
  private readonly revision = signal(0);
  private readonly result = signal<{ selection: PreviewSelection; value?: CheckoutPreview; error?: ApiError } | null>(null);
  protected readonly attempt = linkedSignal({
    source: this.customer,
    computation: (owner) => owner ? this.restore(owner.userId) : null,
  });
  readonly placing = linkedSignal({ source: this.customer, computation: () => false });
  protected readonly issue = linkedSignal<SessionUser | null, ApiError | null>({
    source: this.customer,
    computation: () => null,
  });
  protected readonly needsReview = linkedSignal({ source: this.customer, computation: () => false });
  private readonly accepted = signal<string | null>(null);

  private readonly selection = computed<PreviewSelection | null>(() => {
    this.revision();
    const owner = this.customer();
    const cart = this.cart.cart();
    const address = this.shipping()?.selected();
    return owner && cart?.canCheckout && cart.items.length && address && !this.attempt() && !this.cart.busy()
      ? { owner, cart, addressId: address.id }
      : null;
  });
  protected readonly preview = computed(() => {
    const result = this.result();
    return result?.selection === this.selection() ? result.value ?? null : null;
  });
  protected readonly previewError = computed(() => {
    const result = this.result();
    return result?.selection === this.selection() ? result.error ?? null : null;
  });
  protected readonly previewLoading = computed(() => !!this.selection() && this.result()?.selection !== this.selection());
  protected readonly canPlace = computed(() => {
    const preview = this.preview();
    return !!preview && !this.attempt() && !this.placing()
      && (!this.needsReview() || this.accepted() === preview.confirmationToken);
  });

  constructor() {
    if (this.cart.state().mutation?.status === 'pending') {
      toObservable(this.cart.busy).pipe(filter((busy) => !busy), take(1), takeUntilDestroyed())
        .subscribe(() => this.cart.refresh());
    } else {
      this.cart.refresh();
    }
    effect((onCleanup) => {
      const selection = this.selection();
      if (!selection) return;
      const sub = this.orders.preview(selection.addressId, PaymentMethod.CashOnDelivery).subscribe({
        next: (value) => {
          if (this.selection() === selection) this.result.set({ selection, value });
        },
        error: (error: unknown) => {
          if (this.selection() === selection) this.result.set({ selection, error: normalizeHttpError(error) });
        },
      });
      onCleanup(() => sub.unsubscribe());
    });
  }

  protected refreshPreview(): void {
    this.revision.update((value) => value + 1);
  }

  protected confirmReview(preview: CheckoutPreview): void {
    if (preview === this.preview()) this.accepted.set(preview.confirmationToken);
  }

  protected placeOrder(preview: CheckoutPreview): void {
    const selection = this.selection();
    if (!selection || preview !== this.preview() || !this.canPlace()) return;

    const request: CreateOrderDto = {
      idempotencyKey: crypto.randomUUID(),
      confirmationToken: preview.confirmationToken,
      addressId: preview.purchase.addressId,
      paymentMethod: preview.purchase.paymentMethod,
      expectedTotalAmount: preview.purchase.totalAmount,
    };
    this.submit(selection.owner, request, selection.cart);
  }

  protected recover(): void {
    const owner = this.customer();
    const request = this.attempt();
    if (owner && request) this.submit(owner, request, null);
  }

  private submit(owner: SessionUser, request: CreateOrderDto, cart: CartDto | null): void {
    if (this.placing() || this.cart.busy() || this.auth.activeSession()?.user !== owner) return;
    this.placing.set(true);
    this.issue.set(null);
    this.persist(owner.userId, request);
    this.attempt.set(request);

    this.cart.submitCheckout(cart, () => this.orders.create(request)).pipe(
      takeUntilDestroyed(this.destroyRef),
      takeUntil(this.customer$.pipe(filter(() => this.customer() !== owner))),
      finalize(() => {
        if (this.customer() === owner) this.placing.set(false);
      }),
    ).subscribe({
      next: (order) => {
        if (this.customer() !== owner) return;
        if (!order || !Number.isSafeInteger(order.id) || order.id <= 0 || order.userId !== owner.userId) {
          this.issue.set({ status: null, message: 'The API did not return a valid order confirmation.', fieldErrors: {} });
          return;
        }
        this.persist(owner.userId, null);
        this.attempt.set(null);
        this.placing.set(false);
        void this.router.navigate(['/orders', order.id, 'confirmation'], {
          info: { owner, order } satisfies OrderPlacement,
          replaceUrl: true,
        });
      },
      error: (failure: unknown) => {
        if (this.customer() !== owner) return;
        const error = normalizeHttpError(failure);
        this.issue.set(error);
        if (
          error.status === 400 || error.status === 404 ||
          (error.status === 409 && error.code !== 'checkout_in_progress'
            && error.code !== 'checkout_contention' && error.code !== 'checkout_key_conflict')
        ) {
          this.persist(owner.userId, null);
          this.attempt.set(null);
          this.needsReview.set(true);
          this.accepted.set(null);
          this.refreshPreview();
          if (error.status === 404) this.shipping()?.invalidate();
        }
      },
    });
  }

  private restore(userId: number): CreateOrderDto | null {
    try {
      const saved = this.window?.sessionStorage.getItem(this.storageKey(userId));
      if (!saved) return null;
      const request = JSON.parse(saved) as Partial<CreateOrderDto>;
      if (
        typeof request.idempotencyKey !== 'string' ||
        !/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i.test(request.idempotencyKey) ||
        typeof request.confirmationToken !== 'string' ||
        !/^v1\.[\w-]{96}$/.test(request.confirmationToken) ||
        typeof request.addressId !== 'number' || !Number.isInteger(request.addressId) || request.addressId <= 0 ||
        request.paymentMethod !== PaymentMethod.CashOnDelivery ||
        typeof request.expectedTotalAmount !== 'number' ||
        !Number.isFinite(request.expectedTotalAmount) || request.expectedTotalAmount < 0
      ) return null;
      return {
        idempotencyKey: request.idempotencyKey,
        confirmationToken: request.confirmationToken,
        addressId: request.addressId,
        paymentMethod: request.paymentMethod,
        expectedTotalAmount: request.expectedTotalAmount,
      };
    } catch {
      return null;
    }
  }

  private persist(userId: number, request: CreateOrderDto | null): void {
    try {
      const storage = this.window?.sessionStorage;
      if (request) storage?.setItem(this.storageKey(userId), JSON.stringify(request));
      else storage?.removeItem(this.storageKey(userId));
    } catch {
      // Recovery remains available on this page if the browser blocks storage.
    }
  }

  private storageKey(userId: number): string {
    return 'nexora.checkout.' + environment.apiBaseUrl + '.' + userId;
  }
}

export const checkoutSubmissionGuard: CanDeactivateFn<CheckoutPage> = (page) => !page.placing();
