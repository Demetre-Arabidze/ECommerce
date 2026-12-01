import { Component, ElementRef, inject, signal, viewChild } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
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
  private readonly menuButton = viewChild.required<ElementRef<HTMLButtonElement>>('menuButton');
  protected readonly auth = inject(AuthService);
  protected readonly categories = inject(StorefrontCategories).state;
  protected readonly menuOpen = signal(false);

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
