using ECommerce.Domain.Enums;
using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.DTOs.Discounts
{
    public class SaveDiscountDto
    {
        [Required]
        [MaxLength(150)]    
        public string Name { get; set; } = string.Empty;

        [MaxLength(500)]
        public string? Description { get; set; }

        [EnumDataType(typeof(DiscountType))]
        public DiscountType Type { get; set; }

        public decimal Value { get; set; }

        [Range(1, int.MaxValue)]
        public int? ProductId { get; set; }

        [Range(1, int.MaxValue)]
        public int? CategoryId { get; set; }

        [Required]
        public DateTimeOffset? StartDate { get; set; }

        [Required]
        public DateTimeOffset? EndDate { get; set; }

        public bool IsActive { get; set; } = true;
    }
}
