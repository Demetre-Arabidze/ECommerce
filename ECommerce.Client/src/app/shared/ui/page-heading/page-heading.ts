import { Component, input } from '@angular/core';

@Component({
  selector: 'app-page-heading',
  template: `
    <h1>{{ title() }}</h1>
    @if (description(); as text) {
      <p>{{ text }}</p>
    }
  `,
  styles: `
    :host {
      display: block;
    }

    h1 {
      margin: 0;
      font-size: var(--font-size-heading);
      letter-spacing: -0.04em;
      line-height: 1.15;
    }

    p {
      max-width: 60ch;
      margin: var(--space-3) 0 0;
      color: var(--color-muted);
    }
  `,
})
export class PageHeading {
  readonly title = input.required<string>();
  readonly description = input<string>();
}
