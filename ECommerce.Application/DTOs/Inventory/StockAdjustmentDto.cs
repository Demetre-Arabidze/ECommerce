using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.DTOs.Inventory
{
    public class StockAdjustmentDto
    {
        [Range(0, int.MaxValue)]
        public int NewStock { get; set; }

        [Required]
        [MaxLength(500)]
        public string Reason { get; set; } = string.Empty;
    }
}
