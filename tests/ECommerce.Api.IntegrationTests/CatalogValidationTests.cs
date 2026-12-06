using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Application.DTOs.Categories;
using ECommerce.Application.DTOs.Products;
using ECommerce.Domain.Enums;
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
        var description = new string('d', 2000);
        var brand = new string('b', 100);
        var product = await staff.PostAsync<ProductDto>("/api/products", new
        {
            Name = $"  {create.Name}  ",
            Description = $"  {description}  ",
            Brand = $"  {brand}  ",
            create.Price,
            create.CategoryId
        }, HttpStatusCode.Created);
        var url = ImageUrl(500);
        await staff.PostAsync<ProductImageDto>($"/api/products/{product.Id}/images",
            new { ImageUrl = $"  {url}  ", DisplayOrder = 0 }, HttpStatusCode.Created);

        var overPrice = NewProduct(category.Id, price: 1_000_000_000.00m);
        using var rejected = await staff.PostAsJsonAsync("/api/products", overPrice, ct);
        await AssertValidationAsync(rejected, "Price", ct);

        await using var db = fixture.OpenVerificationContext();
        var row = Assert.Single(await db.Products.AsNoTracking().Where(row => row.CategoryId == category.Id).ToListAsync(ct));
        Assert.Equal((create.Name, description, brand, create.Price), (row.Name, row.Description, row.Brand, row.Price));
        Assert.Equal(url, await db.ProductImages.Where(row => row.ProductId == product.Id).Select(row => row.ImageUrl).SingleAsync(ct));

        var newName = new string('n', 150);
        using var edited = await staff.PutAsJsonAsync($"/api/products/{product.Id}", new
        {
            Name = $"  {newName}  ",
            Description = "  ",
            Brand = $"  {brand}  ",
            Price = 0.010m,
            create.CategoryId,
            Status = ProductStatus.Active
        }, ct);
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        var changed = await db.Products.AsNoTracking().SingleAsync(item => item.Id == product.Id, ct);
        Assert.Equal((newName, "", brand, 0.01m), (changed.Name, changed.Description, changed.Brand, changed.Price));
    }

    [Theory]
    [InlineData("NameOver150", "Name")]
    [InlineData("NullDescription", "Description")]
    [InlineData("FractionalCent", "Price")]
    [InlineData("DescriptionOver2000", "Description")]
    [InlineData("BrandOver100", "Brand")]
    [InlineData("PriceOverLimit", "Price")]
    public async Task Cor04_InvalidProductRequestsReturnClientErrorsWithoutPersistence(string scenario, string field)
    {
        var ct = TestContext.Current.CancellationToken;
        using var staff = await fixture.SignInAsync("StoreManager");
        var category = await CatalogIntegrityTests.CreateCategoryAsync(staff);
        var request = new UpdateProductDto
        {
            CategoryId = category.Id,
            Name = new string('p', scenario == "NameOver150" ? 151 : 40),
            Description = scenario switch { "NullDescription" => null, "DescriptionOver2000" => new string('d', 2001), _ => "New description" },
            Brand = scenario == "BrandOver100" ? new string('b', 101) : "New brand",
            Price = scenario switch { "FractionalCent" => 19.995m, "PriceOverLimit" => 1_000_000_000m, _ => 19.99m },
            Status = ProductStatus.Active
        };

        fixture.Diagnostics.Drain();
        using var response = await staff.PostAsJsonAsync("/api/products", request, ct);
        await using var db = fixture.OpenVerificationContext();
        var persisted = await db.Products.AsNoTracking().Where(row => row.CategoryId == category.Id).ToListAsync(ct);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"HTTP {(int)response.StatusCode}; committed price(s): {string.Join(", ", persisted.Select(row => row.Price))}; " +
            $"server exceptions: {string.Join("; ", fixture.Diagnostics.Drain())}");
        await AssertValidationAsync(response, field, ct);
        Assert.Empty(persisted);

        var original = await staff.PostAsync<ProductDto>("/api/products",
            NewProduct(category.Id, price: 42.50m), HttpStatusCode.Created);
        using var edited = await staff.PutAsJsonAsync($"/api/products/{original.Id}", request, ct);
        await AssertValidationAsync(edited, field, ct);
        var saved = Assert.Single(await db.Products.AsNoTracking().Where(row => row.CategoryId == category.Id).ToListAsync(ct));
        Assert.Equal((original.Id, original.Name, original.Description, original.Brand, original.Price, original.UpdatedAt),
            (saved.Id, saved.Name, saved.Description, saved.Brand, saved.Price, saved.UpdatedAt));
    }

    [Fact]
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
        await AssertValidationAsync(response, "ImageUrl", ct);
    }

    [Fact]
    public async Task CategoryImageUrl_EnforcesTrimmedBoundaryOnCreateAndUpdate()
    {
        var ct = TestContext.Current.CancellationToken;
        using var staff = await fixture.SignInAsync("StoreManager");
        var parent = await CatalogIntegrityTests.CreateCategoryAsync(staff);
        var firstUrl = ImageUrl(500);
        var secondUrl = firstUrl[..^1] + "y";
        var invalidUrl = $"  {ImageUrl(501)}  ";
        var name = $"Image boundary {Guid.NewGuid():N}";
        var rejectedName = $"Rejected {Guid.NewGuid():N}";

        var created = await staff.PostAsync<CategoryDto>("/api/categories", new
        {
            Name = name, ImageUrl = $"  {firstUrl}  ", ParentId = parent.Id
        }, HttpStatusCode.Created);
        Assert.Equal(firstUrl, created.ImageUrl);

        using var editedResponse = await staff.PutAsJsonAsync($"/api/categories/{created.Id}", new
        {
            Name = name, ImageUrl = $"  {secondUrl}  ", ParentId = parent.Id, Description = "Saved description"
        }, ct);
        var edited = await editedResponse.ReadAsync<CategoryDto>(HttpStatusCode.OK);
        Assert.Equal(secondUrl, edited.ImageUrl);

        using var rejectedCreate = await staff.PostAsJsonAsync("/api/categories",
            new { Name = rejectedName, ImageUrl = invalidUrl }, ct);
        using var rejectedUpdate = await staff.PutAsJsonAsync($"/api/categories/{created.Id}",
            new { Name = rejectedName, Description = "Rejected description", ImageUrl = invalidUrl }, ct);
        const string message = "Category image URL cannot exceed 500 characters.";
        await AssertValidationAsync(rejectedCreate, "ImageUrl", ct, message);
        await AssertValidationAsync(rejectedUpdate, "ImageUrl", ct, message);

        await using var db = fixture.OpenVerificationContext();
        var saved = await db.Categories.AsNoTracking().SingleAsync(row => row.Id == created.Id, ct);
        Assert.Equal((name, "Saved description", secondUrl, (int?)parent.Id),
            (saved.Name, saved.Description, saved.ImageUrl, saved.ParentId));
        Assert.False(await db.Categories.AnyAsync(row => row.Name == rejectedName, ct));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CategoryImageUrl_NullOrOmittedIsAcceptedAndClearsAnExistingImage(bool omit)
    {
        var ct = TestContext.Current.CancellationToken;
        using var staff = await fixture.SignInAsync("StoreManager");
        var name = $"Optional image {Guid.NewGuid():N}";
        object request = omit ? new { Name = name } : new { Name = name, ImageUrl = (string?)null };

        var created = await staff.PostAsync<CategoryDto>("/api/categories", request, HttpStatusCode.Created);
        Assert.Null(created.ImageUrl);
        var path = $"/api/categories/{created.Id}";
        using var added = await staff.PutAsJsonAsync(path, new { Name = name, ImageUrl = ImageUrl(500) }, ct);
        Assert.Equal(ImageUrl(500), (await added.ReadAsync<CategoryDto>(HttpStatusCode.OK)).ImageUrl);

        using var cleared = await staff.PutAsJsonAsync(path, request, ct);
        Assert.Null((await cleared.ReadAsync<CategoryDto>(HttpStatusCode.OK)).ImageUrl);
        await using var db = fixture.OpenVerificationContext();
        Assert.Null(await db.Categories.Where(row => row.Id == created.Id).Select(row => row.ImageUrl).SingleAsync(ct));
    }

    private static async Task AssertValidationAsync(HttpResponseMessage response, string field, CancellationToken ct,
        string? expectedMessage = null)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var details = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
        var errors = details.RootElement.GetProperty("errors").GetProperty(field);
        Assert.NotEmpty(errors.EnumerateArray());
        if (expectedMessage is not null)
        {
            Assert.Contains(errors.EnumerateArray(), error => error.GetString() == expectedMessage);
        }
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
