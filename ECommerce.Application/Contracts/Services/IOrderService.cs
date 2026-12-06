using ECommerce.Application.DTOs.Common;
using ECommerce.Application.DTOs.Orders;

namespace ECommerce.Application.Contracts.Services
{
    public interface IOrderService
    {
        Task<CheckoutPreviewDto> PreviewAsync(int userId, CheckoutPreviewRequest request);

        Task<OrderDto> CreateOrderAsync(int userId,CreateOrderDto request);

        Task<OrderDto> GetMyOrderByIdAsync(int userId,int orderId);

        Task<PagedResult<OrderSummaryDto>> GetMyOrdersAsync(int userId,int pageNumber,int pageSize);

        Task<PagedResult<OrderSummaryDto>> GetAllOrdersAsync(OrderQueryParameters parameters);

        Task<OrderDto> GetOrderByIdAsync(int orderId);

        Task<OrderDto> UpdateStatusAsync(int orderId,UpdateOrderStatusDto request);

        Task<OrderDto> CancelOrderAsync(int orderId,int performedByUserId);

        Task<OrderDto> CancelMyOrderAsync(int userId,int orderId);
    }
}
