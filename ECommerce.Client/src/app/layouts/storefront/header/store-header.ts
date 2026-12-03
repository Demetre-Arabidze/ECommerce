import { Component, ElementRef, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink, RouterLinkActive } from '@angular/router';
import {
  LucideGrid2x2,
  LucideHeart,
  LucideLayoutDashboard,
  LucideLogOut,
  LucideMenu,
  LucideSearch,
  LucideShoppingBag,
  LucideUserRound,
  LucideX,
} from '@lucide/angular';
import { AuthService } from '../../../core/auth/auth.service';
import { StorefrontCategories } from '../../../features/categories/storefront-categories';
import { CartStore } from '../../../features/shopping/cart/cart-store';
import { WishlistStore } from '../../../features/shopping/wishlist/wishlist-store';
import { ThemeToggle } from '../../../shared/ui/theme-toggle/theme-toggle';
import { Wordmark } from '../../../shared/ui/wordmark/wordmark';

@Component({
  selector: 'app-store-header',
  imports: [
    LucideGrid2x2,
    LucideHeart,
    LucideLayoutDashboard,
    LucideLogOut,
    LucideMenu,
    LucideSearch,
    LucideShoppingBag,
    LucideUserRound,
    LucideX,
    RouterLink,
    RouterLinkActive,
    ThemeToggle,
    Wordmark,
  ],
  host: { '(keydown.escape)': 'closeMenuOnEscape()' },
  templateUrl: './store-header.html',
  styleUrl: './store-header.scss',
})
export class StoreHeader {
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly menuButton = viewChild.required<ElementRef<HTMLButtonElement>>('menuButton');
  protected readonly auth = inject(AuthService);
  protected readonly categories = inject(StorefrontCategories).state;
  protected readonly cartCount = inject(CartStore).totalQuantity;
  protected readonly wishlistCount = inject(WishlistStore).count;
  protected readonly menuOpen = signal(false);

  protected readonly search = signal('');

  constructor() {
    this.route.queryParamMap.pipe(takeUntilDestroyed()).subscribe((params) => {
      const text = params.get('search')?.trim() ?? '';
      this.search.set(text.length <= 200 ? text : '');
    });
  }

  protected submitSearch(event: SubmitEvent): void {
    event.preventDefault();
    const search = this.search().trim();
    if (search.length > 200) return;
    this.menuOpen.set(false);
    void this.router.navigate(['/products'], { queryParams: search ? { search } : {} });
  }

  protected closeMenuOnEscape(): void {
    if (this.menuOpen()) {
      this.menuOpen.set(false);
      this.menuButton().nativeElement.focus();
    }
  }

  protected signOut(): void {
    this.menuOpen.set(false);
    this.auth.logout();
  }
}
