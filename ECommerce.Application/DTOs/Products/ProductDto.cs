using ECommerce.Application.DTOs.Discounts;
using ECommerce.Domain.Enums;

namespace ECommerce.Application.DTOs.Products
{
    public class ProductDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public decimal Price { get; set; }

        public int CategoryId { get; set; }
        public string CategoryName { get; set; } = string.Empty;

        public string? Brand { get; set; }
        public string? PrimaryImageUrl { get; set; }
        public int Stock { get; set; }
        public int MinimumStock { get; set; }

        public decimal AverageRating { get; set; }
        public int ReviewCount { get; set; }

        public ProductStatus Status { get; set; }

        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }

        public List<ProductSpecificationDto> Specifications { get; set; } = new();
        public ProductPricingDto Pricing { get; set; } = new();

    }
}
