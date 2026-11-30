using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.DTOs.Categories
{
    public class UpdateCategoryDto
    {
        [Required]
        [StringLength(100, MinimumLength = 2)]
        public string Name { get; set; } = string.Empty;

        [MaxLength(500)]
        public string? Description { get; set; }

        [MaxLength(2048)]
        [Url]
        public string? ImageUrl { get; set; }

        public int? ParentId { get; set; }
    }
}
