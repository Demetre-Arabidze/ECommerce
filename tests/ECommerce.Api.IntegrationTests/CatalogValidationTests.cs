using System.Net;
using System.Net.Http.Json;
using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Application.DTOs.Products;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class CatalogValidationTests(ApiFixture fixture)
{
    [Fact]
    public async Task ExactNameUrlAndProductPriceLimitsAreAcceptedAndPreserved()
    {
        var ct = TestContext.Current.CancellationToken;
        using var staff = await fixture.SignInAsync("StoreManager");
        var category = await CatalogIntegrityTests.CreateCategoryAsync(staff);
        var create = NewProduct(category.Id, nameLength: 150, price: 999_999_999.99m);
        var product = await staff.PostAsync<ProductDto>("/api/products", create, HttpStatusCode.Created);
        var url = ImageUrl(500);
        await staff.PostAsync<ProductImageDto>($"/api/products/{product.Id}/images",
            new AddProductImageDto { ImageUrl = url }, HttpStatusCode.Created);

        var overPrice = NewProduct(category.Id, price: 1_000_000_000.00m);
        using var rejected = await staff.PostAsJsonAsync("/api/products", overPrice, ct);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Equal("application/problem+json", rejected.Content.Headers.ContentType?.MediaType);

        await using var db = fixture.OpenVerificationContext();
        var row = Assert.Single(await db.Products.AsNoTracking().Where(row => row.CategoryId == category.Id).ToListAsync(ct));
        Assert.Equal(create.Name, row.Name);
        Assert.Equal(create.Price, row.Price);
        Assert.Equal(url, await db.ProductImages.Where(row => row.ProductId == product.Id).Select(row => row.ImageUrl).SingleAsync(ct));
    }

    [Theory(Explicit = true)]
    [InlineData("NameOver150")]
    [InlineData("NullDescription")]
    [InlineData("FractionalCent")]
    public async Task Cor04_InvalidProductRequestsReturnClientErrorsWithoutPersistence(string scenario)
    {
        var ct = TestContext.Current.CancellationToken;
        using var staff = await fixture.SignInAsync("StoreManager");
        var category = await CatalogIntegrityTests.CreateCategoryAsync(staff);
        var request = NewProduct(category.Id, nameLength: scenario == "NameOver150" ? 151 : 40,
            price: scenario == "FractionalCent" ? 19.995m : 19.99m);
        if (scenario == "NullDescription")
        {
            request.Description = null;
        }

        fixture.Diagnostics.Drain();
        using var response = await staff.PostAsJsonAsync("/api/products", request, ct);
        await using var db = fixture.OpenVerificationContext();
        var persisted = await db.Products.AsNoTracking().Where(row => row.CategoryId == category.Id).ToListAsync(ct);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"HTTP {(int)response.StatusCode}; committed price(s): {string.Join(", ", persisted.Select(row => row.Price))}; " +
            $"server exceptions: {string.Join("; ", fixture.Diagnostics.Drain())}");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(persisted);
    }

    [Fact(Explicit = true)]
    public async Task Cor04_UrlOver500CharactersReturnsClientErrorWithoutPersistence()
    {
        var ct = TestContext.Current.CancellationToken;
        using var staff = await fixture.SignInAsync("StoreManager");
        var product = await staff.CreateProductAsync("Image length");
        fixture.Diagnostics.Drain();

        using var response = await staff.PostAsJsonAsync($"/api/products/{product.Id}/images",
            new AddProductImageDto { ImageUrl = ImageUrl(501) }, ct);

        await using var db = fixture.OpenVerificationContext();
        Assert.False(await db.ProductImages.AnyAsync(row => row.ProductId == product.Id, ct));
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"HTTP {(int)response.StatusCode}; server exceptions: {string.Join("; ", fixture.Diagnostics.Drain())}");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static string ImageUrl(int length)
    {
        const string prefix = "https://example.test/";
        return prefix + new string('x', length - prefix.Length);
    }

    private static CreateProductDto NewProduct(int categoryId, int nameLength = 40, decimal price = 19.99m) =>
        new()
        {
            CategoryId = categoryId,
            Name = Guid.NewGuid().ToString("N").PadRight(nameLength, 'p'),
            Description = "Synthetic product",
            Price = price
        };
}
