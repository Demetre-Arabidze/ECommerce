using ECommerce.Application.DTOs.Products;
using ECommerce.Application.Exceptions;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using NSubstitute;
using static ECommerce.Application.Tests.Products.ProductFixture;
using static ECommerce.Application.Tests.TestHelpers.CommerceFixtures;

namespace ECommerce.Application.Tests.Products;

public sealed class ProductSpecificationTests
{
    private const int SpecId = 8;
    private readonly ProductFixture _fixture = new();

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task ReadSpecifications_MapsPublicOrStaffDataIncludingEmptyResult(bool staff, bool hasSpecs)
    {
        var product = Product(ProductId);
        product.Status = staff ? ProductStatus.Inactive : ProductStatus.Active;
        _fixture.Products.GetByIdAsync(ProductId).Returns(product);
        _fixture.Products.ExistsAsync(ProductId).Returns(true);
        ProductSpecification[] specs = hasSpecs ? [Specification()] : [];
        _fixture.Products.GetSpecificationsAsync(ProductId).Returns(specs);

        var result = staff
            ? await _fixture.Service.GetStaffSpecificationsAsync(ProductId)
            : await _fixture.Service.GetSpecificationsAsync(ProductId);

        Assert.Equal(specs.Select(item => (item.Id, item.ProductId, item.Name, item.Value)),
            result.Select(item => (item.Id, item.ProductId, item.Name, item.Value)));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public async Task ReadSpecifications_MissingOrPublicInactiveProduct_RejectsBeforeReading(bool staff, bool inactive)
    {
        var product = Product(ProductId);
        product.Status = ProductStatus.Inactive;
        _fixture.Products.GetByIdAsync(ProductId).Returns(inactive ? product : null);
        _fixture.Products.ExistsAsync(ProductId).Returns(false);

        await Assert.ThrowsAsync<NotFoundException>(() => staff
            ? _fixture.Service.GetStaffSpecificationsAsync(ProductId)
            : _fixture.Service.GetSpecificationsAsync(ProductId));
        await _fixture.Products.DidNotReceive().GetSpecificationsAsync(ProductId);
    }

    [Fact]
    public async Task AddSpecificationAsync_ChecksTrimmedNameAndMapsSavedValues()
    {
        _fixture.Products.ExistsAsync(ProductId).Returns(true);
        ProductSpecification? inserted = null;
        _fixture.Specifications.When(repository => repository.AddAsync(Arg.Any<ProductSpecification>())).Do(call =>
        {
            inserted = call.Arg<ProductSpecification>();
            inserted.Id = SpecId;
        });

        var result = await _fixture.Service.AddSpecificationAsync(ProductId,
            new AddProductSpecificationDto { Name = " Input ", Value = " USB-C " });

        var entity = Assert.IsType<ProductSpecification>(inserted);
        Assert.Equal((ProductId, "Input", "USB-C"), (entity.ProductId, entity.Name, entity.Value));
        Assert.Equal((SpecId, ProductId, "Input", "USB-C"), (result.Id, result.ProductId, result.Name, result.Value));
        await _fixture.Products.Received(1).SpecificationNameExistsAsync(ProductId, "Input");
        await _fixture.Work.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateSpecificationAsync_ExcludesCurrentIdFromNameCheckAndTrimsEdit()
    {
        var entity = ArrangeExisting();
        _fixture.Products.SpecificationNameExistsAsync(ProductId, "Input").Returns(true);

        var result = await _fixture.Service.UpdateSpecificationAsync(ProductId, SpecId,
            new UpdateProductSpecificationDto { Name = " Input ", Value = " HDMI " });

        Assert.Equal(("Input", "HDMI"), (entity.Name, entity.Value));
        Assert.Equal((SpecId, ProductId, "Input", "HDMI"), (result.Id, result.ProductId, result.Name, result.Value));
        await _fixture.Products.Received(1).SpecificationNameExistsAsync(ProductId, "Input", SpecId);
        await _fixture.Work.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AddOrUpdateSpecificationAsync_WhenNameExists_RejectsWithoutMutation(bool update)
    {
        var entity = ArrangeExisting();
        _fixture.Products.SpecificationNameExistsAsync(ProductId, "Duplicate", update ? SpecId : null).Returns(true);

        await Assert.ThrowsAsync<ConflictException>(() => Save(update, " Duplicate ", " Changed "));

        Assert.Equal(("Input", "USB-C"), (entity.Name, entity.Value));
        await _fixture.AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(101, 1)]
    [InlineData(1, 501)]
    public async Task AddSpecificationAsync_RejectsBlankOrOversizedFields(int nameLength, int valueLength)
    {
        _fixture.Products.ExistsAsync(ProductId).Returns(true);

        await Assert.ThrowsAsync<BadRequestException>(() =>
            Save(false, $" {new string('N', nameLength)} ", $" {new string('V', valueLength)} "));
        await _fixture.AssertNoWritesAsync();
    }

    [Fact]
    public async Task DeleteSpecificationAsync_DeletesOwnedEntityThenSaves()
    {
        var entity = ArrangeExisting();

        await _fixture.Service.DeleteSpecificationAsync(ProductId, SpecId);

        Received.InOrder(() =>
        {
            _fixture.Specifications.Delete(entity);
            _ = _fixture.Work.SaveChangesAsync(Arg.Any<CancellationToken>());
        });
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task UpdateOrDeleteSpecificationAsync_RejectsMissingOrForeignSpecification(bool delete, bool foreign)
    {
        _fixture.Products.ExistsAsync(ProductId).Returns(true);
        _fixture.Products.GetSpecificationAsync(ProductId, SpecId).Returns((ProductSpecification?)null);
        if (foreign)
        {
            var entity = Specification();
            entity.ProductId = 9;
            _fixture.Products.GetSpecificationAsync(9, SpecId).Returns(entity);
        }

        await Assert.ThrowsAsync<NotFoundException>(() => delete
            ? _fixture.Service.DeleteSpecificationAsync(ProductId, SpecId)
            : Save(true, "Input", "HDMI"));

        await _fixture.Products.Received(1).GetSpecificationAsync(ProductId, SpecId);
        await _fixture.AssertNoWritesAsync();
    }

    [Fact]
    public async Task SpecificationWrites_ForMissingProduct_DoNotWrite()
    {
        _fixture.Products.ExistsAsync(ProductId).Returns(false);

        await Assert.ThrowsAsync<NotFoundException>(() => Save(false, "Input", "HDMI"));
        await Assert.ThrowsAsync<NotFoundException>(() => Save(true, "Input", "HDMI"));
        await Assert.ThrowsAsync<NotFoundException>(() => _fixture.Service.DeleteSpecificationAsync(ProductId, SpecId));
        await _fixture.AssertNoWritesAsync();
    }

    private Task Save(bool update, string name, string value) => update
        ? _fixture.Service.UpdateSpecificationAsync(ProductId, SpecId, new UpdateProductSpecificationDto { Name = name, Value = value })
        : _fixture.Service.AddSpecificationAsync(ProductId, new AddProductSpecificationDto { Name = name, Value = value });

    private ProductSpecification ArrangeExisting()
    {
        var entity = Specification();
        _fixture.Products.ExistsAsync(ProductId).Returns(true);
        _fixture.Products.GetSpecificationAsync(ProductId, SpecId).Returns(entity);
        return entity;
    }

    private static ProductSpecification Specification() => new()
    {
        Id = SpecId, ProductId = ProductId, Name = "Input", Value = "USB-C"
    };
}
