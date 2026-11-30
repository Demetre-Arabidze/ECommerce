using ECommerce.Domain.Enums;

namespace ECommerce.Domain.Entities
{
    public class StockMovement
    {
        public int Id { get; set; }

        public int ProductId { get; set; }

        public Product Product { get; set; } = null!;

        public StockMovementType Type { get; set; }

        // Signed quantity: positive for added stock,
        // negative for removed stock.
        public int QuantityChange { get; set; }

        public int PreviousStock { get; set; }

        public int NewStock { get; set; }

        public string? Reason { get; set; }

        // The user who performed the action.
        // Null can represent an automated system operation.
        public int? PerformedByUserId { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
