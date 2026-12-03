import { DecimalPipe } from '@angular/common';
import { Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { LucideStar } from '@lucide/angular';
import { ProductShoppingActions } from '../../shopping/product-shopping-actions';
import { ProductDto, ProductStatus } from '../product.models';
import { ProductImage } from './product-image';
import { ProductPrice } from './product-price';

@Component({
  selector: 'app-product-card',
  imports: [
    DecimalPipe,
    RouterLink,
    LucideStar,
    ProductImage,
    ProductPrice,
    ProductShoppingActions,
  ],
  templateUrl: './product-card.html',
  styleUrl: './product-card.scss',
})
export class ProductCard {
  readonly product = input.required<ProductDto>();
  protected readonly activeStatus = ProductStatus.Active;
}
