using ECommerce.Application.DTOs.Common;
using ECommerce.Application.DTOs.ProductReviews;
using ECommerce.Application.DTOs.Products;
using ECommerce.Application.Exceptions;
using ECommerce.Application.Tests.TestHelpers;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using NSubstitute;
using static ECommerce.Application.Tests.Products.ProductFixture;
using static ECommerce.Application.Tests.TestHelpers.CommerceFixtures;

namespace ECommerce.Application.Tests.Products;

public sealed class ProductServiceTests
{
    private readonly ProductFixture _fixture = new();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetProductPage_PassesFiltersAndBatchesPricesAndRatings(bool staff)
    {
        var first = Product(ProductId, price: 39.99m);
        first.Status = staff ? ProductStatus.Inactive : ProductStatus.Active;
        first.Category = new Category { Id = first.CategoryId, Name = "Audio" };
        first.Images =
        [
            new ProductImage { Id = 1, DisplayOrder = 0, ImageUrl = "https://example.test/fallback" },
            new ProductImage { Id = 2, DisplayOrder = 2, IsPrimary = true, ImageUrl = "https://example.test/primary" }
        ];
        var second = Product(8, price: 20m);
        second.Status = first.Status;
        var page = new PagedResult<Product> { Items = [first, second], PageNumber = 2, PageSize = 2, TotalCount = 5 };
        var query = new StaffProductQueryParameters
        {
            Status = ProductStatus.Inactive, Search = "speaker", Brand = "audio", CategoryId = 1,
            MinPrice = 10m, MaxPrice = 50m, InStock = true, SortBy = " PriceAsc ", PageNumber = 2, PageSize = 2
        };
        _fixture.Products.GetActiveProductsAsync(query).Returns(page);
        _fixture.Products.GetStaffProductsAsync(query).Returns(page);
        _fixture.Pricing.ReturnPrices((ProductId, Price(39.99m, 34.99m, 5m, "Launch")), (8, Price(20m, 20m)));
        _fixture.Reviews.GetRatingSummariesAsync(Arg.Any<IEnumerable<int>>()).Returns(
            new Dictionary<int, ProductRatingSummaryDto> { [ProductId] = new() { AverageRating = 4.5m, TotalReviews = 2 } });

        var result = staff
            ? await _fixture.Service.GetStaffProductsAsync(query)
            : await _fixture.Service.GetAllAsync(query);

        Assert.Equal((5, 2, 2, 3, true, true),
            (result.TotalCount, result.PageNumber, result.PageSize, result.TotalPages, result.HasPreviousPage, result.HasNextPage));
        Assert.Collection(result.Items,
            item =>
            {
                Assert.Equal((ProductId, first.Status, "Audio", 39.99m, 34.99m, 4.5m, 2),
                    (item.Id, item.Status, item.CategoryName, item.Price, item.Pricing.FinalPrice, item.AverageRating, item.ReviewCount));
                Assert.Equal("https://example.test/primary", item.PrimaryImageUrl);
            },
            item =>
            {
                Assert.Equal((8, 20m, 0m, 0), (item.Id, item.Pricing.FinalPrice, item.AverageRating, item.ReviewCount));
                Assert.Null(item.PrimaryImageUrl);
            });
        if (staff)
        {
            await _fixture.Products.Received(1).GetStaffProductsAsync(Arg.Is<StaffProductQueryParameters>(p =>
                p == query && p.Status == ProductStatus.Inactive));
        }
        else
        {
            await _fixture.Products.Received(1).GetActiveProductsAsync(query);
        }
        Assert.Equal((2, 2, "speaker", "audio", (int?)1, (decimal?)10m, (decimal?)50m, (bool?)true, " PriceAsc "),
            (query.PageNumber, query.PageSize, query.Search, query.Brand, query.CategoryId,
                query.MinPrice, query.MaxPrice, query.InStock, query.SortBy));
        await _fixture.Pricing.Received(1).GetPricesAsync(Arg.Is<IEnumerable<Product>>(items =>
            items.Select(item => item.Id).SequenceEqual(new[] { ProductId, 8 })));
        await _fixture.Reviews.Received(1).GetRatingSummariesAsync(Arg.Is<IEnumerable<int>>(ids =>
            ids.SequenceEqual(new[] { ProductId, 8 })));
        await _fixture.Pricing.DidNotReceive().GetPriceAsync(Arg.Any<Product>());
        await _fixture.Reviews.DidNotReceive().GetRatingSummaryAsync(Arg.Any<int>());
    }

