using ECommerce.Application.DTOs.Products;
using ECommerce.Application.Exceptions;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using NSubstitute;
using static ECommerce.Application.Tests.Products.ProductFixture;
using static ECommerce.Application.Tests.TestHelpers.CommerceFixtures;

namespace ECommerce.Application.Tests.Products;

public sealed class ProductLifecycleTests
{
    private const int CategoryId = 3;
    private readonly ProductFixture _fixture = new();

    [Fact]
    public async Task CreateAsync_UsesZeroOpeningStockAndReloadsEnrichedProductAfterSave()
    {
        var request = CreateRequest();
        var capture = ArrangeCreate();

        var result = await _fixture.Service.CreateAsync(request);

        var entity = capture();
        Assert.Equal(("Speaker", "Portable audio", "Audio Works", CategoryId, 19.99m, 2, 0, ProductStatus.Active),
            (entity.Name, entity.Description, entity.Brand, entity.CategoryId, entity.Price, entity.MinimumStock, entity.Stock, entity.Status));
        Assert.Empty(entity.Images);
        Assert.Empty(entity.Specifications);
        Assert.Equal((ProductId, "Audio", 14.99m, 4.25m, 8),
            (result.Id, result.CategoryName, result.Pricing.FinalPrice, result.AverageRating, result.ReviewCount));
        Received.InOrder(() =>
        {
            _ = _fixture.Products.AddAsync(entity);
            _ = _fixture.Work.SaveChangesAsync(Arg.Any<CancellationToken>());
            _ = _fixture.Products.GetReadOnlyByIdAsync(ProductId);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateOrUpdate_Cor04_RejectsFractionalCentsBeforeWriting(bool update)
    {
        var entity = Product(ProductId);
        _fixture.Products.GetWithCategoryByIdAsync(ProductId).Returns(entity);
        var original = (entity.Name, entity.Price, entity.UpdatedAt);
        var create = CreateRequest();
        var edit = UpdateRequest();
        create.Price = edit.Price = 19.995m;

        var error = await Assert.ThrowsAsync<BadRequestException>(() => update
            ? _fixture.Service.UpdateAsync(ProductId, edit)
            : _fixture.Service.CreateAsync(create));
        Assert.Contains("two decimal places", error.Message);
        Assert.Equal(original, (entity.Name, entity.Price, entity.UpdatedAt));
        await _fixture.AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(ProductStatus.Active, ProductStatus.Inactive)]
    [InlineData(ProductStatus.Inactive, ProductStatus.Active)]
    public async Task UpdateAsync_ChangesCatalogFieldsWithoutChangingStockOrMedia(ProductStatus previous, ProductStatus next)
    {
        var entity = Product(ProductId, stock: 12);
        entity.Status = previous;
        var image = new ProductImage { Id = 18, ProductId = ProductId, ImageUrl = "https://example.test/original" };
        var spec = new ProductSpecification { Id = 19, ProductId = ProductId, Name = "Input", Value = "USB-C" };
        entity.Images.Add(image);
        entity.Specifications.Add(spec);
        _fixture.Products.GetWithCategoryByIdAsync(ProductId).Returns(entity);
        _fixture.Products.GetReadOnlyByIdAsync(ProductId).Returns(_ =>
        {
            entity.Category = new Category { Id = CategoryId, Name = "Audio" };
            return entity;
        });
        _fixture.Categories.ExistsAsync(CategoryId).Returns(true);
        _fixture.ArrangeDetailEnrichment();
        var request = UpdateRequest(next);
        request.Images.Add(new ProductImageDto { ImageUrl = "https://example.test/ignored" });

        var result = await _fixture.Service.UpdateAsync(ProductId, request);

        Assert.Equal(("Speaker", "Portable audio", "Audio Works", CategoryId, 19.99m, 7, 12, next),
            (entity.Name, entity.Description, entity.Brand, entity.CategoryId, entity.Price, entity.MinimumStock, entity.Stock, entity.Status));
        Assert.Same(image, Assert.Single(entity.Images));
        Assert.Same(spec, Assert.Single(entity.Specifications));
        Assert.NotNull(entity.UpdatedAt);
        Assert.Equal(("Audio", 14.99m, 4.25m, 8, 12, next),
            (result.CategoryName, result.Pricing.FinalPrice, result.AverageRating, result.ReviewCount, result.Stock, result.Status));
        Received.InOrder(() =>
        {
            _ = _fixture.Work.SaveChangesAsync(Arg.Any<CancellationToken>());
            _ = _fixture.Products.GetReadOnlyByIdAsync(ProductId);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateOrUpdateAsync_WithMissingCategory_RejectsBeforeWrites(bool update)
    {
        var entity = Product(ProductId);
        _fixture.Products.GetWithCategoryByIdAsync(ProductId).Returns(entity);
        _fixture.Categories.ExistsAsync(CategoryId).Returns(false);

        await Assert.ThrowsAsync<NotFoundException>(() => update
            ? _fixture.Service.UpdateAsync(ProductId, UpdateRequest())
            : _fixture.Service.CreateAsync(CreateRequest()));

        Assert.Equal(1, entity.CategoryId);
        await _fixture.AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(" ", 20, 0)]
    [InlineData("Speaker", 0, 0)]
    [InlineData("Speaker", 20, -1)]
    public async Task CreateAsync_WithInvalidCatalogFields_RejectsBeforeWrites(string name, int price, int minimum)
    {
        var request = CreateRequest();
        request.Name = name;
        request.Price = price;
        request.MinimumStock = minimum;

        await Assert.ThrowsAsync<BadRequestException>(() => _fixture.Service.CreateAsync(request));
        await _fixture.AssertNoWritesAsync();
    }

    [Fact]
    public async Task UpdateAsync_WithUnknownStatus_RejectsWithoutMutation()
    {
        var entity = Product(ProductId);
        _fixture.Products.GetWithCategoryByIdAsync(ProductId).Returns(entity);

        await Assert.ThrowsAsync<BadRequestException>(() => _fixture.Service.UpdateAsync(ProductId, UpdateRequest((ProductStatus)99)));

        Assert.Equal(ProductStatus.Active, entity.Status);
        Assert.Null(entity.UpdatedAt);
        await _fixture.AssertNoWritesAsync();
    }

    [Fact]
    public async Task UpdateOrDeleteAsync_ForMissingProduct_RejectsWithoutWriting()
    {
        _fixture.Products.GetWithCategoryByIdAsync(ProductId).Returns((Product?)null);
        _fixture.Products.GetByIdAsync(ProductId).Returns((Product?)null);

        await Assert.ThrowsAsync<NotFoundException>(() => _fixture.Service.UpdateAsync(ProductId, UpdateRequest()));
        await Assert.ThrowsAsync<NotFoundException>(() => _fixture.Service.DeleteAsync(ProductId));
        await _fixture.AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(ProductStatus.Active)]
    [InlineData(ProductStatus.Inactive)]
    public async Task DeleteAsync_SoftDeletesAndPreservesProductIdentityAndStock(ProductStatus initial)
    {
        var entity = Product(ProductId, stock: 12);
        entity.Status = initial;
        _fixture.Products.GetByIdAsync(ProductId).Returns(entity);

        await _fixture.Service.DeleteAsync(ProductId);

        Assert.Equal((ProductId, 12, ProductStatus.Inactive), (entity.Id, entity.Stock, entity.Status));
        Assert.NotNull(entity.UpdatedAt);
        _fixture.Products.DidNotReceive().Delete(Arg.Any<Product>());
        await _fixture.Work.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private Func<Product> ArrangeCreate()
    {
        _fixture.Categories.ExistsAsync(CategoryId).Returns(true);
        _fixture.ArrangeDetailEnrichment();
        Product? inserted = null;
        _fixture.Products.When(repository => repository.AddAsync(Arg.Any<Product>())).Do(call =>
        {
            inserted = call.Arg<Product>();
            inserted.Id = ProductId;
        });
        _fixture.Products.GetReadOnlyByIdAsync(ProductId).Returns(_ =>
        {
            var entity = Assert.IsType<Product>(inserted);
            entity.Category = new Category { Id = CategoryId, Name = "Audio" };
            return entity;
        });
        return () => Assert.IsType<Product>(inserted);
    }

    private static CreateProductDto CreateRequest() => new()
    {
        Name = " Speaker ", Description = " Portable audio ", Brand = " Audio Works ",
        CategoryId = CategoryId, Price = 19.99m, MinimumStock = 2
    };

    private static UpdateProductDto UpdateRequest(ProductStatus status = ProductStatus.Active) => new()
    {
        Name = " Speaker ", Description = " Portable audio ", Brand = " Audio Works ",
        CategoryId = CategoryId, Price = 19.99m, MinimumStock = 7, Status = status
    };
}
