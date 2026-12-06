using ECommerce.Domain.Entities;

namespace ECommerce.Application.Contracts.Services;

public interface IStaffOrderNotificationService
{
    /// <summary>Stages new-order alerts in the caller's unit of work.</summary>
    void StagePlaced(Order order);
}
