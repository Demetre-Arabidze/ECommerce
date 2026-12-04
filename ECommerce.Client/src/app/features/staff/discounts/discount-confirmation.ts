import { Component, ElementRef, afterNextRender, input, output, viewChild } from '@angular/core';

@Component({
  selector: 'app-discount-confirmation',
  template: `
    <dialog
      #dialog
      aria-labelledby="discount-confirm-title"
      aria-describedby="discount-confirm-message"
      (cancel)="dismiss($event)"
    >
      <h2 id="discount-confirm-title">{{ title() }}</h2>
      <p id="discount-confirm-message">{{ message() }}</p>
      <div class="actions">
        <button #back class="button button--secondary" type="button" (click)="dismiss()">
          Go back
        </button>
        <button
          class="button"
          [class.button--secondary]="danger()"
          [class.danger]="danger()"
          type="button"
          (click)="confirm()"
        >
          {{ action() }}
        </button>
      </div>
    </dialog>
  `,
  styles: `
    dialog {
      box-sizing: border-box;
      inline-size: min(100% - 2rem, 30rem);
      max-block-size: calc(100% - 2rem);
      overflow: auto;
      overflow-wrap: anywhere;
      padding: var(--space-4);
      border: 1px solid var(--color-border);
      border-radius: var(--radius-panel);
      background: var(--color-surface);
      color: var(--color-text);
    }
    dialog[open] {
      display: grid;
      gap: var(--space-3);
    }
    dialog::backdrop {
      background: rgb(0 0 0 / 55%);
    }
    h2,
    p {
      margin: 0;
    }
    h2 {
      font-size: 1.25rem;
    }
    .actions {
      display: flex;
      flex-wrap: wrap;
      gap: var(--space-2);
    }
    .danger {
      color: var(--color-error);
    }
  `,
})
export class DiscountConfirmation {
  readonly title = input.required<string>();
  readonly message = input.required<string>();
  readonly action = input.required<string>();
  readonly danger = input(false);
  readonly confirmed = output<void>();
  readonly dismissed = output<void>();
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private readonly back = viewChild.required<ElementRef<HTMLButtonElement>>('back');

  constructor() {
    afterNextRender(() => {
      this.dialog().nativeElement.showModal();
      this.back().nativeElement.focus();
    });
  }

  protected dismiss(event?: Event): void {
    event?.preventDefault();
    this.dialog().nativeElement.close();
    this.dismissed.emit();
  }

  protected confirm(): void {
    this.dialog().nativeElement.close();
    this.confirmed.emit();
  }
}
