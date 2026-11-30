namespace ECommerce.Application.DTOs.Products
{
    public class ProductSpecificationDto
    {
        public int Id { get; set; }
        public int ProductId { get; set; }

        public string Name { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
    }
}
