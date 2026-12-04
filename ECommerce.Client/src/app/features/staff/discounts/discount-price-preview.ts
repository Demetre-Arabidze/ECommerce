import { Component, computed, input } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { GelPrice } from '../../catalog/components/product-price';
import { pricePreview } from './discount-money';
import { DiscountType } from './discount.models';

@Component({
  selector: 'app-discount-price-preview',
  imports: [GelPrice, ReactiveFormsModule],
  template: `
    <section class="panel" aria-labelledby="discount-preview-title">
      <h2 id="discount-preview-title">Illustrative price preview</h2>
      <label class="field">
        Original unit price (GEL)
        <input type="text" inputmode="decimal" maxlength="19" [formControl]="original" />
      </label>
      @if (preview(); as result) {
        <dl class="preview" aria-live="polite">
          <div>
            <dt>Savings per unit</dt>
            <dd>{{ result.savings | gelPrice }}</dd>
          </div>
          <div>
            <dt>Illustrative price</dt>
            <dd>{{ result.final | gelPrice }}</dd>
          </div>
        </dl>
      } @else {
        <p class="muted">Enter a valid original price and discount value to see the result.</p>
      }
      <p class="muted">
        This preview uses one discount. Eligible promotions do not stack. The server chooses the
        greatest savings, with the lowest discount ID winning a tie.
      </p>
    </section>
  `,
  styleUrl: './discount-price-preview.scss',
})
export class DiscountPricePreview {
  readonly type = input.required<DiscountType>();
  readonly value = input.required<string>();
  protected readonly original = new FormControl('', { nonNullable: true });
  private readonly originalValue = toSignal(this.original.valueChanges, { initialValue: '' });
  protected readonly preview = computed(() =>
    pricePreview(this.originalValue(), this.value(), this.type()),
  );
}
