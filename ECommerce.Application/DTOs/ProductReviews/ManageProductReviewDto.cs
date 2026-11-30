namespace ECommerce.Application.DTOs.ProductReviews
{
    public class ManageProductReviewDto : ProductReviewDto
    {
        public int UserId { get; set; }

        public bool IsHidden { get; set; }
    }
}
