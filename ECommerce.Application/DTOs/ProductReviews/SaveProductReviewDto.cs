using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.DTOs.ProductReviews
{
    public class SaveProductReviewDto
    {
        [Range(1, 5)]
        public int Rating { get; set; }

        [MaxLength(150)]
        public string? Title { get; set; }

        [Required]
        [MaxLength(2000)]
        public string Comment { get; set; } = string.Empty;
    }
}
