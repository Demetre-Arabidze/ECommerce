using ECommerce.Application.DTOs.Wishlist;

namespace ECommerce.Application.Contracts.Services
{
    public interface IWishlistService
    {
        Task<WishlistDto> GetWishlistAsync(int userId);

        Task<WishlistDto> AddItemAsync(
            int userId,
            int productId);

        Task RemoveItemAsync(
            int userId,
            int productId);

        Task<bool> ItemExistsAsync(
            int userId,
            int productId);

        Task ClearWishlistAsync(int userId);
    }
}
