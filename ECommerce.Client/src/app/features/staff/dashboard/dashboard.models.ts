export interface LowStockProductDto {
  readonly productId: number;
  readonly productName: string;
  readonly stock: number;
  readonly minimumStock: number;
  readonly isOutOfStock: boolean;
}

export interface DashboardDto {
  readonly totalProducts: number;
  readonly activeProducts: number;
  readonly inactiveProducts: number;
  readonly lowStockProducts: number;
  readonly outOfStockProducts: number;
  readonly totalCustomers: number;
  readonly totalOrders: number;
  readonly pendingOrders: number;
  readonly confirmedOrders: number;
  readonly processingOrders: number;
  readonly shippedOrders: number;
  readonly deliveredOrders: number;
  readonly cancelledOrders: number;
  readonly totalPaidSales: number;
  readonly lowStockItems: readonly LowStockProductDto[];
}
