import { Component, computed, inject, input, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { LucideChevronLeft, LucideChevronRight } from '@lucide/angular';
import { Subject, combineLatest, distinctUntilChanged, startWith, switchMap } from 'rxjs';
import { catalogResult } from '../catalog-result';
import { ProductImage } from '../components/product-image';
import { ProductImageDto } from '../product.models';
import { ProductsApi } from '../products-api';

@Component({
  selector: 'app-product-gallery',
  imports: [LucideChevronLeft, LucideChevronRight, ProductImage],
  templateUrl: './product-gallery.html',
  styleUrl: './product-gallery.scss',
})
export class ProductGallery {
  readonly productId = input.required<number>();
  readonly productName = input.required<string>();
  readonly primaryImageUrl = input<string | null>();

  private readonly api = inject(ProductsApi);
  private readonly refresh = new Subject<void>();
  private readonly selection = signal<{ productId: number; imageId: number } | null>(null);

  protected readonly gallery = toSignal(
    combineLatest([
      toObservable(this.productId).pipe(distinctUntilChanged()),
      this.refresh.pipe(startWith(undefined)),
    ]).pipe(switchMap(([id]) => catalogResult(this.api.getImages(id)))),
    { initialValue: { status: 'loading' } },
  );
  protected readonly images = computed(() => {
    const result = this.gallery();
    return result.status === 'loaded' ? result.value : [];
  });
  protected readonly selectedIndex = computed(() => {
    const images = this.images();
    const selected = this.selection();
    const index =
      selected?.productId === this.productId()
        ? images.findIndex((image) => image.id === selected.imageId)
        : -1;
    return index >= 0
      ? index
      : Math.max(
          0,
          images.findIndex((image) => image.isPrimary),
        );
  });
  protected readonly mainImageUrl = computed(() =>
    this.gallery().status === 'loaded'
      ? (this.images()[this.selectedIndex()]?.imageUrl ?? null)
      : this.primaryImageUrl(),
  );

  protected select(image: ProductImageDto): void {
    this.selection.set({ productId: this.productId(), imageId: image.id });
  }

  protected move(direction: number, event?: Event): void {
    const images = this.images();
    if (images.length < 2) return;
    event?.preventDefault();
    const index = (this.selectedIndex() + direction + images.length) % images.length;
    this.select(images[index]);
  }

  protected retry(): void {
    this.refresh.next();
  }
}
