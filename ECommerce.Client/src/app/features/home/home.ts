import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { LucideGrid2x2, LucideLayers3 } from '@lucide/angular';
import { ContentState } from '../../shared/ui/content-state/content-state';
import { StorefrontCategories } from '../categories/storefront-categories';

@Component({
  selector: 'app-home',
  imports: [RouterLink, LucideGrid2x2, LucideLayers3, ContentState],
  templateUrl: './home.html',
  styleUrl: './home.scss',
})
export class Home {
  protected readonly categories = inject(StorefrontCategories);
  protected readonly failedImages = signal<ReadonlySet<string>>(new Set());

  protected hideImage(url: string): void {
    this.failedImages.update((failed) => new Set([...failed, url]));
  }
}