    [Fact]
    public async Task GetAllAsync_ForEmptyPage_PreservesPagingAndReturnsNoProducts()
    {
        var query = new ProductQueryParameters { PageNumber = 3, PageSize = 20 };
        _fixture.Products.GetActiveProductsAsync(query).Returns(new PagedResult<Product> { PageNumber = 3, PageSize = 20 });
        _fixture.Pricing.ReturnPrices();
        _fixture.Reviews.GetRatingSummariesAsync(Arg.Any<IEnumerable<int>>())
            .Returns(new Dictionary<int, ProductRatingSummaryDto>());

        var result = await _fixture.Service.GetAllAsync(query);

        Assert.Empty(result.Items);
        Assert.Equal((0, 3, 20), (result.TotalCount, result.PageNumber, result.PageSize));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetProductDetail_UsesPublicOrStaffRepositoryAndEnriches(bool staff)
    {
        var product = Product(ProductId, price: 19.99m);
        product.Status = staff ? ProductStatus.Inactive : ProductStatus.Active;
        product.Specifications.Add(new ProductSpecification { Id = 25, ProductId = ProductId, Name = "Input", Value = "USB-C" });
        _fixture.Products.GetWithCategoryByIdAsync(ProductId).Returns(product);
        _fixture.Products.GetReadOnlyByIdAsync(ProductId).Returns(product);
        _fixture.ArrangeDetailEnrichment();

        var result = staff
            ? await _fixture.Service.GetStaffProductByIdAsync(ProductId)
            : await _fixture.Service.GetByIdAsync(ProductId);

        Assert.Equal((ProductId, product.Status, 19.99m, 14.99m, 4.25m, 8),
            (result.Id, result.Status, result.Price, result.Pricing.FinalPrice, result.AverageRating, result.ReviewCount));
        Assert.Equal("USB-C", Assert.Single(result.Specifications).Value);
        Assert.Null(result.PrimaryImageUrl);
        if (staff)
        {
            await _fixture.Products.Received(1).GetReadOnlyByIdAsync(ProductId);
        }
        else
        {
            await _fixture.Products.Received(1).GetWithCategoryByIdAsync(ProductId);
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task GetProductDetail_WhenNotFoundOrHiddenFromPublic_RejectsBeforeEnrichment(bool staff, bool inactive)
    {
        var product = Product(ProductId);
        product.Status = ProductStatus.Inactive;
        _fixture.Products.GetWithCategoryByIdAsync(ProductId).Returns(inactive ? product : null);
        _fixture.Products.GetReadOnlyByIdAsync(ProductId).Returns((Product?)null);

        await Assert.ThrowsAsync<NotFoundException>(() => staff
            ? _fixture.Service.GetStaffProductByIdAsync(ProductId)
            : _fixture.Service.GetByIdAsync(ProductId));

        Assert.Empty(_fixture.Pricing.ReceivedCalls());
        Assert.Empty(_fixture.Reviews.ReceivedCalls());
    }

    public static TheoryData<int, int, decimal?, decimal?, string?> InvalidQueries => new()
    {
        { 0, 10, null, null, null }, { 1, 0, null, null, null }, { 1, 101, null, null, null },
        { 1, 10, -1m, null, null }, { 1, 10, null, -1m, null }, { 1, 10, 5m, 4m, null },
        { 1, 10, null, null, "popular" }
    };

    [Theory]
    [MemberData(nameof(InvalidQueries))]
    public async Task GetAllAsync_WithInvalidPagingOrFilters_RejectsBeforeQuery(int page, int size, decimal? min, decimal? max, string? sort)
    {
        var query = new ProductQueryParameters { PageNumber = page, PageSize = size, MinPrice = min, MaxPrice = max, SortBy = sort };

        await Assert.ThrowsAsync<BadRequestException>(() => _fixture.Service.GetAllAsync(query));
        Assert.Empty(_fixture.Products.ReceivedCalls());
    }

    [Fact]
    public async Task GetStaffProductsAsync_WithUnknownStatus_RejectsBeforeQuery()
    {
        await Assert.ThrowsAsync<BadRequestException>(() =>
            _fixture.Service.GetStaffProductsAsync(new StaffProductQueryParameters { Status = (ProductStatus)99 }));
        Assert.Empty(_fixture.Products.ReceivedCalls());
    }
}
