namespace ECommerce.Application.DTOs.Discounts
{
    public class ProductPricingDto
    {
        public decimal OriginalPrice { get; set; }

        public decimal FinalPrice { get; set; }

        public decimal DiscountAmount { get; set; }

        public int? DiscountId { get; set; }

        public string? DiscountName { get; set; }

        public bool HasDiscount => DiscountAmount > 0;
    }
}
