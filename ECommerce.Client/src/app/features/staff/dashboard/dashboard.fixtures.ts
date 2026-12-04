import { environment } from '../../../../environments/environment';
import { DashboardDto } from './dashboard.models';

export const dashboardUrl = environment.apiBaseUrl + '/dashboard/summary';

export const emptyDashboard: DashboardDto = {
  totalProducts: 0,
  activeProducts: 0,
  inactiveProducts: 0,
  lowStockProducts: 0,
  outOfStockProducts: 0,
  totalCustomers: 0,
  totalOrders: 0,
  pendingOrders: 0,
  confirmedOrders: 0,
  processingOrders: 0,
  shippedOrders: 0,
  deliveredOrders: 0,
  cancelledOrders: 0,
  totalPaidSales: 0,
  lowStockItems: [],
};
