using ECommerce.Application.DTOs.Inventory;

namespace ECommerce.Application.Contracts.Services
{
    public interface IInventoryService
    {
        Task<StockDto> GetStockAsync(int productId);

        Task<IEnumerable<StockMovementDto>> GetMovementsAsync(int productId);

        Task<StockMovementDto> StockInAsync(
            int productId,
            StockChangeDto request,
            int performedByUserId);

        Task<StockMovementDto> StockOutAsync(
            int productId,
            StockChangeDto request,
            int performedByUserId);

        Task<StockMovementDto> AdjustStockAsync(
            int productId,
            StockAdjustmentDto request,
            int performedByUserId);
    }
}
