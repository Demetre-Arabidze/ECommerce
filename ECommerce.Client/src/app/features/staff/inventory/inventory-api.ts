import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { environment } from '../../../../environments/environment';
import { StockAdjustmentDto, StockChangeDto, StockDto, StockMovementDto } from './inventory.models';

@Injectable({ providedIn: 'root' })
export class InventoryApi {
  private readonly http = inject(HttpClient);
  private readonly url = environment.apiBaseUrl + '/inventory/';

  getStock(id: number) {
    return this.http.get<StockDto>(this.url + id);
  }

  getMovements(id: number) {
    return this.http.get<readonly StockMovementDto[]>(this.url + id + '/movements');
  }

  stockIn(id: number, request: StockChangeDto) {
    return this.http.post<StockMovementDto>(this.url + id + '/stock-in', request);
  }

  stockOut(id: number, request: StockChangeDto) {
    return this.http.post<StockMovementDto>(this.url + id + '/stock-out', request);
  }

  adjust(id: number, request: StockAdjustmentDto) {
    return this.http.put<StockMovementDto>(this.url + id + '/adjust', request);
  }
}
