import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, input } from '@angular/core';
import { StockMovementDto, StockMovementType } from './inventory.models';

@Component({
  selector: 'app-stock-movement-history',
  imports: [DatePipe, DecimalPipe],
  templateUrl: './stock-movement-history.html',
  styleUrl: './stock-movement-history.scss',
})
export class StockMovementHistory {
  readonly movements = input.required<readonly StockMovementDto[]>();
  protected readonly labels: Readonly<Record<StockMovementType, string>> = {
    [StockMovementType.StockIn]: 'Stock in',
    [StockMovementType.StockOut]: 'Stock out',
    [StockMovementType.OrderPlaced]: 'Order placed',
    [StockMovementType.OrderCancelled]: 'Order cancelled',
    [StockMovementType.Adjustment]: 'Adjustment',
  };

  protected automated(type: StockMovementType): boolean {
    return type === StockMovementType.OrderPlaced || type === StockMovementType.OrderCancelled;
  }

  protected utc(value: string): string {
    // SQL Server can return UTC values without an offset after materialization.
    return /(?:z|[+-]\d\d:\d\d)$/i.test(value) ? value : value + 'Z';
  }
}
