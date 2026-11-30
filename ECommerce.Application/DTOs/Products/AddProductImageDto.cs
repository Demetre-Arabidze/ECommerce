using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.DTOs.Products
{
    public class AddProductImageDto
    {
        [Required]
        [Url]
        [MaxLength(2048)]
        public string ImageUrl { get; set; } = string.Empty;

        [Range(0, int.MaxValue)]
        public int DisplayOrder { get; set; }
    }
}
