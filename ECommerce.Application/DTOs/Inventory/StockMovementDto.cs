using ECommerce.Domain.Enums;

namespace ECommerce.Application.DTOs.Inventory
{
    public class StockMovementDto
    {
        public int Id { get; set; }
        public int ProductId { get; set; }
        public StockMovementType Type { get; set; }
        public int QuantityChange { get; set; }
        public int PreviousStock { get; set; }
        public int NewStock { get; set; }
        public string? Reason { get; set; }
        public int? PerformedByUserId { get; set; }
        public DateTime CreatedAt { get; set; }
    }
}
