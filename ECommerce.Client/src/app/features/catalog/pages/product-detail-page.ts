import { Component, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Subject, combineLatest, distinctUntilChanged, map, of, startWith, switchMap } from 'rxjs';
import { ContentState } from '../../../shared/ui/content-state/content-state';
import { PageHeading } from '../../../shared/ui/page-heading/page-heading';
import { positiveInt } from '../catalog-query';
import { catalogResult } from '../catalog-result';
import { ProductDetailContent } from '../details/product-detail-content';
import { ProductStatus } from '../product.models';
import { ProductsApi } from '../products-api';

@Component({
  selector: 'app-product-detail-page',
  imports: [ContentState, PageHeading, ProductDetailContent, RouterLink],
  templateUrl: './product-detail-page.html',
  styleUrl: './product-detail-page.scss',
})
export class ProductDetailPage {
  private readonly api = inject(ProductsApi);
  private readonly route = inject(ActivatedRoute);
  private readonly refreshRequests = new Subject<void>();
  protected readonly result = toSignal(
    combineLatest([
      this.route.paramMap.pipe(
        map((params) => positiveInt(params.get('id'))),
        distinctUntilChanged(),
      ),
      this.refreshRequests.pipe(startWith(undefined)),
    ]).pipe(
      switchMap(([id]) =>
        catalogResult(
          id === undefined
            ? of(null)
            : this.api
                .getById(id)
                .pipe(map((product) => (product.status === ProductStatus.Active ? product : null))),
        ),
      ),
    ),
    { requireSync: true },
  );

  protected retry(): void {
    this.refreshRequests.next();
  }
}
