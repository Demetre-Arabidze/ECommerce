import { Injectable, computed, inject, signal } from '@angular/core';
import { EMPTY, Observable, defer, finalize, tap } from 'rxjs';
import { SessionUser } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { createShoppingState } from '../shopping-state';
import { CartApi } from './cart-api';
import { cartQuantityLimits, validCartQuantity } from './cart-quantity';
import { CartDto, CartItemDto } from './cart.models';

@Injectable({ providedIn: 'root' })
export class CartStore {
  private readonly api = inject(CartApi);
  private readonly auth = inject(AuthService);
  private readonly resource = createShoppingState(() => this.api.get());
  private readonly checkout = signal<{ owner: SessionUser } | null>(null);
  private readonly checkingOut = computed(() => this.checkout()?.owner === this.auth.user());
  readonly state = this.resource.state;
  readonly busy = computed(() => this.resource.busy() || this.checkingOut());
  readonly cart = computed(() => this.state().data);
  readonly items = computed(() => this.cart()?.items ?? []);
  readonly totalQuantity = computed(() => this.cart()?.totalItems ?? null);
  readonly subtotal = computed(() => this.cart()?.subtotal ?? null);
  readonly discountAmount = computed(() => this.cart()?.discountAmount ?? null);
  readonly total = computed(() => this.cart()?.totalPrice ?? null);
  readonly canCheckout = computed(() => this.cart()?.canCheckout ?? false);

  refresh(): void {
    if (!this.checkingOut()) this.resource.refresh();
  }

  submitCheckout<T>(reviewed: CartDto | null, request: () => Observable<T>): Observable<T> {
    return defer(() => {
      const owner = this.auth.activeSession()?.user;
      if (
        !owner ||
        !this.auth.hasCustomerAccess() ||
        this.busy() ||
        (reviewed !== null &&
          (this.cart() !== reviewed || !reviewed.canCheckout || !reviewed.items.length))
      )
        return EMPTY;

      const lock = { owner };
      this.checkout.set(lock);
      const reconcile = () => {
        if (this.auth.activeSession()?.user === owner) this.resource.refresh();
      };
      return defer(request).pipe(
        tap({ next: reconcile, error: reconcile }),
        finalize(() => {
          if (this.checkout() === lock) this.checkout.set(null);
        }),
      );
    });
  }

  add(productId: number, quantity: number): void {
    if (this.checkingOut() || !validCartQuantity(quantity, this.maximumAddition(productId))) return;
    this.resource.mutate({
      operation: 'add',
      productId,
      successMessage: 'Added to your cart.',
      write: () => this.api.add({ productId, quantity }),
    });
  }

  update(itemId: number, quantity: number): void {
    const item = this.items().find((line) => line.id === itemId);
    if (
      this.checkingOut() ||
      !item ||
      quantity === item.quantity ||
      !validCartQuantity(quantity, this.maximumQuantity(item))
    )
      return;
    this.resource.mutate({
      operation: 'update',
      productId: item.productId,
      successMessage: 'Quantity updated.',
      write: () => this.api.update(itemId, { quantity }),
    });
  }

  maximumAddition(productId: number, stock?: number): number {
    const cart = this.cart();
    const item = cart?.items.find((line) => line.productId === productId);
    if (cart?.checkoutLimitMessage || (!item && (cart?.items.length ?? 0) >= cartQuantityLimits.distinctProducts))
      return 0;

    const quantity = item?.quantity ?? 0;
    return Math.max(0, Math.min(
      (stock ?? item?.availableStock ?? cartQuantityLimits.unitsPerProduct) - quantity,
      cartQuantityLimits.unitsPerProduct - quantity,
      cartQuantityLimits.totalUnits - (cart?.totalItems ?? 0),
    ));
  }

  maximumQuantity(item: CartItemDto): number {
    const cart = this.cart();
    const remaining = cartQuantityLimits.totalUnits - (cart?.totalItems ?? 0);
    const allowed = cart?.checkoutLimitMessage ? item.quantity : item.quantity + Math.max(0, remaining);
    return Math.min(item.availableStock, cartQuantityLimits.unitsPerProduct, allowed);
  }

  remove(itemId: number): void {
    const item = this.items().find((line) => line.id === itemId);
    if (this.checkingOut() || !item) return;
    this.resource.mutate({
      operation: 'remove',
      productId: item.productId,
      successMessage: 'Item removed from your cart.',
      write: () => this.api.remove(itemId),
    });
  }

  clear(): void {
    if (this.checkingOut() || !this.items().length) return;
    this.resource.mutate({
      operation: 'clear',
      productId: null,
      successMessage: 'Cart cleared.',
      write: () => this.api.clear(),
    });
  }
}
