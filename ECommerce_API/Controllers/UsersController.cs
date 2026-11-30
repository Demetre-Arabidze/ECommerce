using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace ECommerce_API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class UsersController : ControllerBase
    {
        private readonly IUserService _userService;

        public UsersController(IUserService userService)
        {
            _userService = userService;
        }

        [HttpGet("me")]
        public async Task<IActionResult> GetCurrentUser()
        {
            var userIdValue = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (!int.TryParse(userIdValue, out var userId))
            {
                return Unauthorized();
            }

            var user = await _userService.GetCurrentUserAsync(userId);

            return Ok(user);
        }

        [HttpPut("me")]
        public async Task<IActionResult> UpdateProfile(
        [FromBody] UpdateUserProfileDto request)
        {
            var userIdValue = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (!int.TryParse(userIdValue, out var userId))
            {
                return Unauthorized();
            }

            var updatedUser = await _userService.UpdateProfileAsync(
                userId,
                request);

            return Ok(updatedUser);
        }

        [HttpPut("me/password")]
        public async Task<IActionResult> ChangePassword(
    [FromBody] ChangePasswordDto request)
        {
            var userIdValue = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (!int.TryParse(userIdValue, out var userId))
            {
                return Unauthorized();
            }

            await _userService.ChangePasswordAsync(userId, request);

            return Ok(new
            {
                message = "Password changed successfully."
            });
        }
    }
}
