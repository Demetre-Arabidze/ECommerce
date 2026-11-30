using ECommerce.Domain.Enums;

namespace ECommerce.Application.DTOs.Discounts
{
    public class DiscountDto
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public string? Description { get; set; }

        public DiscountType Type { get; set; }

        public decimal Value { get; set; }

        public int? ProductId { get; set; }

        public string? ProductName { get; set; }

        public int? CategoryId { get; set; }

        public string? CategoryName { get; set; }

        public DateTime StartDate { get; set; }

        public DateTime EndDate { get; set; }

        public bool IsActive { get; set; }

        public DateTime CreatedAt { get; set; }
    }
}
