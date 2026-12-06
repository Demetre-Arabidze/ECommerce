using System.Net;
using System.Net.Http.Json;
using ECommerce.Application.DTOs.Adresses;
using ECommerce.Application.DTOs.Auth;
using ECommerce.Application.DTOs.Cart;
using ECommerce.Application.DTOs.Categories;
using ECommerce.Application.DTOs.Inventory;
using ECommerce.Application.DTOs.Orders;
using ECommerce.Application.DTOs.Products;
using ECommerce.Domain.Enums;

namespace ECommerce.Api.IntegrationTests.Infrastructure;

internal static class TestData
{
    internal static async Task<ProductDto> CreateProductAsync(this HttpClient staff, string purpose, decimal price = 19.99m, int minimumStock = 1)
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
            MinimumStock = minimumStock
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
        customer.PostAsync<AddressDto>("/api/addresses", AddressRequest(isDefault: true), HttpStatusCode.Created);

    internal static CreateAddressDto AddressRequest(bool isDefault = false, string line = "12 Integration Lane") =>
        new()
        {
            RecipientName = "Synthetic Recipient",
            AddressLine = line,
            City = "Test City",
            PostalCode = "00001",
            Country = "Georgia",
            PhoneNumber = "+1 202 555 0100",
            IsDefault = isDefault
        };

    internal static async Task<ProductDto> StockedProductAsync(this HttpClient staff, string purpose,
        int stock = 8, decimal price = 19.99m, int minimumStock = 1)
    {
        var product = await staff.CreateProductAsync(purpose, price, minimumStock);
        await staff.PostAsync<StockMovementDto>($"/api/inventory/{product.Id}/stock-in",
            new StockChangeDto { Quantity = stock, Reason = "Synthetic opening stock" }, HttpStatusCode.OK);
        return product;
    }

    internal static Task<CartDto> AddCartItemAsync(this HttpClient customer, int productId, int quantity = 1) =>
        customer.PostAsync<CartDto>("/api/cart/items", new AddCartItemDto { ProductId = productId, Quantity = quantity },
            HttpStatusCode.OK);

    internal static Task<CheckoutPreviewDto> PreviewAsync(this HttpClient customer, int addressId) =>
        customer.PostAsync<CheckoutPreviewDto>("/api/orders/checkout-preview",
            new CheckoutPreviewRequest { AddressId = addressId }, HttpStatusCode.OK);

    internal static async Task<CreateOrderDto> PrepareOrderAsync(this HttpClient customer, int addressId, decimal total)
        => OrderRequest(await customer.PreviewAsync(addressId), total);

    internal static CreateOrderDto OrderRequest(CheckoutPreviewDto preview, decimal? total = null, Guid? key = null) => new()
    {
        AddressId = preview.Purchase.AddressId,
        ExpectedTotalAmount = total ?? preview.Purchase.TotalAmount,
        PaymentMethod = preview.Purchase.PaymentMethod,
        IdempotencyKey = (key ?? Guid.NewGuid()).ToString("D"),
        ConfirmationToken = preview.ConfirmationToken
    };

    internal static async Task<CustomerSession> RegisterCustomerAsync(this ApiFixture fixture)
    {
        using var client = fixture.CreateClient();
        return new CustomerSession(fixture, await client.RegisterAsync(ApiRequests.NewRegistration()));
    }
}

internal sealed class CustomerSession(ApiFixture fixture, AuthResponseDto session)
{
    internal int Id => session.UserId;

    internal HttpClient OpenClient()
    {
        var client = fixture.CreateClient();
        client.UseBearer(session.Token);
        return client;
    }
}
