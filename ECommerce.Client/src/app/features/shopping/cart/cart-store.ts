import { Injectable, computed, inject } from '@angular/core';
import { createShoppingState } from '../shopping-state';
import { CartApi } from './cart-api';
import { validCartQuantity } from './cart-quantity';

@Injectable({ providedIn: 'root' })
export class CartStore {
  private readonly api = inject(CartApi);
  private readonly resource = createShoppingState(() => this.api.get());
  readonly state = this.resource.state;
  readonly busy = this.resource.busy;
  readonly cart = computed(() => this.state().data);
  readonly items = computed(() => this.cart()?.items ?? []);
  readonly totalQuantity = computed(() => this.cart()?.totalItems ?? null);
  readonly subtotal = computed(() => this.cart()?.subtotal ?? null);
  readonly discountAmount = computed(() => this.cart()?.discountAmount ?? null);
  readonly total = computed(() => this.cart()?.totalPrice ?? null);
  readonly canCheckout = computed(() => this.cart()?.canCheckout ?? false);

  refresh(): void {
    this.resource.refresh();
  }

  add(productId: number, quantity: number): void {
    if (!validCartQuantity(quantity)) return;
    this.resource.mutate({
      operation: 'add',
      productId,
      successMessage: 'Added to your cart.',
      write: () => this.api.add({ productId, quantity }),
    });
  }

  update(itemId: number, quantity: number): void {
    const item = this.items().find((line) => line.id === itemId);
    if (!item || quantity === item.quantity || !validCartQuantity(quantity, item.availableStock))
      return;
    this.resource.mutate({
      operation: 'update',
      productId: item.productId,
      successMessage: 'Quantity updated.',
      write: () => this.api.update(itemId, { quantity }),
    });
  }

  remove(itemId: number): void {
    const item = this.items().find((line) => line.id === itemId);
    if (!item) return;
    this.resource.mutate({
      operation: 'remove',
      productId: item.productId,
      successMessage: 'Item removed from your cart.',
      write: () => this.api.remove(itemId),
    });
  }

  clear(): void {
    if (!this.items().length) return;
    this.resource.mutate({
      operation: 'clear',
      productId: null,
      successMessage: 'Cart cleared.',
      write: () => this.api.clear(),
    });
  }
}
