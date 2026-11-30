using ECommerce.Application.DTOs.Users;

namespace ECommerce.Application.Contracts.Services
{
    public interface IUserService
    {
        Task<UserProfileDto> GetCurrentUserAsync(int userId);
        Task<UserProfileDto> UpdateProfileAsync(int userId, UpdateUserProfileDto request);
        Task ChangePasswordAsync(int userId, ChangePasswordDto request);
    }
}
