import { Component, input } from '@angular/core';
import { StaffWriteFeedback } from './staff-resource';

@Component({
  selector: 'app-staff-feedback',
  template: `
    @if (feedback(); as result) {
      @if (result.status === 'success') {
        <p role="status">{{ result.message }}</p>
      } @else {
        <div role="alert">
          @if (result.uncertain) {
            <p>
              The change could not be confirmed. Check the latest server data before trying again.
            </p>
          }
          <p>{{ result.error.message }}</p>
          @for (message of fieldErrors(result.error.fieldErrors); track $index) {
            <p>{{ message }}</p>
          }
        </div>
      }
    }
  `,
  styles: `
    :host {
      display: block;
    }
    :host:empty {
      display: none;
    }
    [role] {
      margin: 0;
      padding: var(--space-2) var(--space-3);
      border-inline-start: 3px solid currentColor;
      background: var(--color-surface);
      overflow-wrap: anywhere;
    }
    [role='status'] {
      color: var(--color-success);
    }
    [role='alert'] {
      color: var(--color-error);
    }
    p {
      margin: 0;
    }
    p + p {
      margin-block-start: var(--space-1);
    }
  `,
})
export class StaffFeedback {
  readonly feedback = input<StaffWriteFeedback | null>(null);
  protected fieldErrors(fields: Readonly<Record<string, readonly string[]>>) {
    return Object.values(fields).flat();
  }
}
