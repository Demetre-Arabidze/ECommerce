namespace ECommerce.Application.DTOs.Dashboard
{
    public class DashboardDto
    {
        // PRODUCTS
        public int TotalProducts { get; set; }

        public int ActiveProducts { get; set; }

        public int InactiveProducts { get; set; }

        public int LowStockProducts { get; set; }

        public int OutOfStockProducts { get; set; }

        // CUSTOMERS
        public int TotalCustomers { get; set; }

        // ORDERS
        public int TotalOrders { get; set; }

        public int PendingOrders { get; set; }

        public int ConfirmedOrders { get; set; }

        public int ProcessingOrders { get; set; }

        public int ShippedOrders { get; set; }

        public int DeliveredOrders { get; set; }

        public int CancelledOrders { get; set; }

        // FINANCIAL STATISTICS
        public decimal TotalPaidSales { get; set; }

        // LOW STOCK PREVIEW
        public List<LowStockProductDto> LowStockItems { get; set; } = new();
    }
}
