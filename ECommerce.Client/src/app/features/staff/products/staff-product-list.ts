import { DecimalPipe } from '@angular/common';
import { Component, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, ParamMap, Router, RouterLink } from '@angular/router';
import { LucidePlus } from '@lucide/angular';
import { distinctUntilChanged, map } from 'rxjs';
import { ContentState } from '../../../shared/ui/content-state/content-state';
import { PageHeading } from '../../../shared/ui/page-heading/page-heading';
import {
  DEFAULT_CATALOG_QUERY,
  catalogParams,
  isCatalogPrice,
  readCatalogQuery,
  sameCatalogQuery,
} from '../../catalog/catalog-query';
import { ProductImage } from '../../catalog/components/product-image';
import { GelPrice } from '../../catalog/components/product-price';
import { ProductSort, ProductStatus } from '../../catalog/product.models';
import { CategoriesApi } from '../../categories/categories-api';
import { staffResource } from '../staff-resource';
import { StaffProductQuery, StaffProductsApi } from './staff-products-api';

const sorts: Readonly<Record<ProductSort, string>> = {
  newest: 'Newest first',
  oldest: 'Oldest first',
  nameasc: 'Name A–Z',
  namedesc: 'Name Z–A',
  priceasc: 'Price low to high',
  pricedesc: 'Price high to low',
};

function readQuery(params: ParamMap): StaffProductQuery {
  const value = params.get('status');
  const status =
    value === '1' ? ProductStatus.Active : value === '2' ? ProductStatus.Inactive : undefined;
  return { ...readCatalogQuery(params), status };
}

@Component({
  selector: 'app-staff-product-list',
  imports: [
    ContentState,
    DecimalPipe,
    GelPrice,
    LucidePlus,
    PageHeading,
    ProductImage,
    ReactiveFormsModule,
    RouterLink,
  ],
  templateUrl: './staff-product-list.html',
  styleUrl: './staff-product-list.scss',
})
export class StaffProductList {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly api = inject(StaffProductsApi);
  private readonly categoriesApi = inject(CategoriesApi);
  private readonly builder = inject(FormBuilder);
  protected readonly status = ProductStatus;
  protected readonly sorts = Object.entries(sorts);
  protected readonly query = toSignal(
    this.route.queryParamMap.pipe(
      map(readQuery),
      distinctUntilChanged(
        (first, second) => first.status === second.status && sameCatalogQuery(first, second),
      ),
    ),
    { initialValue: readQuery(this.route.snapshot.queryParamMap) },
  );
  protected readonly products = staffResource(this.query, (query) => this.api.list(query));
  protected readonly categories = staffResource(signal(true), () => this.categoriesApi.getAll());
  protected readonly form = this.builder.group(
    {
      search: this.builder.nonNullable.control('', Validators.maxLength(200)),
      brand: this.builder.nonNullable.control('', Validators.maxLength(100)),
      categoryId: this.builder.control<number | null>(null),
      status: this.builder.control<ProductStatus | null>(null),
      sortBy: this.builder.nonNullable.control<ProductSort>('newest'),
      inStock: this.builder.control<boolean | null>(null),
      minPrice: this.builder.control<number | null>(null),
      maxPrice: this.builder.control<number | null>(null),
    },
    {
      validators: (control) => {
        const min = control.get('minPrice')?.value as number | null;
        const max = control.get('maxPrice')?.value as number | null;
        return (min !== null && !isCatalogPrice(min)) ||
          (max !== null && !isCatalogPrice(max)) ||
          (min !== null && max !== null && min > max)
          ? { priceRange: true }
          : null;
      },
    },
  );

  constructor() {
    effect(() => {
      const current = this.query();
      this.form.reset({
        search: current.search ?? '',
        brand: current.brand ?? '',
        categoryId: current.categoryId ?? null,
        status: current.status ?? null,
        sortBy: current.sortBy,
        inStock: current.inStock ?? null,
        minPrice: current.minPrice ?? null,
        maxPrice: current.maxPrice ?? null,
      });
    });
  }

  protected apply(): void {
    this.form.markAllAsTouched();
    if (this.form.invalid) return;
    const values = this.form.getRawValue();
    void this.router.navigate(['/staff/products'], {
      queryParams: this.params({
        ...DEFAULT_CATALOG_QUERY,
        search: values.search.trim() || undefined,
        brand: values.brand.trim() || undefined,
        categoryId: values.categoryId ?? undefined,
        status: values.status ?? undefined,
        sortBy: values.sortBy,
        inStock: values.inStock ?? undefined,
        minPrice: values.minPrice ?? undefined,
        maxPrice: values.maxPrice ?? undefined,
      }),
    });
  }

  protected clear(): void {
    this.form.reset({
      search: '',
      brand: '',
      categoryId: null,
      status: null,
      sortBy: 'newest',
      inStock: null,
      minPrice: null,
      maxPrice: null,
    });
    void this.router.navigate(['/staff/products']);
  }

  protected page(number: number) {
    return this.params({ ...this.query(), pageNumber: number });
  }

  private params(query: StaffProductQuery) {
    return { ...catalogParams(query), status: query.status };
  }
}
