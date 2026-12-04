import { Component, computed, inject, input, output, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { ContentState } from '../../../shared/ui/content-state/content-state';
import { DEFAULT_CATALOG_QUERY } from '../../catalog/catalog-query';
import { ProductDto, ProductStatus } from '../../catalog/product.models';
import { StaffProductsApi } from '../products/staff-products-api';
import { staffResource } from '../staff-resource';

@Component({
  selector: 'app-discount-product-picker',
  imports: [ContentState, ReactiveFormsModule],
  templateUrl: './discount-product-picker.html',
  styleUrl: './discount-product-picker.scss',
})
export class DiscountProductPicker {
  readonly selected = input<number | null>(null);
  readonly chosen = output<ProductDto>();
  private readonly api = inject(StaffProductsApi);
  protected readonly search = new FormControl('', { nonNullable: true });
  private readonly query = signal({ search: '', pageNumber: 1 });
  protected readonly products = staffResource(this.query, ({ search, pageNumber }) =>
    this.api.list({
      ...DEFAULT_CATALOG_QUERY,
      search: search || undefined,
      pageNumber,
      pageSize: 5,
    }),
  );
  protected readonly status = ProductStatus;
  protected readonly nextDisabled = computed(() => {
    const state = this.products.state();
    return state.status !== 'loaded' || !state.value.hasNextPage;
  });

  protected find(): void {
    const search = this.search.value.trim();
    if (search.length <= 200) this.query.set({ search, pageNumber: 1 });
  }

  protected changePage(pageNumber: number): void {
    this.query.update((query) => ({ ...query, pageNumber }));
  }
}
