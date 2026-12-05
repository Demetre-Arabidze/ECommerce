using System.Net;
using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Application.DTOs.Categories;
using ECommerce.Application.DTOs.Common;
using ECommerce.Application.DTOs.Dashboard;
using ECommerce.Application.DTOs.Products;
using ECommerce.Domain.Enums;

namespace ECommerce.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class AuthorizationTests(ApiFixture fixture)
{
    private static CancellationToken TestCancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GuestCanReadPublicCategoriesAndActiveProducts()
    {
        using var staff = await fixture.SignInAsync("Admin");
        var product = await staff.CreateProductAsync("Public product");
        using var guest = fixture.CreateClient();

        var categories = await guest.GetAsync<List<CategoryDto>>("/api/categories");
        var products = await guest.GetAsync<PagedResult<ProductDto>>($"/api/products?categoryId={product.CategoryId}");
        var detail = await guest.GetAsync<ProductDto>($"/api/products/{product.Id}");

        Assert.Contains(categories, category => category.Id == product.CategoryId && category.Name == product.CategoryName);
        Assert.Equal(1, products.TotalCount);
        Assert.Equal(product.Id, Assert.Single(products.Items).Id);
        Assert.Equal(product.Id, detail.Id);
        Assert.Equal(ProductStatus.Active, detail.Status);
    }

    [Fact]
    public async Task CustomerCannotReadStaffDashboardOrProductEndpoints()
    {
        using var staff = await fixture.SignInAsync("StoreManager");
        var product = await staff.CreateProductAsync("Restricted product");
        using var customer = await fixture.SignInAsync("Customer");

        var staffProduct = $"/api/products/admin/{product.Id}";
        foreach (var path in new[] { "/api/dashboard/summary", "/api/products/admin", staffProduct, $"{staffProduct}/images", $"{staffProduct}/specifications" })
        {
            using var response = await customer.GetAsync(path, TestCancellation);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Empty(await response.Content.ReadAsByteArrayAsync(TestCancellation));
        }
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("StoreManager")]
    public async Task StaffCanReadDashboard(string role)
    {
        using var staff = await fixture.SignInAsync(role);

        var dashboard = await staff.GetAsync<DashboardDto>("/api/dashboard/summary");

        Assert.Equal(dashboard.TotalProducts, dashboard.ActiveProducts + dashboard.InactiveProducts);
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("StoreManager")]
    public async Task InactiveProductIsVisibleToStaffAndHiddenFromThePublic(string role)
    {
        using var staff = await fixture.SignInAsync(role);
        var product = await staff.CreateProductAsync("Inactive product");
        await staff.DeactivateProductAsync(product);
        using var guest = fixture.CreateClient();

        var query = $"categoryId={product.CategoryId}&status={(int)ProductStatus.Inactive}";
        var staffPage = await staff.GetAsync<PagedResult<ProductDto>>($"/api/products/admin?{query}");
        var staffDetail = await staff.GetAsync<ProductDto>($"/api/products/admin/{product.Id}");
        var publicPage = await guest.GetAsync<PagedResult<ProductDto>>($"/api/products?{query}");
        using var publicDetail = await guest.GetAsync($"/api/products/{product.Id}", TestCancellation);

        Assert.Equal(1, staffPage.TotalCount);
        Assert.Equal(product.Id, Assert.Single(staffPage.Items).Id);
        Assert.Equal(product.Id, staffDetail.Id);
        Assert.Equal(ProductStatus.Inactive, staffDetail.Status);
        Assert.Equal(0, publicPage.TotalCount);
        Assert.Empty(publicPage.Items);
        Assert.Equal(HttpStatusCode.NotFound, publicDetail.StatusCode);
    }

    [Fact]
    public async Task OnlyAdminCanSoftDeleteAProduct()
    {
        using var manager = await fixture.SignInAsync("StoreManager");
        var product = await manager.CreateProductAsync("Delete product");
        using var admin = await fixture.SignInAsync("Admin");
        var path = $"/api/products/{product.Id}";

        using var forbidden = await manager.DeleteAsync(path, TestCancellation);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Empty(await forbidden.Content.ReadAsByteArrayAsync(TestCancellation));
        Assert.Equal(ProductStatus.Active, (await admin.GetAsync<ProductDto>($"/api/products/admin/{product.Id}")).Status);

        using var deleted = await admin.DeleteAsync(path, TestCancellation);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(ProductStatus.Inactive, (await admin.GetAsync<ProductDto>($"/api/products/admin/{product.Id}")).Status);
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("StoreManager")]
    public async Task StaffOnlyTokenCannotReadCustomerResources(string role)
    {
        using var staff = await fixture.SignInAsync(role);
        foreach (var path in new[] { "/api/cart", "/api/addresses", "/api/orders/my" })
        {
            using var response = await staff.GetAsync(path, TestCancellation);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Empty(await response.Content.ReadAsByteArrayAsync(TestCancellation));
        }
    }
}
