import { Component, computed, effect, inject, input, linkedSignal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { ContentState } from '../../../shared/ui/content-state/content-state';
import { ProductImage } from '../../catalog/components/product-image';
import { StaffConfirm } from '../staff-confirm';
import { StaffFeedback } from '../staff-feedback';
import { staffResource, staffUser, staffWrite } from '../staff-resource';
import { imageUrl, integer, safeImageUrl, storedImageUrlLimit } from '../staff-validation';
import { StaffProductsApi } from './staff-products-api';

@Component({
  selector: 'app-staff-product-images',
  imports: [ContentState, ProductImage, ReactiveFormsModule, StaffConfirm, StaffFeedback],
  templateUrl: './staff-product-images.html',
  styleUrl: './staff-product-media.scss',
})
export class StaffProductImages {
  readonly productId = input.required<number>();
  private readonly api = inject(StaffProductsApi);
  private readonly user = staffUser();
  private readonly scope = computed(() => (this.user() ? { productId: this.productId() } : null));
  private readonly builder = inject(FormBuilder);
  protected readonly images = staffResource(this.productId, (id) => this.api.images(id));
  protected readonly urlLimit = storedImageUrlLimit;
  protected readonly change = staffWrite(this.scope);
  protected readonly preview = linkedSignal<object | null, string | null>({
    source: this.scope,
    computation: () => null,
  });
  protected readonly removing = linkedSignal<object | null, number | null>({
    source: this.scope,
    computation: () => null,
  });
  protected readonly form = this.builder.group({
    imageUrl: this.builder.nonNullable.control('', imageUrl(true)),
    displayOrder: this.builder.control<number | null>(0, integer(0)),
  });

  constructor() {
    effect(() => {
      this.scope();
      this.form.reset({ imageUrl: '', displayOrder: 0 });
    });
  }

  protected showPreview(): void {
    this.form.controls.imageUrl.markAsTouched();
    this.preview.set(safeImageUrl(this.form.controls.imageUrl.value));
  }

  protected add(): void {
    this.form.markAllAsTouched();
    const { imageUrl, displayOrder } = this.form.getRawValue();
    const url = safeImageUrl(imageUrl);
    if (
      this.change.blocked() ||
      this.images.state().status !== 'loaded' ||
      this.form.invalid ||
      !url ||
      displayOrder === null
    )
      return;
    this.change.run(
      this.api.addImage(this.productId(), { imageUrl: url, displayOrder }),
      'Image added.',
      () => {
        this.form.reset({ imageUrl: '', displayOrder: 0 });
        this.preview.set(null);
        this.images.refresh();
      },
    );
  }

  protected setPrimary(id: number): void {
    this.change.run(this.api.setPrimary(this.productId(), id), 'Primary image updated.', () =>
      this.images.refresh(),
    );
  }

  protected remove(id: number): void {
    if (this.removing() !== id) return;
    this.removing.set(null);
    this.change.run(this.api.removeImage(this.productId(), id), 'Image removed.', () =>
      this.images.refresh(),
    );
  }

  protected reload(): void {
    this.change.reset();
    this.removing.set(null);
    this.images.refresh();
  }
}
