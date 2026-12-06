using ECommerce.Application.DTOs.Products;
using ECommerce.Application.Exceptions;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using NSubstitute;
using static ECommerce.Application.Tests.Products.ProductFixture;
using static ECommerce.Application.Tests.TestHelpers.CommerceFixtures;

namespace ECommerce.Application.Tests.Products;

public sealed class ProductImageTests
{
    private readonly ProductFixture _fixture = new();

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task GetImages_PublicActiveOrStaffExistingProduct_MapsRepositorySequence(bool staff, bool hasImages)
    {
        var product = Product(ProductId);
        product.Status = staff ? ProductStatus.Inactive : ProductStatus.Active;
        _fixture.Products.GetByIdAsync(ProductId).Returns(product);
        _fixture.Products.ExistsAsync(ProductId).Returns(true);
        ProductImage[] images = hasImages ? [Image(4, 8, true), Image(5, 1)] : [];
        _fixture.Products.GetImagesAsync(ProductId).Returns(images);

        var result = staff ? await _fixture.Service.GetStaffImagesAsync(ProductId) : await _fixture.Service.GetImagesAsync(ProductId);

        Assert.Equal(images.Select(image => (image.Id, image.ProductId, image.ImageUrl, image.IsPrimary, image.DisplayOrder)),
            result.Select(image => (image.Id, image.ProductId, image.ImageUrl, image.IsPrimary, image.DisplayOrder)));
        await _fixture.Products.Received(1).GetImagesAsync(ProductId);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task GetImages_MissingOrPublicInactiveProduct_RejectsBeforeReadingImages(bool staff, bool inactive)
    {
        var product = Product(ProductId);
        product.Status = ProductStatus.Inactive;
        _fixture.Products.GetByIdAsync(ProductId).Returns(inactive ? product : null);
        _fixture.Products.ExistsAsync(ProductId).Returns(false);

        await Assert.ThrowsAsync<NotFoundException>(() => staff
            ? _fixture.Service.GetStaffImagesAsync(ProductId)
            : _fixture.Service.GetImagesAsync(ProductId));

        await _fixture.Products.DidNotReceive().GetImagesAsync(ProductId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AddImageAsync_SavesDisplayOrderAndMakesOnlyFirstImagePrimary(bool existing)
    {
        var previous = Image(4, 0, primary: true);
        ArrangeImages(existing ? [previous] : []);
        ProductImage? inserted = null;
        _fixture.Images.When(repository => repository.AddAsync(Arg.Any<ProductImage>())).Do(call =>
        {
            inserted = call.Arg<ProductImage>();
            inserted.Id = 12;
        });

        var result = await _fixture.Service.AddImageAsync(ProductId,
            new AddProductImageDto { ImageUrl = " https://example.test/new ", DisplayOrder = 6 });

        var saved = Assert.IsType<ProductImage>(inserted);
        Assert.Equal((ProductId, "https://example.test/new", 6, !existing),
            (saved.ProductId, saved.ImageUrl, saved.DisplayOrder, saved.IsPrimary));
        Assert.Equal((12, ProductId, "https://example.test/new", 6, !existing),
            (result.Id, result.ProductId, result.ImageUrl, result.DisplayOrder, result.IsPrimary));
        Assert.True(previous.IsPrimary);
        await _fixture.Work.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AddImageAsync_WithBlankUrl_RejectsWithoutWriting()
    {
        _fixture.Products.ExistsAsync(ProductId).Returns(true);

        await Assert.ThrowsAsync<BadRequestException>(() =>
            _fixture.Service.AddImageAsync(ProductId, new AddProductImageDto { ImageUrl = " " }));

        await _fixture.AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SetPrimaryImageAsync_SelectsTargetAndSavesEvenWhenAlreadyPrimary(bool alreadySelected)
    {
        var target = Image(5, 6, alreadySelected);
        var other = Image(4, 0, primary: !alreadySelected);
        ArrangeImages(other, target);
        _fixture.Products.GetImageAsync(ProductId, target.Id).Returns(target);

        await _fixture.Service.SetPrimaryImageAsync(ProductId, target.Id);

        Assert.Equal(target, Assert.Single(new[] { target, other }, image => image.IsPrimary));
        Assert.Equal((6, 0), (target.DisplayOrder, other.DisplayOrder));
        await _fixture.Work.Received(alreadySelected ? 1 : 2).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteImageAsync_PrimaryReplacementUsesDisplayOrderThenId()
    {
        var removed = Image(4, 0, primary: true);
        var higherOrder = Image(3, 9);
        var sameOrderHigherId = Image(8, 1);
        var replacement = Image(7, 1);
        ArrangeImages(removed, higherOrder, sameOrderHigherId, replacement);
        _fixture.Products.GetImageAsync(ProductId, removed.Id).Returns(removed);

        await _fixture.Service.DeleteImageAsync(ProductId, removed.Id);

        Assert.Same(replacement, Assert.Single(new[] { higherOrder, sameOrderHigherId, replacement }, image => image.IsPrimary));
        _fixture.Images.Received(1).Delete(removed);
        await _fixture.Work.Received(2).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeleteImageAsync_HandlesNonPrimaryOrLastImage(bool last)
    {
        var removed = Image(4, 0, last);
        var existingPrimary = Image(5, 8, true);
        ArrangeImages(last ? [removed] : [removed, existingPrimary]);
        _fixture.Products.GetImageAsync(ProductId, removed.Id).Returns(removed);

        await _fixture.Service.DeleteImageAsync(ProductId, removed.Id);

        _fixture.Images.Received(1).Delete(removed);
        if (!last)
        {
            Assert.True(existingPrimary.IsPrimary);
        }
        await _fixture.Work.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task SelectOrDeleteImageAsync_WhenImageIsMissingOrForeign_RejectsWithoutWriting(bool delete, bool foreign)
    {
        _fixture.Products.ExistsAsync(ProductId).Returns(true);
        _fixture.Products.GetImageAsync(ProductId, 12).Returns((ProductImage?)null);
        if (foreign)
        {
            var otherImage = Image(12, 0);
            otherImage.ProductId = 9;
            _fixture.Products.GetImageAsync(9, 12).Returns(otherImage);
        }

        await Assert.ThrowsAsync<NotFoundException>(() => delete
            ? _fixture.Service.DeleteImageAsync(ProductId, 12)
            : _fixture.Service.SetPrimaryImageAsync(ProductId, 12));

        await _fixture.Products.Received(1).GetImageAsync(ProductId, 12);
        await _fixture.AssertNoWritesAsync();
    }

    [Fact]
    public async Task ImageWrites_ForMissingProduct_StopBeforeImageLookupOrPersistence()
    {
        _fixture.Products.ExistsAsync(ProductId).Returns(false);

        await Assert.ThrowsAsync<NotFoundException>(() => _fixture.Service.AddImageAsync(ProductId, new AddProductImageDto()));
        await Assert.ThrowsAsync<NotFoundException>(() => _fixture.Service.SetPrimaryImageAsync(ProductId, 4));
        await Assert.ThrowsAsync<NotFoundException>(() => _fixture.Service.DeleteImageAsync(ProductId, 4));

        await _fixture.Products.DidNotReceive().GetImageAsync(ProductId, 4);
        await _fixture.AssertNoWritesAsync();
    }

    private void ArrangeImages(params ProductImage[] images)
    {
        _fixture.Products.ExistsAsync(ProductId).Returns(true);
        _fixture.Products.GetImagesAsync(ProductId).Returns(images);
    }

    private static ProductImage Image(int id, int order, bool primary = false) => new()
    {
        Id = id, ProductId = ProductId, DisplayOrder = order, IsPrimary = primary, ImageUrl = $"https://example.test/image-{id}"
    };
}
