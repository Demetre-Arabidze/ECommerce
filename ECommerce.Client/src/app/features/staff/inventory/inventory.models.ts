export interface StockDto {
  readonly productId: number;
  readonly stock: number;
  readonly minimumStock: number;
  readonly isLowStock: boolean;
}

export interface StockChangeDto {
  readonly quantity: number;
  readonly reason: string;
}

export interface StockAdjustmentDto {
  readonly newStock: number;
  readonly reason: string;
}

export enum StockMovementType {
  StockIn = 1,
  StockOut = 2,
  OrderPlaced = 3,
  OrderCancelled = 4,
  Adjustment = 5,
}

export interface StockMovementDto {
  readonly id: number;
  readonly productId: number;
  readonly type: StockMovementType;
  readonly quantityChange: number;
  readonly previousStock: number;
  readonly newStock: number;
  readonly reason: string | null;
  readonly performedByUserId: number | null;
  readonly createdAt: string;
}

export type StockOperation =
  | { readonly kind: 'in' | 'out'; readonly request: StockChangeDto }
  | { readonly kind: 'adjust'; readonly request: StockAdjustmentDto };
