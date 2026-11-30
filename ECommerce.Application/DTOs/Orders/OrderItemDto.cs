namespace ECommerce.Application.DTOs.Orders
{
    public class OrderItemDto
    {
        public int Id { get; set; }

        public int ProductId { get; set; }

        public string ProductName { get; set; } = string.Empty;

        public decimal UnitPrice { get; set; }

        public int Quantity { get; set; }

        public decimal TotalPrice { get; set; }

        public decimal DiscountAmount { get; set; }

        public string? DiscountName { get; set; }

        public decimal FinalTotalPrice => TotalPrice - DiscountAmount;
    }
}
