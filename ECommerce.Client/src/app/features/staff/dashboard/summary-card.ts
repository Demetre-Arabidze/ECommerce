import { DecimalPipe } from '@angular/common';
import { Component, input } from '@angular/core';

@Component({
  selector: 'app-dashboard-summary-card',
  imports: [DecimalPipe],
  template: `
    <div class="label">
      <ng-content />
      <h3>{{ label() }}</h3>
    </div>
    @let metric = value();
    <p>{{ typeof metric === 'number' ? (metric | number) : metric }}</p>
    @if (detail(); as text) {
      <span>{{ text }}</span>
    }
  `,
  styleUrl: './summary-card.scss',
  host: {
    '[class.emphasis]': 'tone() === "emphasis"',
    '[class.warning]': 'tone() === "warning"',
    '[class.danger]': 'tone() === "danger"',
  },
})
export class SummaryCard {
  readonly label = input.required<string>();
  readonly value = input.required<string | number>();
  readonly detail = input<string>();
  readonly tone = input<'neutral' | 'emphasis' | 'warning' | 'danger'>('neutral');
}
