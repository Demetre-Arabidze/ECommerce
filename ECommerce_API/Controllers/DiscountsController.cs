using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Discounts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce_API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Admin,StoreManager")]
    public class DiscountsController : ControllerBase
    {
        private readonly IDiscountService _discountService;

        public DiscountsController(
            IDiscountService discountService)
        {
            _discountService = discountService;
        }

        // GET: api/discounts
        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var discounts = await _discountService
                .GetAllAsync();

            return Ok(discounts);
        }

        // GET: api/discounts/1
        [HttpGet("{id:int}")]
        public async Task<IActionResult> GetById(int id)
        {
            var discount = await _discountService
                .GetByIdAsync(id);

            return Ok(discount);
        }

        // POST: api/discounts
        [HttpPost]
        public async Task<IActionResult> Create(
            [FromBody] SaveDiscountDto request)
        {
            var discount = await _discountService
                .CreateAsync(request);

            return CreatedAtAction(
                nameof(GetById),
                new { id = discount.Id },
                discount);
        }

        // PUT: api/discounts/1
        [HttpPut("{id:int}")]
        public async Task<IActionResult> Update(
            int id,
            [FromBody] SaveDiscountDto request)
        {
            var discount = await _discountService
                .UpdateAsync(id, request);

            return Ok(discount);
        }

        // DELETE: api/discounts/1
        [HttpDelete("{id:int}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Delete(int id)
        {
            await _discountService.DeleteAsync(id);

            return NoContent();
        }
    }
}
