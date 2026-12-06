using System.Net;
using System.Net.Http.Json;
using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Application.DTOs.Categories;
using ECommerce.Application.DTOs.Discounts;
using ECommerce.Application.DTOs.Products;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class CatalogIntegrityTests(ApiFixture fixture)
{
    [Fact(Explicit = true)]
    public async Task Cor05_DiscountReferencedCategoryDeletionReturnsConflictAndKeepsBothRecords()
    {
        var ct = TestContext.Current.CancellationToken;
        using var admin = await fixture.SignInAsync("Admin");
        var category = await CreateCategoryAsync(admin);
        var starts = DateTimeOffset.UtcNow.AddDays(2);
        var discount = await admin.PostAsync<DiscountDto>("/api/discounts", new SaveDiscountDto
        {
            Name = "Synthetic category discount",
            Type = DiscountType.Percentage,
            Value = 10m,
            CategoryId = category.Id,
            StartDate = starts,
            EndDate = starts.AddDays(1)
        }, HttpStatusCode.Created);

        fixture.Diagnostics.Drain();
        using var response = await admin.DeleteAsync($"/api/categories/{category.Id}", ct);
        var message = await response.ReadErrorMessageAsync();
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"Delete returned {(int)response.StatusCode}. Message: {message}");
        ReportSqlErrors();

        await using var db = fixture.OpenVerificationContext();
        Assert.True(await db.Categories.AnyAsync(row => row.Id == category.Id, ct));
        Assert.Equal(category.Id, await db.Discounts.Where(row => row.Id == discount.Id).Select(row => row.CategoryId).SingleAsync(ct));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact(Explicit = true)]
    public async Task Cor06_SimultaneousReparentingCannotCreateACategoryCycle()
    {
        var ct = TestContext.Current.CancellationToken;
        using var admin = await fixture.SignInAsync("Admin");
        using var manager = await fixture.SignInAsync("StoreManager");
        var left = await CreateCategoryAsync(admin);
        var right = await CreateCategoryAsync(admin);

        var outcome = await fixture.AtSaveAsync<Category>(
            token => admin.PutAsJsonAsync($"/api/categories/{left.Id}",
                new UpdateCategoryDto { Name = left.Name, ParentId = right.Id }, token),
            token => manager.PutAsJsonAsync($"/api/categories/{right.Id}",
                new UpdateCategoryDto { Name = right.Name, ParentId = left.Id }, token),
            commitFirstBeforeSecond: true);

        // Query only these rows. A recursive API traversal would be unsafe if the cycle exists.
        await using var db = fixture.OpenVerificationContext();
        var parents = await db.Categories.AsNoTracking().Where(row => row.Id == left.Id || row.Id == right.Id)
            .ToDictionaryAsync(row => row.Id, row => row.ParentId, ct);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"Each category points to the other: {parents[left.Id] == right.Id && parents[right.Id] == left.Id}.");
        Assert.False(parents[left.Id] == right.Id && parents[right.Id] == left.Id, "The two categories formed a cycle.");
        Assert.Contains(HttpStatusCode.OK, outcome.Codes);
        Assert.All(outcome.Codes, code => Assert.Contains(code,
            new[] { HttpStatusCode.OK, HttpStatusCode.BadRequest, HttpStatusCode.Conflict }));
    }

    [Fact(Explicit = true)]
    public async Task Cor06_SimultaneousPrimarySelectionLeavesExactlyOnePrimaryImage()
    {
        var ct = TestContext.Current.CancellationToken;
        using var admin = await fixture.SignInAsync("Admin");
        using var manager = await fixture.SignInAsync("StoreManager");
        var product = await admin.CreateProductAsync("Concurrent primary");
        var path = $"/api/products/{product.Id}/images";
        var original = await AddImageAsync(admin, path, "original");
        var left = await AddImageAsync(admin, path, "left");
        var right = await AddImageAsync(admin, path, "right");
        Assert.True(original.IsPrimary);
        Assert.False(left.IsPrimary);
        Assert.False(right.IsPrimary);

        var outcome = await fixture.AtSaveAsync<ProductImage>(
            token => admin.PutAsync($"{path}/{left.Id}/primary", null, token),
            token => manager.PutAsync($"{path}/{right.Id}/primary", null, token),
            commitFirstBeforeSecond: true);

        await using var db = fixture.OpenVerificationContext();
        var images = await db.ProductImages.AsNoTracking().Where(row => row.ProductId == product.Id).ToListAsync(ct);
        Assert.Equal(3, images.Count);
        var primaries = images.Where(row => row.IsPrimary).ToArray();
        TestContext.Current.TestOutputHelper?.WriteLine($"Committed primary images: {primaries.Length}.");
        Assert.Contains(Assert.Single(primaries).Id, new[] { left.Id, right.Id });
        Assert.Contains(HttpStatusCode.NoContent, outcome.Codes);
        Assert.All(outcome.Codes, code => Assert.Contains(code, new[] { HttpStatusCode.NoContent, HttpStatusCode.Conflict }));
    }

    internal static Task<CategoryDto> CreateCategoryAsync(HttpClient client) =>
        client.PostAsync<CategoryDto>("/api/categories", new CreateCategoryDto { Name = $"Integration {Guid.NewGuid():N}" },
            HttpStatusCode.Created);

    private static Task<ProductImageDto> AddImageAsync(HttpClient client, string path, string name) =>
        client.PostAsync<ProductImageDto>(path, new AddProductImageDto { ImageUrl = $"https://example.test/{name}.png" },
            HttpStatusCode.Created);

    private void ReportSqlErrors() => TestContext.Current.TestOutputHelper?.WriteLine(
        $"Server exceptions: {string.Join("; ", fixture.Diagnostics.Drain())}");
}
