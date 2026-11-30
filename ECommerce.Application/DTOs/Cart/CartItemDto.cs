namespace ECommerce.Application.DTOs.Cart
{
    public class CartItemDto
    {
        public int Id { get; set; }

        public int ProductId { get; set; }

        public string ProductName { get; set; } = string.Empty;

        public string? ImageUrl { get; set; }

        public decimal UnitPrice { get; set; }

        public int Quantity { get; set; }

        public int AvailableStock { get; set; }

        public bool IsAvailable { get; set; }

        public decimal TotalPrice => UnitPrice * Quantity;

        public decimal UnitDiscountAmount { get; set; }

        public string? DiscountName { get; set; }

        public decimal FinalUnitPrice => UnitPrice - UnitDiscountAmount;

        public decimal DiscountAmount => UnitDiscountAmount * Quantity;

        public decimal FinalTotalPrice => FinalUnitPrice * Quantity;

        public bool HasDiscount => UnitDiscountAmount > 0;
    }
}