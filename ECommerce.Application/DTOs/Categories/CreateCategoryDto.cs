using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.DTOs.Categories
{
    public class CreateCategoryDto
    {
        private string? _imageUrl;

        [Required]
        [StringLength(100, MinimumLength = 2)]
        public string Name { get; set; } = string.Empty;

        [MaxLength(500)]
        public string? Description { get; set; }

        [MaxLength(500, ErrorMessage = "Category image URL cannot exceed {1} characters.")]
        [Url]
        public string? ImageUrl
        {
            get => _imageUrl;
            set => _imageUrl = value?.Trim();
        }

        public int? ParentId { get; set; }
    }
}
