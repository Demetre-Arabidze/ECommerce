using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Inventory;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace ECommerce_API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Admin,StoreManager")]
    public class InventoryController : ControllerBase
    {
        private readonly IInventoryService _inventoryService;

        public InventoryController(IInventoryService inventoryService)
        {
            _inventoryService = inventoryService;
        }

        // GET: api/inventory/1
        [HttpGet("{productId:int}")]
        public async Task<IActionResult> GetStock(int productId)
        {
            var stock = await _inventoryService.GetStockAsync(productId);
            return Ok(stock);
        }

        // GET: api/inventory/1/movements
        [HttpGet("{productId:int}/movements")]
        public async Task<IActionResult> GetMovements(int productId)
        {
            var movements = await _inventoryService
                .GetMovementsAsync(productId);

            return Ok(movements);
        }

        // POST: api/inventory/1/stock-in
        [HttpPost("{productId:int}/stock-in")]
        public async Task<IActionResult> StockIn(
            int productId,
            [FromBody] StockChangeDto request)
        {
            var userId = GetCurrentUserId();

            var movement = await _inventoryService.StockInAsync(
                productId, request, userId);

            return Ok(movement);
        }

        // POST: api/inventory/1/stock-out
        [HttpPost("{productId:int}/stock-out")]
        public async Task<IActionResult> StockOut(
            int productId,
            [FromBody] StockChangeDto request)
        {
            var userId = GetCurrentUserId();

            var movement = await _inventoryService.StockOutAsync(
                productId, request, userId);

            return Ok(movement);
        }

        // PUT: api/inventory/1/adjust
        [HttpPut("{productId:int}/adjust")]
        public async Task<IActionResult> AdjustStock(
            int productId,
            [FromBody] StockAdjustmentDto request)
        {
            var userId = GetCurrentUserId();

            var movement = await _inventoryService.AdjustStockAsync(
                productId, request, userId);

            return Ok(movement);
        }

        private int GetCurrentUserId()
        {
            var value = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!int.TryParse(value, out var userId))
            {
                throw new UnauthorizedAccessException(
                    "Invalid user identity.");
            }

            return userId;
        }
    }
}
