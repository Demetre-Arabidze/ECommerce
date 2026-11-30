using ECommerce.Domain.Enums;

namespace ECommerce.Domain.Entities
{
    public class Discount
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public string? Description { get; set; }

        public DiscountType Type { get; set; }

        public decimal Value { get; set; }

        public int? ProductId { get; set; }

        public Product? Product { get; set; }

        public int? CategoryId { get; set; }

        public Category? Category { get; set; }

        public DateTime StartDate { get; set; }

        public DateTime EndDate { get; set; }

        public bool IsActive { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
