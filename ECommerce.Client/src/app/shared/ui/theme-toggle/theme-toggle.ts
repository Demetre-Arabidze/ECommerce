import { Component, inject } from '@angular/core';
import { LucideMoon, LucideSun } from '@lucide/angular';
import { ThemeService } from '../../../core/theme/theme.service';

@Component({
  selector: 'app-theme-toggle',
  imports: [LucideMoon, LucideSun],
  template: `
    <button
      class="icon-button"
      type="button"
      aria-label="Dark theme"
      [attr.aria-pressed]="themeService.theme() === 'dark'"
      (click)="themeService.toggle()"
    >
      @if (themeService.theme() === 'dark') {
        <svg lucideSun aria-hidden="true"></svg>
      } @else {
        <svg lucideMoon aria-hidden="true"></svg>
      }
    </button>
  `,
})
export class ThemeToggle {
  protected readonly themeService = inject(ThemeService);
}
