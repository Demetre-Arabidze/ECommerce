import { Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { Wordmark } from '../../../shared/ui/wordmark/wordmark';

@Component({
  selector: 'app-store-footer',
  imports: [RouterLink, Wordmark],
  template: `
    <footer class="footer">
      <div class="container footer-grid">
        <div class="brand">
          <app-wordmark />
          <p>Technology for what's next.</p>
        </div>

        <nav aria-labelledby="footer-shop">
          <h2 id="footer-shop">Shop</h2>
          <ul>
            <li><a routerLink="/">Home</a></li>
            <li><a routerLink="/products">All products</a></li>
            <li><a routerLink="/" fragment="categories">All categories</a></li>
          </ul>
        </nav>

        <nav aria-labelledby="footer-account">
          <h2 id="footer-account">My Nexora</h2>
          <ul>
            @if (auth.isAuthenticated()) {
              <li><a routerLink="/account">Your account</a></li>
            } @else {
              <li><a routerLink="/login">Sign in</a></li>
              <li><a routerLink="/register">Register</a></li>
            }
            @if (!auth.isAuthenticated() || auth.hasCustomerAccess()) {
              <li><a routerLink="/wishlist">Wishlist</a></li>
              <li><a routerLink="/cart">Cart</a></li>
            }
          </ul>
        </nav>

        <section aria-labelledby="footer-preferences">
          <h2 id="footer-preferences">Store preferences</h2>
          <p>English</p>
          <p>Georgian lari (₾)</p>
        </section>
      </div>
    </footer>
  `,
  styleUrl: './store-footer.scss',
})
export class StoreFooter {
  protected readonly auth = inject(AuthService);
}
