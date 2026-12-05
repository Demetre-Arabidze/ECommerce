using System.Net;
using System.Net.Http.Json;
using ECommerce.Application.DTOs.Adresses;
using ECommerce.Application.DTOs.Categories;
using ECommerce.Application.DTOs.Products;
using ECommerce.Domain.Enums;

namespace ECommerce.Api.IntegrationTests.Infrastructure;

internal static class TestData
{
    internal static async Task<ProductDto> CreateProductAsync(this HttpClient staff, string purpose, decimal price = 19.99m)
    {
        var label = $"{purpose} {Guid.NewGuid():N}";
        var category = await staff.PostAsync<CategoryDto>("/api/categories", new CreateCategoryDto
        {
            Name = label
        }, HttpStatusCode.Created);
        return await staff.PostAsync<ProductDto>("/api/products", new CreateProductDto
        {
            Name = label,
            Description = "Synthetic integration product",
            Brand = "Nexora Tests",
            CategoryId = category.Id,
            Price = price,
            MinimumStock = 1
        }, HttpStatusCode.Created);
    }

    internal static async Task DeactivateProductAsync(this HttpClient staff, ProductDto product)
    {
        using var response = await staff.PutAsJsonAsync($"/api/products/{product.Id}", new UpdateProductDto
        {
            Name = product.Name,
            Description = product.Description,
            Brand = product.Brand,
            CategoryId = product.CategoryId,
            Price = product.Price,
            MinimumStock = product.MinimumStock,
            Status = ProductStatus.Inactive
        });
        Assert.Equal(ProductStatus.Inactive, (await response.ReadAsync<ProductDto>(HttpStatusCode.OK)).Status);
    }

    internal static Task<AddressDto> CreateAddressAsync(this HttpClient customer) =>
        customer.PostAsync<AddressDto>("/api/addresses", new CreateAddressDto
        {
            RecipientName = "Synthetic Recipient",
            AddressLine = "12 Integration Lane",
            City = "Test City",
            PostalCode = "00001",
            Country = "Georgia",
            PhoneNumber = "+1 202 555 0100",
            IsDefault = true
        }, HttpStatusCode.Created);
}
