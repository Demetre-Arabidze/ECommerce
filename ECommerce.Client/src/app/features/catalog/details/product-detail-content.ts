import { DecimalPipe, ViewportScroller } from '@angular/common';
import { Component, afterNextRender, computed, inject, input, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { LucideStar } from '@lucide/angular';
import { Subject, combineLatest, distinctUntilChanged, map, startWith, switchMap } from 'rxjs';
import { ContentState } from '../../../shared/ui/content-state/content-state';
import { PageHeading } from '../../../shared/ui/page-heading/page-heading';
import { ProductShoppingActions } from '../../shopping/product-shopping-actions';
import { catalogResult } from '../catalog-result';
import { GelPrice, ProductPrice } from '../components/product-price';
import { ProductDto, ProductStatus } from '../product.models';
import { ProductsApi } from '../products-api';
import { ProductReviews } from '../reviews/product-reviews';
import { ProductRatingSummaryDto } from '../reviews/review.models';
import { ProductGallery } from './product-gallery';

@Component({
  selector: 'app-product-detail-content',
  imports: [
    ContentState,
    DecimalPipe,
    GelPrice,
    LucideStar,
    PageHeading,
    ProductGallery,
    ProductPrice,
    ProductReviews,
    ProductShoppingActions,
    RouterLink,
  ],
  templateUrl: './product-detail-content.html',
  styleUrl: './product-detail-content.scss',
})
export class ProductDetailContent {
  readonly product = input.required<ProductDto>();
  protected readonly activeStatus = ProductStatus.Active;

  private readonly api = inject(ProductsApi);
  private readonly specificationsRetry = new Subject<void>();
  protected readonly aggregate = signal<ProductRatingSummaryDto | null>(null);
  protected readonly rating = computed(() => {
    const summary = this.aggregate();
    return {
      average: summary?.averageRating ?? this.product().averageRating,
      count: summary?.totalReviews ?? this.product().reviewCount,
    };
  });
  protected readonly specifications = toSignal(
    combineLatest([
      toObservable(this.product).pipe(
        map((product) => product.id),
        distinctUntilChanged(),
      ),
      this.specificationsRetry.pipe(startWith(undefined)),
    ]).pipe(switchMap(([id]) => catalogResult(this.api.getSpecifications(id)))),
    { initialValue: { status: 'loading' } },
  );

  constructor() {
    const route = inject(ActivatedRoute);
    const scroller = inject(ViewportScroller);
    afterNextRender(() => {
      const fragment = route.snapshot.fragment;
      if (
        fragment &&
        ['product-description', 'product-specifications', 'product-reviews'].includes(fragment)
      ) {
        scroller.scrollToAnchor(fragment);
      }
    });
  }

  protected retrySpecifications(): void {
    this.specificationsRetry.next();
  }
}
