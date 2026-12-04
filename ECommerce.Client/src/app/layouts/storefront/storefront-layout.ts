import { Component, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { StorefrontCategories } from '../../features/categories/storefront-categories';
import { CartStore } from '../../features/shopping/cart/cart-store';
import { WishlistStore } from '../../features/shopping/wishlist/wishlist-store';
import { StoreHeader } from './header/store-header';
import { StoreFooter } from './footer/store-footer';

@Component({
  selector: 'app-storefront-layout',
  imports: [RouterOutlet, StoreHeader, StoreFooter],
  providers: [StorefrontCategories],
  template: `
    <button type="button" class="skip-link button" (click)="storeContent.focus()">
      Skip to content
    </button>
    <app-store-header />
    <main #storeContent id="main-content" class="container storefront-main" tabindex="-1">
      <router-outlet />
    </main>
    <app-store-footer />
  `,
  styleUrl: './storefront-layout.scss',
})
export class StorefrontLayout {
  constructor() {
    // Root shopping stores can retain prices while a staff user is away from the storefront.
    // Each store coalesces this with an initial load and only reads for an authorized customer.
    inject(CartStore).refresh();
    inject(WishlistStore).refresh();
  }
}
