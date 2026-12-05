import { Component, inject, input, output, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { ContentState } from '../../../shared/ui/content-state/content-state';
import { DEFAULT_CATALOG_QUERY } from '../../catalog/catalog-query';
import { ProductImage } from '../../catalog/components/product-image';
import { ProductDto, ProductStatus } from '../../catalog/product.models';
import { staffResource } from '../staff-resource';
import { StaffProductsApi } from './staff-products-api';

@Component({
  selector: 'app-staff-product-picker',
  imports: [ContentState, ProductImage, ReactiveFormsModule],
  templateUrl: './staff-product-picker.html',
  styleUrl: './staff-product-picker.scss',
})
export class StaffProductPicker {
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

  protected find(): void {
    const search = this.search.value.trim();
    if (search.length <= 200) this.query.set({ search, pageNumber: 1 });
  }

  protected changePage(pageNumber: number): void {
    this.query.update((query) => ({ ...query, pageNumber }));
  }
}
