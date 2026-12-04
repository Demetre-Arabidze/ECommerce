import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { map } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { DashboardDto, LowStockProductDto } from './dashboard.models';

const counts = [
  'totalProducts',
  'activeProducts',
  'inactiveProducts',
  'lowStockProducts',
  'outOfStockProducts',
  'totalCustomers',
  'totalOrders',
  'pendingOrders',
  'confirmedOrders',
  'processingOrders',
  'shippedOrders',
  'deliveredOrders',
  'cancelledOrders',
] as const satisfies readonly (keyof DashboardDto)[];

function record(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function count(value: unknown): value is number {
  return typeof value === 'number' && Number.isSafeInteger(value) && value >= 0;
}

function stockItem(value: unknown): value is LowStockProductDto {
  return (
    record(value) &&
    count(value['productId']) &&
    value['productId'] > 0 &&
    typeof value['productName'] === 'string' &&
    value['productName'].trim().length > 0 &&
    count(value['stock']) &&
    count(value['minimumStock']) &&
    value['isOutOfStock'] === (value['stock'] === 0)
  );
}

function summary(value: unknown): value is DashboardDto {
  return (
    record(value) &&
    counts.every((field) => count(value[field])) &&
    typeof value['totalPaidSales'] === 'number' &&
    Number.isFinite(value['totalPaidSales']) &&
    value['totalPaidSales'] >= 0 &&
    Array.isArray(value['lowStockItems']) &&
    value['lowStockItems'].every(stockItem)
  );
}

@Injectable({ providedIn: 'root' })
export class DashboardApi {
  private readonly http = inject(HttpClient);

  getSummary() {
    return this.http.get<unknown>(environment.apiBaseUrl + '/dashboard/summary').pipe(
      map((data) => {
        if (!summary(data)) {
          throw new HttpErrorResponse({
            status: 200,
            error: { Message: 'The API returned an incomplete or invalid dashboard summary.' },
          });
        }
        return data;
      }),
    );
  }
}
