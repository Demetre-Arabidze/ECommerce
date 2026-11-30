using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Users;
using ECommerce.Application.Exceptions;
using Microsoft.AspNetCore.Identity;

namespace ECommerce.Infrastructure.Identity
{
    public class UserService : IUserService
    {
        private readonly UserManager<ApplicationUser> _userManager;

        public UserService(UserManager<ApplicationUser> userManager)
        {
            _userManager = userManager;
        }

        public async Task<UserProfileDto> GetCurrentUserAsync(int userId)
        {
            var user = await _userManager.FindByIdAsync(userId.ToString());

            if (user == null)
            {
                throw new NotFoundException("User not found.");
            }

            if (!user.IsActive)
            {
                throw new UnauthorizedAccessException("Account is deactivated.");
            }

            var roles = await _userManager.GetRolesAsync(user);

            return new UserProfileDto
            {
                Id = user.Id,
                FirstName = user.FirstName,
                LastName = user.LastName,
                Email = user.Email ?? string.Empty,
                Roles = roles
            };
        }

        public async Task<UserProfileDto> UpdateProfileAsync(
    int userId,
    UpdateUserProfileDto request)
        {
            var user = await _userManager.FindByIdAsync(userId.ToString());

            if (user == null)
            {
                throw new NotFoundException("User not found.");
            }

            if (!user.IsActive)
            {
                throw new UnauthorizedAccessException(
                    "This account has been deactivated.");
            }

            // Update allowed fields
            user.FirstName = request.FirstName.Trim();
            user.LastName = request.LastName.Trim();

            // Save changes through Identity
            var result = await _userManager.UpdateAsync(user);

            if (!result.Succeeded)
            {
                var errors = string.Join(
                    ", ",
                    result.Errors.Select(error => error.Description));

                throw new BadRequestException(errors);
            }

            // Retrieve roles
            var roles = await _userManager.GetRolesAsync(user);

            // Return updated profile
            return new UserProfileDto
            {
                Id = user.Id,
                FirstName = user.FirstName,
                LastName = user.LastName,
                Email = user.Email ?? string.Empty,
                Roles = roles
            };
        }

        public async Task ChangePasswordAsync(
    int userId,
    ChangePasswordDto request)
        {
            var user = await _userManager.FindByIdAsync(
                userId.ToString());

            if (user == null)
            {
                throw new NotFoundException("User not found.");
            }

            if (!user.IsActive)
            {
                throw new UnauthorizedAccessException(
                    "This account has been deactivated.");
            }

            // Prevent changing to the same password.
            if (request.CurrentPassword == request.NewPassword)
            {
                throw new BadRequestException(
                    "New password must be different from the current password.");
            }

            // Verify and change password using ASP.NET Core Identity.
            var result = await _userManager.ChangePasswordAsync(
                user,
                request.CurrentPassword,
                request.NewPassword);

            if (!result.Succeeded)
            {
                var invalidCurrentPassword = result.Errors.Any(
                    error => error.Code == "PasswordMismatch");

                if (invalidCurrentPassword)
                {
                    throw new BadRequestException(
                        "Current password is incorrect.");
                }

                var errors = string.Join(
                    ", ",
                    result.Errors.Select(error => error.Description));

                throw new BadRequestException(errors);
            }
        }
    }
}
