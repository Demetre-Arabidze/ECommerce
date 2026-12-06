using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Orders;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace ECommerce_API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class OrdersController : ControllerBase
    {
        private readonly IOrderService _orderService;

        public OrdersController(IOrderService orderService)
        {
            _orderService = orderService;
        }

        // =============================
        // CUSTOMER ENDPOINTS
        // =============================

        [HttpPost("checkout-preview")]
        [Authorize(Roles = "Customer")]
        public async Task<IActionResult> Preview([FromBody] CheckoutPreviewRequest request) =>
            Ok(await _orderService.PreviewAsync(GetCurrentUserId(), request));

        [HttpPost]
        [Authorize(Roles = "Customer")]
        public async Task<IActionResult> CreateOrder(
            [FromBody] CreateOrderDto request)
        {
            var order = await _orderService.CreateOrderAsync(
                GetCurrentUserId(), request);

            return CreatedAtAction(
                nameof(GetMyOrderById),
                new { id = order.Id },
                order);
        }

        [HttpGet("my")]
        [Authorize(Roles = "Customer")]
        public async Task<IActionResult> GetMyOrders(
            [FromQuery] int pageNumber = 1,
            [FromQuery] int pageSize = 10)
        {
            var orders = await _orderService.GetMyOrdersAsync(
                GetCurrentUserId(),
                pageNumber,
                pageSize);

            return Ok(orders);
        }

        [HttpGet("my/{id:int}")]
        [Authorize(Roles = "Customer")]
        public async Task<IActionResult> GetMyOrderById(int id)
        {
            var order = await _orderService.GetMyOrderByIdAsync(
                GetCurrentUserId(), id);

            return Ok(order);
        }

        [HttpPut("my/{id:int}/cancel")]
        [Authorize(Roles = "Customer")]
        public async Task<IActionResult> CancelMyOrder(int id)
        {
            var order = await _orderService.CancelMyOrderAsync(
                GetCurrentUserId(), id);

            return Ok(order);
        }

        // =============================
        // ADMINISTRATIVE ENDPOINTS
        // =============================

        [HttpGet]
        [Authorize(Roles = "Admin,StoreManager")]
        public async Task<IActionResult> GetAllOrders(
            [FromQuery] OrderQueryParameters parameters)
        {
            var orders = await _orderService
                .GetAllOrdersAsync(parameters);

            return Ok(orders);
        }

        [HttpGet("{id:int}")]
        [Authorize(Roles = "Admin,StoreManager")]
        public async Task<IActionResult> GetOrderById(int id)
        {
            var order = await _orderService
                .GetOrderByIdAsync(id);

            return Ok(order);
        }

        [HttpPut("{id:int}/status")]
        [Authorize(Roles = "Admin,StoreManager")]
        public async Task<IActionResult> UpdateStatus(
            int id,
            [FromBody] UpdateOrderStatusDto request)
        {
            var order = await _orderService
                .UpdateStatusAsync(id, request);

            return Ok(order);
        }

        [HttpPut("{id:int}/cancel")]
        [Authorize(Roles = "Admin,StoreManager")]
        public async Task<IActionResult> CancelOrder(int id)
        {
            var order = await _orderService.CancelOrderAsync(
                id,
                GetCurrentUserId());

            return Ok(order);
        }

        // =============================
        // HELPER METHODS
        // =============================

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
