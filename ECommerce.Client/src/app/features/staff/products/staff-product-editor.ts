import { Component, computed, effect, inject, linkedSignal, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, ValidatorFn, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { ContentState } from '../../../shared/ui/content-state/content-state';
import { PageHeading } from '../../../shared/ui/page-heading/page-heading';
import { positiveInt } from '../../catalog/catalog-query';
import { GelPrice } from '../../catalog/components/product-price';
import { ProductStatus } from '../../catalog/product.models';
import { CategoriesApi } from '../../categories/categories-api';
import { StaffConfirm } from '../staff-confirm';
import { StaffFeedback } from '../staff-feedback';
import { staffResource, staffUser, staffWrite } from '../staff-resource';
import { integer, optionalText, requiredText } from '../staff-validation';
import { StaffProductImages } from './staff-product-images';
import { StaffProductSpecifications } from './staff-product-specifications';
import { CreateProductDto, StaffProductsApi } from './staff-products-api';

const productPrice: ValidatorFn = ({ value }) =>
  typeof value === 'number' &&
  value >= 0.01 &&
  value <= 999_999_999.99 &&
  /^\d+(?:\.\d{1,2})?$/.test(String(value))
    ? null
    : { price: true };

@Component({
  selector: 'app-staff-product-editor',
  imports: [
    ContentState,
    GelPrice,
    PageHeading,
    ReactiveFormsModule,
    RouterLink,
    StaffConfirm,
    StaffFeedback,
    StaffProductImages,
    StaffProductSpecifications,
  ],
  templateUrl: './staff-product-editor.html',
  styleUrl: './staff-product-editor.scss',
})
export class StaffProductEditor {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly api = inject(StaffProductsApi);
  private readonly categoryApi = inject(CategoriesApi);
  private readonly builder = inject(FormBuilder);
  protected readonly auth = inject(AuthService);
  protected readonly user = staffUser();
  protected readonly status = ProductStatus;
  protected readonly creating = this.route.snapshot.data['creating'] === true;
  protected readonly id = toSignal(
    this.route.paramMap.pipe(map((params) => positiveInt(params.get('id')) ?? null)),
    { initialValue: positiveInt(this.route.snapshot.paramMap.get('id')) ?? null },
  );
  private readonly scope = computed(() => {
    const owner = this.user();
    const id = this.id();
    return owner && (this.creating || id !== null) ? { owner, id } : null;
  });
  protected readonly product = staffResource(this.id, (id) => this.api.get(id));
  protected readonly categories = staffResource(signal(true), () => this.categoryApi.getAll());
  protected readonly change = staffWrite(this.scope);
  protected readonly confirmation = linkedSignal<object | null, 'deactivate' | 'delete' | null>({
    source: this.scope,
    computation: () => null,
  });
  protected readonly form = this.builder.group({
    name: this.builder.nonNullable.control('', requiredText(2, 150)),
    description: this.builder.nonNullable.control('', Validators.maxLength(2000)),
    brand: this.builder.nonNullable.control('', Validators.maxLength(100)),
    price: this.builder.control<number | null>(null, productPrice),
    categoryId: this.builder.control<number | null>(null, integer(1)),
    minimumStock: this.builder.control<number | null>(0, integer(0)),
    status: this.builder.nonNullable.control(ProductStatus.Active),
  });

  constructor() {
    effect(() => {
      const entry = this.product.state();
      const product = entry.status === 'loaded' ? entry.value : null;
      this.user();
      this.form.reset({
        name: product?.name ?? '',
        description: product?.description ?? '',
        brand: product?.brand ?? '',
        price: product?.price ?? null,
        categoryId: product?.categoryId ?? null,
        minimumStock: product?.minimumStock ?? 0,
        status: product?.status ?? ProductStatus.Active,
      });
    });
  }

  protected unavailableCategory(id: number | null): boolean {
    const categories = this.categories.state();
    return (
      id !== null &&
      (categories.status !== 'loaded' || !categories.value.some((category) => category.id === id))
    );
  }

  protected cancelConfirmation(): void {
    if (this.confirmation() === 'deactivate')
      this.form.controls.status.setValue(ProductStatus.Active);
    this.confirmation.set(null);
  }

  protected save(confirmed = false): void {
    const state = this.product.state();
    const category = this.categories.state();
    const scope = this.scope();
    if (
      !scope ||
      this.change.blocked() ||
      category.status !== 'loaded' ||
      (!this.creating && state.status !== 'loaded')
    )
      return;
    this.form.markAllAsTouched();
    const { name, brand, description, price, categoryId, minimumStock, status } =
      this.form.getRawValue();
    if (
      this.form.invalid ||
      price === null ||
      categoryId === null ||
      minimumStock === null ||
      this.unavailableCategory(categoryId)
    )
      return;
    if (
      !confirmed &&
      state.status === 'loaded' &&
      state.value.status === ProductStatus.Active &&
      status === ProductStatus.Inactive
    ) {
      this.confirmation.set('deactivate');
      return;
    }
    // Product.Description is required in SQL even though the request DTO permits null.
    const payload: CreateProductDto = {
      name: name.trim(),
      brand: optionalText(brand),
      description: description.trim(),
      price,
      categoryId,
      minimumStock,
    };
    this.confirmation.set(null);
    if (this.creating) {
      this.change.run(this.api.create(payload), 'Product created.', (product) => {
        void this.router.navigate(['/staff/products', product.id, 'edit'], { replaceUrl: true });
      });
    } else if (scope.id !== null) {
      const read = this.product.scope();
      if (read)
        this.change.run(
          this.api.update(scope.id, { ...payload, status }),
          'Product saved.',
          (product) => {
            this.product.replace(read, product);
          },
        );
    }
  }

  protected softDelete(): void {
    const id = this.id();
    const product = this.product.state();
    if (
      id === null ||
      !this.auth.hasAdministratorAccess() ||
      this.confirmation() !== 'delete' ||
      product.status !== 'loaded' ||
      product.value.status !== ProductStatus.Active ||
      this.change.blocked()
    )
      return;
    this.confirmation.set(null);
    this.change.run(
      this.api.softDelete(id),
      'Product soft-deleted. It remains available to staff.',
      () => this.product.refresh(),
    );
  }

  protected recheck(): void {
    this.change.reset();
    this.product.refresh();
  }
}
