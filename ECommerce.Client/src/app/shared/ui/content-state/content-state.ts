import { Component, input } from '@angular/core';
import { LucideCircleAlert, LucideLayers3 } from '@lucide/angular';

@Component({
  selector: 'app-content-state',
  imports: [LucideCircleAlert, LucideLayers3],
  template: `
    <div class="state">
      @switch (kind()) {
        @case ('loading') {
          <span class="spinner" aria-hidden="true"></span>
        }
        @case ('error') {
          <svg lucideCircleAlert class="state-icon error" aria-hidden="true"></svg>
        }
        @case ('empty') {
          <svg lucideLayers3 class="state-icon" aria-hidden="true"></svg>
        }
      }
      <div class="copy" [attr.role]="kind() === 'error' ? 'alert' : 'status'">
        <p class="title">{{ title() }}</p>
        @if (description(); as text) {
          <p class="description">{{ text }}</p>
        }
      </div>
      <ng-content />
    </div>
  `,
  styleUrl: './content-state.scss',
})
export class ContentState {
  readonly kind = input.required<'loading' | 'empty' | 'error'>();
  readonly title = input.required<string>();
  readonly description = input<string>();
}
