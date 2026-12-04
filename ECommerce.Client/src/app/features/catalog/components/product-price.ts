import { Component, Pipe, PipeTransform, input } from '@angular/core';
import { ProductPricingDto } from '../product.models';

const amountFormat = new Intl.NumberFormat('en', {
  minimumFractionDigits: 2,
  maximumFractionDigits: 2,
});
const integerFormat = new Intl.NumberFormat('en');

@Pipe({ name: 'gelPrice' })
export class GelPrice implements PipeTransform {
  transform(amount: number | `${number}`): string {
    if (typeof amount === 'number') return amountFormat.format(amount) + '\u00a0₾';
    const [whole, fraction = ''] = amount.split('.');
    return integerFormat.format(BigInt(whole)) + '.' + fraction.padEnd(2, '0') + '\u00a0₾';
  }
}

@Component({
  selector: 'app-product-price',
  imports: [GelPrice],
  template: `
    <div class="prices">
      <strong
        ><span class="visually-hidden">Current price </span
        >{{ pricing().finalPrice | gelPrice }}</strong
      >
      @if (pricing().hasDiscount) {
        <s
          ><span class="visually-hidden">Original price </span
          >{{ pricing().originalPrice | gelPrice }}</s
        >
      }
    </div>
  `,
  styles: `
    .prices {
      display: flex;
      align-items: baseline;
      flex-wrap: wrap;
      gap: var(--space-1) var(--space-2);
      font-variant-numeric: tabular-nums;
    }

    strong {
      font-size: var(--product-price-size, 1.25rem);
      font-weight: 750;
      letter-spacing: -0.035em;
    }

    s {
      color: var(--color-muted);
      font-size: var(--font-size-small);
    }
  `,
})
export class ProductPrice {
  readonly pricing = input.required<ProductPricingDto>();
}
