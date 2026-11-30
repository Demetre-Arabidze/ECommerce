using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Adresses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace ECommerce_API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Customer")]
    public class AddressesController : ControllerBase
    {
        private readonly IAddressService _addressService;

        public AddressesController(
            IAddressService addressService)
        {
            _addressService = addressService;
        }

        // GET: api/addresses
        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var addresses = await _addressService
                .GetAllAsync(GetCurrentUserId());

            return Ok(addresses);
        }

        // GET: api/addresses/1
        [HttpGet("{id:int}")]
        public async Task<IActionResult> GetById(int id)
        {
            var address = await _addressService
                .GetByIdAsync(GetCurrentUserId(), id);

            return Ok(address);
        }

        // POST: api/addresses
        [HttpPost]
        public async Task<IActionResult> Create(
            [FromBody] CreateAddressDto request)
        {
            var address = await _addressService
                .CreateAsync(GetCurrentUserId(), request);

            return CreatedAtAction(
                nameof(GetById),
                new { id = address.Id },
                address);
        }

        // PUT: api/addresses/1
        [HttpPut("{id:int}")]
        public async Task<IActionResult> Update(
            int id,
            [FromBody] UpdateAddressDto request)
        {
            var address = await _addressService
                .UpdateAsync(GetCurrentUserId(), id, request);

            return Ok(address);
        }

        // DELETE: api/addresses/1
        [HttpDelete("{id:int}")]
        public async Task<IActionResult> Delete(int id)
        {
            await _addressService
                .DeleteAsync(GetCurrentUserId(), id);

            return NoContent();
        }

        // PUT: api/addresses/1/default
        [HttpPut("{id:int}/default")]
        public async Task<IActionResult> SetDefault(int id)
        {
            await _addressService
                .SetDefaultAsync(GetCurrentUserId(), id);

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
