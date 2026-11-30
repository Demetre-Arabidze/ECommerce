using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.DTOs.Inventory
{
    public class StockChangeDto
    {
        [Range(1, int.MaxValue)]
        public int Quantity { get; set; }

        [Required]
        [MaxLength(500)]
        public string Reason { get; set; } = string.Empty;
    }
}
