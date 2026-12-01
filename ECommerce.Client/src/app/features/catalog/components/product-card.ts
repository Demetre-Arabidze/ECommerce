import { DecimalPipe } from '@angular/common';
import { Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { LucideStar } from '@lucide/angular';
import { ProductDto } from '../product.models';
import { ProductImage } from './product-image';
import { ProductPrice } from './product-price';

@Component({
  selector: 'app-product-card',
  imports: [DecimalPipe, RouterLink, LucideStar, ProductImage, ProductPrice],
  templateUrl: './product-card.html',
  styleUrl: './product-card.scss',
})
export class ProductCard {
  readonly product = input.required<ProductDto>();
}
