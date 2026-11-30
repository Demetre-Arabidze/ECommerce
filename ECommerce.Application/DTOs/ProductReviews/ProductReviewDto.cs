namespace ECommerce.Application.DTOs.ProductReviews
{
    public class ProductReviewDto
    {
        public int Id { get; set; }

        public int ProductId { get; set; }

        public int Rating { get; set; }

        public string? Title { get; set; }

        public string Comment { get; set; } = string.Empty;

        public bool IsVerifiedPurchase { get; set; }

        public DateTime CreatedAt { get; set; }

        public DateTime? UpdatedAt { get; set; }
    }
}
