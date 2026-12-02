import { Component, input, signal } from '@angular/core';
import { LucidePackage } from '@lucide/angular';

@Component({
  selector: 'app-product-image',
  imports: [LucidePackage],
  template: `
    @let url = src();
    @if (url && !failedUrls().has(url)) {
      <img [src]="url" [alt]="alt()" [loading]="loading()" (error)="hideImage(url)" />
    } @else {
      <div class="placeholder">
        <span class="symbol"><svg lucidePackage aria-hidden="true"></svg></span>
        @if (showFallbackText()) {
          <span>Image unavailable</span>
        }
      </div>
    }
  `,
  styleUrl: './product-image.scss',
})
export class ProductImage {
  readonly src = input<string | null>();
  readonly alt = input('');
  readonly showFallbackText = input(true);
  readonly loading = input<'lazy' | 'eager'>('lazy');
  protected readonly failedUrls = signal<ReadonlySet<string>>(new Set());

  protected hideImage(url: string): void {
    this.failedUrls.update((failed) => new Set([...failed, url]));
  }
}
