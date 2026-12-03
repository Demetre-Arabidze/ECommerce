import { Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ContentState } from '../../../shared/ui/content-state/content-state';
import { PageHeading } from '../../../shared/ui/page-heading/page-heading';
import { ProductImage } from '../../catalog/components/product-image';
import { ProductPrice } from '../../catalog/components/product-price';
import { ClearShoppingList } from '../clear-shopping-list';
import { ProductShoppingActions } from '../product-shopping-actions';
import { WishlistStore } from './wishlist-store';

@Component({
  selector: 'app-wishlist-page',
  imports: [
    ClearShoppingList,
    ContentState,
    PageHeading,
    ProductImage,
    ProductPrice,
    ProductShoppingActions,
    RouterLink,
  ],
  templateUrl: './wishlist-page.html',
  styleUrl: './wishlist-page.scss',
})
export class WishlistPage {
  protected readonly store = inject(WishlistStore);
}
