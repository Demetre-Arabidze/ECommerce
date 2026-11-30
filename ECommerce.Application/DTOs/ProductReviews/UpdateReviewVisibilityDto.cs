using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.DTOs.ProductReviews
{
    public class UpdateReviewVisibilityDto
    {
        [Required]
        public bool? IsHidden { get; set; }
    }
}
