import { Component, ElementRef, inject, signal, viewChild } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import {
  LucideDynamicIcon,
  LucideLogOut,
  LucidePanelLeft,
  LucideStore,
  LucideUserRound,
  LucideX,
} from '@lucide/angular';
import { AuthService } from '../../core/auth/auth.service';
import { ThemeToggle } from '../../shared/ui/theme-toggle/theme-toggle';
import { Wordmark } from '../../shared/ui/wordmark/wordmark';
import { staffNavigation } from './staff-navigation';

@Component({
  selector: 'app-staff-layout',
  imports: [
    LucideDynamicIcon,
    LucideLogOut,
    LucidePanelLeft,
    LucideStore,
    LucideUserRound,
    LucideX,
    RouterLink,
    RouterLinkActive,
    RouterOutlet,
    ThemeToggle,
    Wordmark,
  ],
  host: { '(keydown.escape)': 'closeNavigationOnEscape()' },
  templateUrl: './staff-layout.html',
  styleUrl: './staff-layout.scss',
})
export class StaffLayout {
  private readonly navButton = viewChild.required<ElementRef<HTMLButtonElement>>('navButton');
  protected readonly auth = inject(AuthService);
  protected readonly navigation = staffNavigation;
  protected readonly navigationOpen = signal(false);

  protected closeNavigationOnEscape(): void {
    if (this.navigationOpen()) {
      this.navigationOpen.set(false);
      this.navButton().nativeElement.focus();
    }
  }
}
