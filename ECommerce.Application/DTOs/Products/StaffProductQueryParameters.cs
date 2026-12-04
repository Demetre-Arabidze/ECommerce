using ECommerce.Domain.Enums;
using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.DTOs.Products
{
    public class StaffProductQueryParameters : ProductQueryParameters
    {
        [EnumDataType(typeof(ProductStatus))]
        public ProductStatus? Status { get; set; }
    }
}
