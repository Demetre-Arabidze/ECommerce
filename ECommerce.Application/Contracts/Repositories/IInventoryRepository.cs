using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;

namespace ECommerce.Application.Contracts.Repositories
{
    public interface IInventoryRepository
    {
        Task<Product?> GetProductStockAsync(int productId);

        Task<IReadOnlyList<StockMovement>> GetMovementsAsync(int productId);

        Task<StockMovement> ApplyStockChangeAsync(
            int productId,
            int expectedStock,
            int quantityChange,
            StockMovementType type,
            string reason,
            int? performedByUserId);
    }
}
