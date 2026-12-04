import { DecimalPipe } from '@angular/common';
import { Component, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, ParamMap, Router, RouterLink } from '@angular/router';
import { LucideWarehouse } from '@lucide/angular';
import { distinctUntilChanged, map } from 'rxjs';
import { ContentState } from '../../../shared/ui/content-state/content-state';
import { PageHeading } from '../../../shared/ui/page-heading/page-heading';
import { DEFAULT_CATALOG_QUERY, catalogParams } from '../../catalog/catalog-query';
import { ProductImage } from '../../catalog/components/product-image';
import { ProductStatus } from '../../catalog/product.models';
import { CategoriesApi } from '../../categories/categories-api';
import {
  StaffProductQuery,
  StaffProductsApi,
  readStaffProductQuery,
  sameStaffProductQuery,
} from '../products/staff-products-api';
import { staffResource } from '../staff-resource';
import { StockStatus } from './stock-status';

function readQuery(params: ParamMap): StaffProductQuery {
  const { search, categoryId, status, inStock, pageNumber, pageSize } =
    readStaffProductQuery(params);
  return { ...DEFAULT_CATALOG_QUERY, search, categoryId, status, inStock, pageNumber, pageSize };
}

@Component({
  selector: 'app-inventory-overview',
  imports: [
    ContentState,
    DecimalPipe,
    LucideWarehouse,
    PageHeading,
    ProductImage,
    ReactiveFormsModule,
    RouterLink,
    StockStatus,
  ],
  templateUrl: './inventory-overview.html',
  styleUrl: './inventory-overview.scss',
})
export class InventoryOverview {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly api = inject(StaffProductsApi);
  private readonly categoriesApi = inject(CategoriesApi);
  private readonly builder = inject(FormBuilder);
  protected readonly status = ProductStatus;
  protected readonly query = toSignal(
    this.route.queryParamMap.pipe(map(readQuery), distinctUntilChanged(sameStaffProductQuery)),
    { initialValue: readQuery(this.route.snapshot.queryParamMap) },
  );
  protected readonly products = staffResource(this.query, (query) => this.api.list(query));
  protected readonly categories = staffResource(signal(true), () => this.categoriesApi.getAll());
  protected readonly form = this.builder.group({
    search: this.builder.nonNullable.control('', Validators.maxLength(200)),
    categoryId: this.builder.control<number | null>(null),
    status: this.builder.control<ProductStatus | null>(null),
    inStock: this.builder.control<boolean | null>(null),
  });

  constructor() {
    effect(() => {
      const { search, categoryId, status, inStock } = this.query();
      this.form.reset({
        search: search ?? '',
        categoryId: categoryId ?? null,
        status: status ?? null,
        inStock: inStock ?? null,
      });
    });
  }

  protected apply(): void {
    if (this.form.invalid) return;
    const { search, categoryId, status, inStock } = this.form.getRawValue();
    void this.router.navigate(['/staff/inventory'], {
      queryParams: {
        search: search.trim() || undefined,
        categoryId,
        status,
        inStock,
        pageSize: this.query().pageSize,
      },
    });
  }

  protected clear(): void {
    this.form.reset();
    void this.router.navigate(['/staff/inventory']);
  }

  protected page(pageNumber: number) {
    const query = this.query();
    return { ...catalogParams({ ...query, pageNumber }), status: query.status };
  }

  protected missingCategory(id: number): boolean {
    const state = this.categories.state();
    return state.status !== 'loaded' || !state.value.some((category) => category.id === id);
  }
}
