using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.DTOs.Cart
{
    public class AddCartItemDto
    {
        [Range(1, int.MaxValue)]
        public int ProductId { get; set; }

        [Range(1, CommerceLimits.MaxUnitsPerProduct)]
        public int Quantity { get; set; }
    }
}
