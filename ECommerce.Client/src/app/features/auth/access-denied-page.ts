import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ContentState } from '../../shared/ui/content-state/content-state';
import { PageHeading } from '../../shared/ui/page-heading/page-heading';

@Component({
  selector: 'app-access-denied-page',
  imports: [ContentState, PageHeading, RouterLink],
  template: `
    <app-page-heading title="Access denied" />
    <app-content-state
      kind="error"
      title="This account doesn't have permission to open that page."
    />
    <a class="button" routerLink="/">Back to storefront</a>
  `,
  styles: `
    :host {
      display: grid;
      max-width: 44rem;
      margin-inline: auto;
      justify-items: start;
      gap: var(--space-6);
    }
  `,
})
export class AccessDeniedPage {}
