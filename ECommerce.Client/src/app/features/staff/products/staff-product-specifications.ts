import { Component, computed, effect, inject, input, linkedSignal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { ContentState } from '../../../shared/ui/content-state/content-state';
import { ProductSpecificationDto } from '../../catalog/product.models';
import { StaffConfirm } from '../staff-confirm';
import { StaffFeedback } from '../staff-feedback';
import { staffResource, staffUser, staffWrite } from '../staff-resource';
import { requiredText } from '../staff-validation';
import { StaffProductsApi } from './staff-products-api';

@Component({
  selector: 'app-staff-product-specifications',
  imports: [ContentState, ReactiveFormsModule, StaffConfirm, StaffFeedback],
  templateUrl: './staff-product-specifications.html',
  styleUrl: './staff-product-media.scss',
})
export class StaffProductSpecifications {
  readonly productId = input.required<number>();
  private readonly api = inject(StaffProductsApi);
  private readonly user = staffUser();
  private readonly scope = computed(() => (this.user() ? { productId: this.productId() } : null));
  protected readonly specifications = staffResource(this.productId, (id) =>
    this.api.specifications(id),
  );
  protected readonly change = staffWrite(this.scope);
  protected readonly edited = linkedSignal<object | null, number | null>({
    source: this.scope,
    computation: () => null,
  });
  protected readonly removing = linkedSignal<object | null, number | null>({
    source: this.scope,
    computation: () => null,
  });
  protected readonly form = inject(FormBuilder).nonNullable.group({
    name: ['', requiredText(1, 100)],
    value: ['', requiredText(1, 500)],
  });

  constructor() {
    effect(() => {
      this.scope();
      this.form.reset();
    });
  }

  protected edit(item: ProductSpecificationDto | null): void {
    if (this.change.blocked()) return;
    this.edited.set(item?.id ?? null);
    this.form.reset({ name: item?.name ?? '', value: item?.value ?? '' });
  }

  protected save(): void {
    this.form.markAllAsTouched();
    if (
      this.form.invalid ||
      this.change.blocked() ||
      this.specifications.state().status !== 'loaded'
    )
      return;
    const { name, value } = this.form.getRawValue();
    const fields = { name: name.trim(), value: value.trim() };
    const id = this.edited();
    const request =
      id === null
        ? this.api.addSpecification(this.productId(), fields)
        : this.api.updateSpecification(this.productId(), id, fields);
    this.change.run(
      request,
      id === null ? 'Specification added.' : 'Specification updated.',
      () => {
        this.edited.set(null);
        this.form.reset();
        this.specifications.refresh();
      },
    );
  }

  protected remove(id: number): void {
    if (this.removing() !== id) return;
    this.removing.set(null);
    this.change.run(
      this.api.removeSpecification(this.productId(), id),
      'Specification removed.',
      () => {
        if (this.edited() === id) {
          this.edited.set(null);
          this.form.reset();
        }
        this.specifications.refresh();
      },
    );
  }

  protected reload(): void {
    this.change.reset();
    this.removing.set(null);
    this.edit(null);
    this.specifications.refresh();
  }
}
