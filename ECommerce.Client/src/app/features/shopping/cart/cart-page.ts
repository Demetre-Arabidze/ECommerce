import { Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { LucideLockKeyhole } from '@lucide/angular';
import { ContentState } from '../../../shared/ui/content-state/content-state';
import { PageHeading } from '../../../shared/ui/page-heading/page-heading';
import { GelPrice } from '../../catalog/components/product-price';
import { ClearShoppingList } from '../clear-shopping-list';
import { CartLine } from './cart-line';
import { CartStore } from './cart-store';

@Component({
  selector: 'app-cart-page',
  imports: [
    CartLine,
    ClearShoppingList,
    ContentState,
    GelPrice,
    LucideLockKeyhole,
    PageHeading,
    RouterLink,
  ],
  templateUrl: './cart-page.html',
  styleUrl: './cart-page.scss',
})
export class CartPage {
  protected readonly store = inject(CartStore);
}
