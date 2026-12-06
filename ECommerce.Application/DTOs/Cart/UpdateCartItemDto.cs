using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.DTOs.Cart
{
    public class UpdateCartItemDto
    {
        [Range(1, CommerceLimits.MaxUnitsPerProduct)]
        public int Quantity { get; set; }
    }
}
