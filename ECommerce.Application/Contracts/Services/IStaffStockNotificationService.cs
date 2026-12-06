using ECommerce.Domain.Entities;

namespace ECommerce.Application.Contracts.Services;

public interface IStaffStockNotificationService
{
    /// <summary>Stages alerts for a saved stock movement and returns whether outbox rows were added.</summary>
    Task<bool> TryStageAsync(StockMovement movement);
}
