import { Component, computed, inject, input, linkedSignal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { LucideMinus, LucidePlus } from '@lucide/angular';
import { ProductImage } from '../../catalog/components/product-image';
import { GelPrice } from '../../catalog/components/product-price';
import { CartStore } from './cart-store';
import { validCartQuantity } from './cart-quantity';
import { CartItemDto } from './cart.models';

@Component({
  selector: 'app-cart-line',
  imports: [GelPrice, LucideMinus, LucidePlus, ProductImage, RouterLink],
  templateUrl: './cart-line.html',
  styleUrl: './cart-line.scss',
})
export class CartLine {
  readonly item = input.required<CartItemDto>();
  protected readonly cart = inject(CartStore);
  protected readonly draft = linkedSignal<number, number | null>({
    source: () => this.item().quantity,
    computation: (quantity) => quantity,
  });
  protected readonly canChange = computed(() => {
    const item = this.item();
    return item.availableStock > 0 && (item.isAvailable || item.availableStock < item.quantity);
  });
  protected readonly validDraft = computed(() =>
    validCartQuantity(this.draft() ?? 0, this.maximum()),
  );
  protected readonly maximum = computed(() => this.cart.maximumQuantity(this.item()));

  protected changeQuantity(quantity: number): void {
    const item = this.item();
    if (!this.canChange() || !validCartQuantity(quantity, this.maximum())) return;
    this.cart.update(item.id, quantity);
  }
}
