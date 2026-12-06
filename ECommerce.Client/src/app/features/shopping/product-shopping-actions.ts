import { Component, computed, inject, input, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { LucideHeart, LucideShoppingBag } from '@lucide/angular';
import { loginDestination } from '../../core/auth/auth-navigation';
import { AuthService } from '../../core/auth/auth.service';
import { CartStore } from './cart/cart-store';
import { validCartQuantity } from './cart/cart-quantity';
import { WishlistStore } from './wishlist/wishlist-store';

@Component({
  selector: 'app-product-shopping-actions',
  imports: [LucideHeart, LucideShoppingBag, RouterLink],
  templateUrl: './product-shopping-actions.html',
  styleUrl: './product-shopping-actions.scss',
})
export class ProductShoppingActions {
  readonly productId = input.required<number>();
  readonly productName = input.required<string>();
  readonly active = input.required<boolean>();
  readonly inStock = input.required<boolean>();
  readonly stock = input<number | null>(null);
  readonly variant = input<'card' | 'detail' | 'wishlist'>('card');

  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  protected readonly cart = inject(CartStore);
  protected readonly wishlist = inject(WishlistStore);
  protected readonly quantity = signal<number | null>(1);
  protected readonly isCustomer = this.auth.hasCustomerAccess;
  protected readonly showActions = computed(
    () => !this.auth.isAuthenticated() || this.isCustomer(),
  );
  protected readonly saved = computed(() => this.wishlist.savedProductIds().has(this.productId()));
  protected readonly remaining = computed(() =>
    this.cart.maximumAddition(this.productId(), this.stock() ?? undefined),
  );
  protected readonly noQuantityMessage = computed(() => {
    const item = this.cart.items().find((line) => line.productId === this.productId());
    const stock = this.stock() ?? item?.availableStock;
    return stock !== undefined && stock <= (item?.quantity ?? 0)
      ? 'All available stock is already in your cart.'
      : (this.cart.cart()?.checkoutLimitMessage ?? 'Reduce quantities or remove items before adding more to your cart.');
  });
  protected readonly quantityValid = computed(() =>
    validCartQuantity(this.requestedQuantity(), this.remaining()),
  );
  protected readonly cartFeedback = computed(() => {
    const mutation = this.cart.state().mutation;
    return mutation?.operation === 'add' && mutation.productId === this.productId()
      ? mutation
      : null;
  });
  protected readonly wishlistFeedback = computed(() => {
    const mutation = this.wishlist.state().mutation;
    return mutation?.productId === this.productId() ? mutation : null;
  });

  protected addToCart(): void {
    if (!this.active() || !this.inStock() || !this.quantityValid()) return;
    if (this.customerOrSignIn()) this.cart.add(this.productId(), this.requestedQuantity());
  }

  protected toggleWishlist(): void {
    const productId = this.productId();
    if (!this.active() && !this.saved()) return;
    if (!this.customerOrSignIn()) return;
    if (this.variant() === 'wishlist') {
      this.wishlist.remove(productId);
    } else {
      this.wishlist.toggle(productId);
    }
  }

  private requestedQuantity(): number {
    return this.variant() === 'detail' ? (this.quantity() ?? 0) : 1;
  }

  private customerOrSignIn(): boolean {
    if (!this.auth.activeSession()) {
      void this.router.navigateByUrl(loginDestination(this.router, this.router.url));
      return false;
    }
    return this.isCustomer();
  }
}
