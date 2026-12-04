import { Component, ElementRef, afterNextRender, input, output, viewChild } from '@angular/core';

@Component({
  selector: 'app-staff-confirm',
  template: `
    <div role="group" [attr.aria-label]="message()" (keydown.escape)="!busy() && cancelled.emit()">
      <p>{{ message() }}</p>
      <div class="buttons">
        <button
          #cancel
          type="button"
          class="button button--secondary"
          [disabled]="busy()"
          (click)="cancelled.emit()"
        >
          Cancel
        </button>
        <button
          type="button"
          class="button button--secondary danger"
          [disabled]="busy()"
          (click)="confirmed.emit()"
        >
          {{ action() }}
        </button>
      </div>
    </div>
  `,
  styles: `
    :host {
      display: block;
    }
    [role] {
      display: grid;
      gap: var(--space-2);
      padding: var(--space-3);
      border: 1px solid var(--color-border);
      border-radius: var(--radius-control);
    }
    p {
      margin: 0;
      overflow-wrap: anywhere;
    }
    .buttons {
      display: flex;
      flex-wrap: wrap;
      gap: var(--space-2);
    }
    .danger {
      color: var(--color-error);
    }
  `,
})
export class StaffConfirm {
  readonly message = input.required<string>();
  readonly action = input.required<string>();
  readonly busy = input(false);
  readonly confirmed = output<void>();
  readonly cancelled = output<void>();
  private readonly cancel = viewChild.required<ElementRef<HTMLButtonElement>>('cancel');

  constructor() {
    afterNextRender(() => this.cancel().nativeElement.focus());
  }
}
