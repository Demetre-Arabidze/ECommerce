import { Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';

@Component({
  selector: 'app-storefront-layout',
  imports: [RouterOutlet],
  template: `
    <main class="storefront">
      <router-outlet />
    </main>
  `,
  styleUrl: './storefront-layout.scss',
})
export class StorefrontLayout {}
