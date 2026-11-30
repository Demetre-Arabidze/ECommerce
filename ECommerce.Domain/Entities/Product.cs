using ECommerce.Domain.Enums;

namespace ECommerce.Domain.Entities
{
    public class Product
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        public decimal Price { get; set; }

        public int CategoryId { get; set; }

        public Category Category { get; set; } = null!;

        public string? Brand { get; set; }

        public int Stock { get; set; }

        public int MinimumStock { get; set; }

        public ProductStatus Status { get; set; }
            = ProductStatus.Active;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime? UpdatedAt { get; set; }

        public ICollection<ProductImage> Images { get; set; }
            = new List<ProductImage>();

        public ICollection<ProductSpecification> Specifications { get; set; }
            = new List<ProductSpecification>();

        public ICollection<StockMovement> StockMovements { get; set; }
    = new List<StockMovement>();
    }
}
