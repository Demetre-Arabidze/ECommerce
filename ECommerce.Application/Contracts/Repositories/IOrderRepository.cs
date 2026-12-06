using ECommerce.Application.DTOs.Common;
using ECommerce.Application.DTOs.Orders;
using ECommerce.Domain.Entities;

namespace ECommerce.Application.Contracts.Repositories
{
    public interface IOrderRepository : IGenericRepository<Order>
    {
        Task<Order?> GetByCheckoutKeyAsync(int userId, Guid key);

        Task<Order?> GetByUserAndIdAsync(int userId,int orderId);

        Task<PagedResult<Order>> GetByUserIdAsync(int userId,int pageNumber,int pageSize);

        Task<Order?> GetOrderDetailsAsync(int orderId);

        Task<Order?> GetForUpdateAsync(int orderId);

        Task<PagedResult<Order>> GetOrdersAsync(OrderQueryParameters parameters);

        Task<bool> HasDeliveredProductAsync(int userId,int productId);
    }
}
