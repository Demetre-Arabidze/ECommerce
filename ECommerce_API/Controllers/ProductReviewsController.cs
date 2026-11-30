using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.ProductReviews;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace ECommerce_API.Controllers
{
    [ApiController]
    [Route("api/products/{productId:int}/reviews")]
    public class ProductReviewsController : ControllerBase
    {
        private readonly IProductReviewService _reviewService;

        public ProductReviewsController(
            IProductReviewService reviewService)
        {
            _reviewService = reviewService;
        }

        // =============================
        // PUBLIC ENDPOINTS
        // =============================

        [HttpGet]
        [AllowAnonymous]
        public async Task<IActionResult> GetReviews(
            int productId,
            [FromQuery] int pageNumber = 1,
            [FromQuery] int pageSize = 10)
        {
            var reviews = await _reviewService
                .GetPublicReviewsAsync(
                    productId,
                    pageNumber,
                    pageSize);

            return Ok(reviews);
        }

        [HttpGet("summary")]
        [AllowAnonymous]
        public async Task<IActionResult> GetSummary(
            int productId)
        {
            var summary = await _reviewService
                .GetRatingSummaryAsync(productId);

            return Ok(summary);
        }

        // =============================
        // CUSTOMER ENDPOINTS
        // =============================

        [HttpGet("can-review")]
        [Authorize(Roles = "Customer")]
        public async Task<IActionResult> CanReview(
            int productId)
        {
            var canReview = await _reviewService
                .CanReviewAsync(
                    GetCurrentUserId(),
                    productId);

            return Ok(new { canReview });
        }

        [HttpGet("my")]
        [Authorize(Roles = "Customer")]
        public async Task<IActionResult> GetMyReview(int productId)
        {
            var review = await _reviewService
                .GetMyReviewAsync(
                    GetCurrentUserId(),
                    productId);

            if (review == null)
            {
                return NoContent();
            }

            return Ok(review);
        }

        [HttpPost]
        [Authorize(Roles = "Customer")]
        public async Task<IActionResult> Create(
            int productId,
            [FromBody] SaveProductReviewDto request)
        {
            var review = await _reviewService
                .CreateAsync(
                    GetCurrentUserId(),
                    productId,
                    request);

            return CreatedAtAction(
                nameof(GetMyReview),
                new { productId },
                review);
        }

        [HttpPut("my")]
        [Authorize(Roles = "Customer")]
        public async Task<IActionResult> Update(
            int productId,
            [FromBody] SaveProductReviewDto request)
        {
            var review = await _reviewService
                .UpdateAsync(
                    GetCurrentUserId(),
                    productId,
                    request);

            return Ok(review);
        }

        [HttpDelete("my")]
        [Authorize(Roles = "Customer")]
        public async Task<IActionResult> Delete(int productId)
        {
            await _reviewService.DeleteMyReviewAsync(
                GetCurrentUserId(),
                productId);

            return NoContent();
        }

        private int GetCurrentUserId()
        {
            var value = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!int.TryParse(value, out var userId))
            {
                throw new UnauthorizedAccessException("Invalid user identity.");
            }

            return userId;
        }

        // =============================
        // Admin/Manager ENDPOINTS
        // =============================

        [HttpGet("~/api/reviews/admin/{productId:int}")]
        [Authorize(Roles = "Admin,StoreManager")]
        public async Task<IActionResult> GetAdminReviews(
            int productId,
            [FromQuery] bool? isHidden = null,
            [FromQuery] int pageNumber = 1,
            [FromQuery] int pageSize = 10)
        {
            var reviews = await _reviewService
                .GetAdminReviewsAsync(
                    productId,
                    isHidden,
                    pageNumber,
                    pageSize);

            return Ok(reviews);
        }

        [HttpPut("~/api/reviews/{reviewId:int}/visibility")]
        [Authorize(Roles = "Admin,StoreManager")]
        public async Task<IActionResult> UpdateVisibility(
            int reviewId,
            [FromBody] UpdateReviewVisibilityDto request)
        {
            var review = await _reviewService.UpdateVisibilityAsync(reviewId, request);

            return Ok(review);
        }

        [HttpDelete("~/api/reviews/{reviewId:int}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> DeleteReview(int reviewId)
        {
            await _reviewService.DeleteReviewAsync(reviewId);

            return NoContent();
        }
    }
}
