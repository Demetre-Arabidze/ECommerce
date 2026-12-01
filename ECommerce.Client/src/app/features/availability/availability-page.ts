import { Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ContentState } from '../../shared/ui/content-state/content-state';
import { PageHeading } from '../../shared/ui/page-heading/page-heading';

@Component({
  selector: 'app-availability-page',
  imports: [ContentState, PageHeading, RouterLink],
  template: `
    <app-page-heading [title]="heading()" />
    <app-content-state kind="empty" [title]="status() ?? 'Coming soon'" [description]="message()" />
    @if (storefront()) {
      <a routerLink="/">Back to storefront</a>
    }
  `,
  styles: `
    :host {
      display: grid;
      justify-items: start;
      gap: var(--space-6);
    }

    app-content-state {
      width: min(100%, 44rem);
    }
  `,
})
export class AvailabilityPage {
  readonly heading = input.required<string>();
  readonly message = input.required<string>();
  readonly status = input<string>();
  readonly storefront = input<boolean>();
}
