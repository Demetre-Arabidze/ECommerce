using ECommerce.Application.DTOs.Cart;

namespace ECommerce.Application.Contracts.Services
{
    public interface ICartService
    {
        Task<CartDto> GetCartAsync(int userId);

        Task<CartDto> AddItemAsync(int userId,AddCartItemDto request);

        Task<CartDto> UpdateItemAsync(int userId,int itemId,UpdateCartItemDto request);

        Task RemoveItemAsync(int userId,int itemId);

        Task ClearCartAsync(int userId);
    }
}