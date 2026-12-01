import { Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { LucideGrid2x2, LucideLayers3 } from '@lucide/angular';
import { Subject, startWith, switchMap } from 'rxjs';
import { ContentState } from '../../shared/ui/content-state/content-state';
import { DEFAULT_CATALOG_QUERY } from '../catalog/catalog-query';
import { catalogResult } from '../catalog/catalog-result';
import { ProductCard } from '../catalog/components/product-card';
import { ProductsApi } from '../catalog/products-api';
import { StorefrontCategories } from '../categories/storefront-categories';

@Component({
  selector: 'app-home',
  imports: [RouterLink, LucideGrid2x2, LucideLayers3, ContentState, ProductCard],
  templateUrl: './home.html',
  styleUrls: ['./home.scss', '../catalog/components/product-grid.scss'],
})
export class Home {
  private readonly api = inject(ProductsApi);
  private readonly refreshRequests = new Subject<void>();
  protected readonly categories = inject(StorefrontCategories);
  protected readonly failedImages = signal<ReadonlySet<string>>(new Set());
  protected readonly latest = toSignal(
    this.refreshRequests.pipe(
      startWith(undefined),
      switchMap(() => catalogResult(this.api.list({ ...DEFAULT_CATALOG_QUERY, pageSize: 8 }))),
    ),
    { requireSync: true },
  );
  protected readonly recentOffers = computed(() => {
    const result = this.latest();
    return result.status === 'loaded'
      ? result.value.items.filter((item) => item.pricing.hasDiscount)
      : [];
  });

  protected hideImage(url: string): void {
    this.failedImages.update((failed) => new Set([...failed, url]));
  }

  protected retryProducts(): void {
    this.refreshRequests.next();
  }
}
