import { Injectable, computed, inject } from '@angular/core';
import { createShoppingState } from '../shopping-state';
import { WishlistApi } from './wishlist-api';

@Injectable({ providedIn: 'root' })
export class WishlistStore {
  private readonly api = inject(WishlistApi);
  private readonly resource = createShoppingState(() => this.api.get());
  readonly state = this.resource.state;
  readonly busy = this.resource.busy;
  readonly wishlist = computed(() => this.state().data);
  readonly items = computed(() => this.wishlist()?.items ?? []);
  readonly count = computed(() => this.wishlist()?.totalItems ?? null);
  readonly savedProductIds = computed<ReadonlySet<number>>(
    () => new Set(this.items().map((item) => item.productId)),
  );

  refresh(): void {
    this.resource.refresh();
  }

  toggle(productId: number): void {
    if (this.savedProductIds().has(productId)) {
      this.remove(productId);
      return;
    }
    this.resource.mutate({
      operation: 'add',
      productId,
      successMessage: 'Saved to your wishlist.',
      write: () => this.api.add(productId),
    });
  }

  remove(productId: number): void {
    if (!this.savedProductIds().has(productId)) return;
    this.resource.mutate({
      operation: 'remove',
      productId,
      successMessage: 'Removed from your wishlist.',
      write: () => this.api.remove(productId),
    });
  }

  clear(): void {
    if (!this.items().length) return;
    this.resource.mutate({
      operation: 'clear',
      productId: null,
      successMessage: 'Wishlist cleared.',
      write: () => this.api.clear(),
    });
  }
}
