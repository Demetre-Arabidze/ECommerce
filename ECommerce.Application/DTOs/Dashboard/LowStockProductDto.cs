namespace ECommerce.Application.DTOs.Dashboard
{
    public class LowStockProductDto
    {
        public int ProductId { get; set; }

        public string ProductName { get; set; } = string.Empty;

        public int Stock { get; set; }

        public int MinimumStock { get; set; }

        public bool IsOutOfStock => Stock == 0;
    }
}
