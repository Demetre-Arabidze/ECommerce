import { Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { StorefrontCategories } from '../../features/categories/storefront-categories';
import { StoreHeader } from './header/store-header';
import { StoreFooter } from './footer/store-footer';

@Component({
  selector: 'app-storefront-layout',
  imports: [RouterOutlet, StoreHeader, StoreFooter],
  providers: [StorefrontCategories],
  template: `
    <button type="button" class="skip-link button" (click)="storeContent.focus()">
      Skip to content
    </button>
    <app-store-header />
    <main #storeContent id="main-content" class="container storefront-main" tabindex="-1">
      <router-outlet />
    </main>
    <app-store-footer />
  `,
  styleUrl: './storefront-layout.scss',
})
export class StorefrontLayout {}
