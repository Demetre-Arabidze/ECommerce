namespace ECommerce.Application.DTOs.Cart
{
    public class CartDto
    {
        public int? Id { get; set; }

        public List<CartItemDto> Items { get; set; } = new();

        public int TotalItems => Items.Sum(i => i.Quantity);

        public decimal Subtotal => Items.Sum(i => i.TotalPrice);

        public decimal DiscountAmount => Items.Sum(i => i.DiscountAmount);

        public decimal TotalPrice => Items.Sum(i => i.FinalTotalPrice);

        public bool CanCheckout => Items.Count > 0 && Items.All(i => i.IsAvailable);
    }
}