using ECommerce.Application.DTOs.Discounts;

namespace ECommerce.Application.DTOs.Wishlist
{
    public class WishlistItemDto
    {
        public int Id { get; set; }

        public int ProductId { get; set; }

        public string ProductName { get; set; } = string.Empty;

        public string? ImageUrl { get; set; }

        public string? Brand { get; set; }

        public decimal Price { get; set; }

        public ProductPricingDto Pricing { get; set; } = new();

        public bool IsInStock { get; set; }

        public bool IsActive { get; set; }

        public DateTime AddedAt { get; set; }
    }
}
