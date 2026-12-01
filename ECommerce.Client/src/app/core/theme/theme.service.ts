import { DestroyRef, DOCUMENT, Injectable, computed, effect, inject, signal } from '@angular/core';

export type Theme = 'light' | 'dark';

const storageKey = 'nexora-theme';

@Injectable({ providedIn: 'root' })
export class ThemeService {
  private readonly document = inject(DOCUMENT);
  private readonly window = this.document.defaultView;
  private readonly systemPreference = this.window?.matchMedia?.('(prefers-color-scheme: dark)');
  private readonly systemTheme = signal<Theme>(this.systemPreference?.matches ? 'dark' : 'light');
  private readonly userTheme = signal(this.readSavedTheme());

  readonly theme = computed(() => this.userTheme() ?? this.systemTheme());

  constructor() {
    const updateSystemTheme = () => {
      this.systemTheme.set(this.systemPreference?.matches ? 'dark' : 'light');
    };
    this.systemPreference?.addEventListener('change', updateSystemTheme);
    inject(DestroyRef).onDestroy(() => {
      this.systemPreference?.removeEventListener('change', updateSystemTheme);
    });

    effect(() => this.document.documentElement.setAttribute('data-theme', this.theme()));
  }

  toggle(): void {
    const theme = this.theme() === 'dark' ? 'light' : 'dark';
    this.userTheme.set(theme);
    try {
      this.window?.localStorage.setItem(storageKey, theme);
    } catch {
      // The current tab can still change theme when storage is unavailable.
    }
  }

  private readSavedTheme(): Theme | null {
    try {
      const saved = this.window?.localStorage.getItem(storageKey);
      return saved === 'light' || saved === 'dark' ? saved : null;
    } catch {
      return null;
    }
  }
}
