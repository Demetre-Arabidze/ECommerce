using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Cart;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace ECommerce_API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Customer")]
    public class CartController : ControllerBase
    {
        private readonly ICartService _cartService;

        public CartController(ICartService cartService)
        {
            _cartService = cartService;
        }

        // GET: api/cart
        [HttpGet]
        public async Task<IActionResult> GetCart()
        {
            var cart = await _cartService
                .GetCartAsync(GetCurrentUserId());

            return Ok(cart);
        }

        // POST: api/cart/items
        [HttpPost("items")]
        public async Task<IActionResult> AddItem(
            [FromBody] AddCartItemDto request)
        {
            var cart = await _cartService
                .AddItemAsync(GetCurrentUserId(), request);

            return Ok(cart);
        }

        // PUT: api/cart/items/1
        [HttpPut("items/{itemId:int}")]
        public async Task<IActionResult> UpdateItem(
            int itemId,
            [FromBody] UpdateCartItemDto request)
        {
            var cart = await _cartService
                .UpdateItemAsync(
                    GetCurrentUserId(),
                    itemId,
                    request);

            return Ok(cart);
        }

        // DELETE: api/cart/items/1
        [HttpDelete("items/{itemId:int}")]
        public async Task<IActionResult> RemoveItem(int itemId)
        {
            await _cartService.RemoveItemAsync(
                GetCurrentUserId(),
                itemId);

            return NoContent();
        }

        // DELETE: api/cart
        [HttpDelete]
        public async Task<IActionResult> ClearCart()
        {
            await _cartService.ClearCartAsync(
                GetCurrentUserId());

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
