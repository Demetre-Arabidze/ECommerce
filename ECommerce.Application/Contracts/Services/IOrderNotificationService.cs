using ECommerce.Domain.Entities;

namespace ECommerce.Application.Contracts.Services;

public interface IOrderNotificationService
{
    Task StagePlacedAsync(Order order);
    Task StageStatusChangeAsync(Order order);
}
