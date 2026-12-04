using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Products;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce_API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class ProductsController : ControllerBase
    {
        private readonly IProductService _productService;

        public ProductsController(IProductService productService)
        {
            _productService = productService;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] ProductQueryParameters parameters)
        {
            var products = await _productService.GetAllAsync(parameters);

            return Ok(products);
        }

        [HttpGet("{id:int}")]
        public async Task<IActionResult> GetById(int id)
        {
            var product = await _productService.GetByIdAsync(id);
            return Ok(product);
        }

        [HttpGet("admin")]
        [Authorize(Roles = "Admin,StoreManager")]
        public async Task<IActionResult> GetStaffProducts([FromQuery] StaffProductQueryParameters parameters) =>
            Ok(await _productService.GetStaffProductsAsync(parameters));

        [HttpGet("admin/{id:int}")]
        [Authorize(Roles = "Admin,StoreManager")]
        public async Task<IActionResult> GetStaffProductById(int id) =>
            Ok(await _productService.GetStaffProductByIdAsync(id));

        [HttpGet("admin/{id:int}/images")]
        [Authorize(Roles = "Admin,StoreManager")]
        public async Task<IActionResult> GetStaffImages(int id) =>
            Ok(await _productService.GetStaffImagesAsync(id));

        [HttpGet("admin/{id:int}/specifications")]
        [Authorize(Roles = "Admin,StoreManager")]
        public async Task<IActionResult> GetStaffSpecifications(int id) =>
            Ok(await _productService.GetStaffSpecificationsAsync(id));

        [HttpPost]
        [Authorize(Roles = "Admin,StoreManager")]
        public async Task<IActionResult> Create(
            [FromBody] CreateProductDto request)
        {
            var product = await _productService.CreateAsync(request);

            return CreatedAtAction(
                nameof(GetById),
                new { id = product.Id },
                product);
        }

        [HttpPut("{id:int}")]
        [Authorize(Roles = "Admin,StoreManager")]
        public async Task<IActionResult> Update(
            int id,
            [FromBody] UpdateProductDto request)
        {
            var product = await _productService.UpdateAsync(id, request);
            return Ok(product);
        }

        [HttpDelete("{id:int}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Delete(int id)
        {
            await _productService.DeleteAsync(id);
            return NoContent();
        }

        // GET: api/products/1/images
        [HttpGet("{id:int}/images")]
        public async Task<IActionResult> GetImages(int id)
        {
            var images = await _productService.GetImagesAsync(id);

            return Ok(images);
        }

        // POST: api/products/1/images
        [HttpPost("{id:int}/images")]
        [Authorize(Roles = "Admin,StoreManager")]
        public async Task<IActionResult> AddImage(
            int id,
            [FromBody] AddProductImageDto request)
        {
            var image = await _productService.AddImageAsync(id, request);

            return StatusCode(StatusCodes.Status201Created, image);
        }

        // PUT: api/products/1/images/5/primary
        [HttpPut("{id:int}/images/{imageId:int}/primary")]
        [Authorize(Roles = "Admin,StoreManager")]
        public async Task<IActionResult> SetPrimaryImage(
            int id,
            int imageId)
        {
            await _productService.SetPrimaryImageAsync(id, imageId);

            return NoContent();
        }

        // DELETE: api/products/1/images/5
        [HttpDelete("{id:int}/images/{imageId:int}")]
        [Authorize(Roles = "Admin,StoreManager")]
        public async Task<IActionResult> DeleteImage(
            int id,
            int imageId)
        {
            await _productService.DeleteImageAsync(id, imageId);

            return NoContent();
        }


        // GET: api/products/1/specifications
        [HttpGet("{id:int}/specifications")]
        public async Task<IActionResult> GetSpecifications(int id)
        {
            var specifications = await _productService
                .GetSpecificationsAsync(id);

            return Ok(specifications);
        }

        // POST: api/products/1/specifications
        [HttpPost("{id:int}/specifications")]
        [Authorize(Roles = "Admin,StoreManager")]
        public async Task<IActionResult> AddSpecification(
            int id,
            [FromBody] AddProductSpecificationDto request)
        {
            var specification = await _productService
                .AddSpecificationAsync(id, request);

            return StatusCode(StatusCodes.Status201Created, specification);
        }

        // PUT: api/products/1/specifications/5
        [HttpPut("{id:int}/specifications/{specId:int}")]
        [Authorize(Roles = "Admin,StoreManager")]
        public async Task<IActionResult> UpdateSpecification(
            int id,
            int specId,
            [FromBody] UpdateProductSpecificationDto request)
        {
            var specification = await _productService
                .UpdateSpecificationAsync(id, specId, request);

            return Ok(specification);
        }

        // DELETE: api/products/1/specifications/5
        [HttpDelete("{id:int}/specifications/{specId:int}")]
        [Authorize(Roles = "Admin,StoreManager")]
        public async Task<IActionResult> DeleteSpecification(
            int id,
            int specId)
        {
            await _productService.DeleteSpecificationAsync(id, specId);

            return NoContent();
        }

    }
}
