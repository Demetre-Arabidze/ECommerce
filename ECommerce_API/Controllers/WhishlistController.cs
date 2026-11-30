using ECommerce.Application.Contracts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace ECommerce_API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Customer")]
    public class WishlistController : ControllerBase
    {
        private readonly IWishlistService _wishlistService;

        public WishlistController(
            IWishlistService wishlistService)
        {
            _wishlistService = wishlistService;
        }

        // GET: api/wishlist
        [HttpGet]
        public async Task<IActionResult> GetWishlist()
        {
            var wishlist = await _wishlistService
                .GetWishlistAsync(GetCurrentUserId());

            return Ok(wishlist);
        }

        // POST: api/wishlist/1
        [HttpPost("{productId:int}")]
        public async Task<IActionResult> AddItem(int productId)
        {
            var wishlist = await _wishlistService
                .AddItemAsync(GetCurrentUserId(), productId);

            return Ok(wishlist);
        }

        // DELETE: api/wishlist/1
        [HttpDelete("{productId:int}")]
        public async Task<IActionResult> RemoveItem(int productId)
        {
            await _wishlistService.RemoveItemAsync(
                GetCurrentUserId(), productId);

            return NoContent();
        }

        // GET: api/wishlist/1/exists
        [HttpGet("{productId:int}/exists")]
        public async Task<IActionResult> ItemExists(int productId)
        {
            var exists = await _wishlistService
                .ItemExistsAsync(GetCurrentUserId(), productId);

            return Ok(new { exists });
        }

        // DELETE: api/wishlist
        [HttpDelete]
        public async Task<IActionResult> ClearWishlist()
        {
            await _wishlistService
                .ClearWishlistAsync(GetCurrentUserId());

            return NoContent();
        }

        private int GetCurrentUserId()
        {
            var value = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (!int.TryParse(value, out var userId))
            {
                throw new UnauthorizedAccessException(
                    "Invalid user identity.");
            }

            return userId;
        }
    }
}
