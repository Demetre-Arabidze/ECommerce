using ECommerce.Domain.Enums;
using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.DTOs.Products
{
    public class UpdateProductDto
    {
        [Required]
        [StringLength(200, MinimumLength = 2)]
        public string Name { get; set; } = string.Empty;

        [MaxLength(2000)]
        public string? Description { get; set; }

        [Range(typeof(decimal), "0.01", "999999999.99")]
        public decimal Price { get; set; }

        [Range(1, int.MaxValue)]
        public int CategoryId { get; set; }

        [MaxLength(100)]
        public string? Brand { get; set; }

        [Range(0, int.MaxValue)]
        public int MinimumStock { get; set; }

        [EnumDataType(typeof(ProductStatus))]
        public ProductStatus Status { get; set; }

        public List<ProductImageDto> Images { get; set; } = new();
    }
}
