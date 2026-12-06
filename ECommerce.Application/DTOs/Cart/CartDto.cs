namespace ECommerce.Application.DTOs.Cart
{
    public class CartDto
    {
        public int? Id { get; set; }

        public List<CartItemDto> Items { get; set; } = new();

        public long TotalItems => Items.Sum(i => (long)i.Quantity);

        public decimal Subtotal => Items.Sum(i => i.TotalPrice);

        public decimal DiscountAmount => Items.Sum(i => i.DiscountAmount);

        public decimal TotalPrice => Items.Sum(i => i.FinalTotalPrice);

        public string? CheckoutLimitMessage =>
            CommerceLimits.GetCartLimitMessage(Items.Select(i => ((long)i.Quantity, i.UnitPrice)));

        public bool CanCheckout => Items.Count > 0 && CheckoutLimitMessage is null && Items.All(i => i.IsAvailable);
    }
}
