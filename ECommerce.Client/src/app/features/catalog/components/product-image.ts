import { Component, input, signal } from '@angular/core';
import { LucidePackage } from '@lucide/angular';

@Component({
  selector: 'app-product-image',
  imports: [LucidePackage],
  template: `
    @let url = src();
    @if (url && failedUrl() !== url) {
      <img [src]="url" [alt]="alt()" [loading]="loading()" (error)="failedUrl.set(url)" />
    } @else {
      <div class="placeholder">
        <span class="symbol"><svg lucidePackage aria-hidden="true"></svg></span>
        <span>Image unavailable</span>
      </div>
    }
  `,
  styleUrl: './product-image.scss',
})
export class ProductImage {
  readonly src = input<string | null>();
  readonly alt = input('');
  readonly loading = input<'lazy' | 'eager'>('lazy');
  protected readonly failedUrl = signal<string | null>(null);
}
