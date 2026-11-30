using ECommerce.Application.Contracts.Queries;
using ECommerce.Application.DTOs.Dashboard;
using ECommerce.Domain.Enums;
using ECommerce.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Infrastructure.Queries
{
    public class AdminDashboardQuery : IAdminDashboardQuery
    {
        private readonly ApplicationDbContext _context;

        public AdminDashboardQuery(
            ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<DashboardDto> GetSummaryAsync()
        {
            var dashboard = new DashboardDto();

            // =============================
            // PRODUCT STATISTICS
            // =============================

            var productCounts = await _context.Products
                .AsNoTracking()
                .GroupBy(p => p.Status)
                .Select(g => new
                {
                    Status = g.Key,
                    Count = g.Count()
                })
                .ToDictionaryAsync(
                    x => x.Status,
                    x => x.Count);

            dashboard.TotalProducts =
                productCounts.Values.Sum();

            dashboard.ActiveProducts =
                productCounts.GetValueOrDefault(
                    ProductStatus.Active);

            dashboard.InactiveProducts =
                productCounts.GetValueOrDefault(
                    ProductStatus.Inactive);

            // =============================
            // INVENTORY STATISTICS
            // =============================

            var activeProducts = _context.Products
                .AsNoTracking()
                .Where(p => p.Status == ProductStatus.Active);

            var lowStockProducts = activeProducts
                .Where(p => p.Stock <= p.MinimumStock);

            dashboard.LowStockProducts =
                await lowStockProducts.CountAsync();

            dashboard.OutOfStockProducts =
                await activeProducts.CountAsync(
                    p => p.Stock == 0);

            // =============================
            // CUSTOMER STATISTICS
            // =============================

            dashboard.TotalCustomers = await (
                from userRole in _context.UserRoles
                join role in _context.Roles
                    on userRole.RoleId equals role.Id
                where role.NormalizedName == "CUSTOMER"
                select userRole.UserId
            )
            .Distinct()
            .CountAsync();

            // =============================
            // ORDER STATISTICS
            // =============================

            var orderCounts = await _context.Orders
                .AsNoTracking()
                .GroupBy(o => o.Status)
                .Select(g => new
                {
                    Status = g.Key,
                    Count = g.Count()
                })
                .ToDictionaryAsync(
                    x => x.Status,
                    x => x.Count);

            dashboard.TotalOrders =
                orderCounts.Values.Sum();

            dashboard.PendingOrders =
                orderCounts.GetValueOrDefault(
                    OrderStatus.Pending);

            dashboard.ConfirmedOrders =
                orderCounts.GetValueOrDefault(
                    OrderStatus.Confirmed);

            dashboard.ProcessingOrders =
                orderCounts.GetValueOrDefault(
                    OrderStatus.Processing);

            dashboard.ShippedOrders =
                orderCounts.GetValueOrDefault(
                    OrderStatus.Shipped);

            dashboard.DeliveredOrders =
                orderCounts.GetValueOrDefault(
                    OrderStatus.Delivered);

            dashboard.CancelledOrders =
                orderCounts.GetValueOrDefault(
                    OrderStatus.Cancelled);

            // =============================
            // FINANCIAL STATISTICS
            // =============================

            dashboard.TotalPaidSales = await _context.Orders
                .AsNoTracking()
                .Where(o =>
                    o.PaymentStatus == PaymentStatus.Paid &&
                    o.Status != OrderStatus.Cancelled)
                .SumAsync(o => (decimal?)o.TotalAmount)
                ?? 0m;

            // =============================
            // LOW STOCK PRODUCTS PREVIEW
            // =============================

            dashboard.LowStockItems = await lowStockProducts
                .OrderBy(p => p.Stock)
                .ThenBy(p => p.Id)
                .Take(10)
                .Select(p => new LowStockProductDto
                {
                    ProductId = p.Id,
                    ProductName = p.Name,
                    Stock = p.Stock,
                    MinimumStock = p.MinimumStock
                })
                .ToListAsync();

            return dashboard;
        }
    }
}
