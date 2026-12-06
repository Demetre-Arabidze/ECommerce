using ECommerce.Domain.Enums;
using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.DTOs.Products
{
    public class UpdateProductDto : CreateProductDto
    {
        [EnumDataType(typeof(ProductStatus))]
        public ProductStatus Status { get; set; }

        public List<ProductImageDto> Images { get; set; } = new();
    }
}
