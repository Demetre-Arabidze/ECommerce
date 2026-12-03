import {
  Component,
  ElementRef,
  effect,
  inject,
  input,
  linkedSignal,
  output,
  viewChild,
} from '@angular/core';
import { AuthService } from '../../core/auth/auth.service';

@Component({
  selector: 'app-clear-shopping-list',
  template: `
    <button
      #trigger
      type="button"
      class="button button--secondary"
      [attr.aria-expanded]="confirming()"
      [disabled]="busy()"
      (click)="confirming.set(!confirming())"
    >
      Clear {{ listName() }}
    </button>
    @if (confirming()) {
      <div class="confirmation" role="group" aria-label="Confirm removal of all items">
        <p>Remove all items from your {{ listName() }}?</p>
        <button #cancel type="button" class="button button--secondary" (click)="close()">
          Cancel
        </button>
        <button
          type="button"
          class="button button--secondary remove"
          [disabled]="busy()"
          (click)="confirm()"
        >
          Remove all
        </button>
      </div>
    }
  `,
  styles: `
    :host {
      display: block;
    }

    .confirmation {
      display: flex;
      align-items: center;
      flex-wrap: wrap;
      gap: var(--space-2);
      margin-block-start: var(--space-2);
    }

    p {
      margin: 0;
    }

    .remove {
      color: var(--color-error);
    }
  `,
})
export class ClearShoppingList {
  readonly listName = input.required<'cart' | 'wishlist'>();
  readonly busy = input.required<boolean>();
  readonly confirmed = output<void>();
  protected readonly confirming = linkedSignal({
    source: inject(AuthService).user,
    computation: () => false,
  });
  private readonly trigger = viewChild.required<ElementRef<HTMLButtonElement>>('trigger');
  private readonly cancel = viewChild<ElementRef<HTMLButtonElement>>('cancel');

  constructor() {
    effect(() => this.cancel()?.nativeElement.focus());
  }

  protected close(): void {
    this.confirming.set(false);
    this.trigger().nativeElement.focus();
  }

  protected confirm(): void {
    if (!this.confirming() || this.busy()) return;
    this.close();
    this.confirmed.emit();
  }
}
