using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.DTOs.Products
{
    public class AddProductSpecificationDto
    {
        [Required]
        [StringLength(100, MinimumLength = 1)]
        public string Name { get; set; } = string.Empty;

        [Required]
        [StringLength(500, MinimumLength = 1)]
        public string Value { get; set; } = string.Empty;
    }
}
