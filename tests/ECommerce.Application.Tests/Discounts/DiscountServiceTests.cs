using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.DTOs.Discounts;
using ECommerce.Application.Exceptions;
using ECommerce.Application.Mappings;
using ECommerce.Application.Services;
using ECommerce.Application.Tests.TestHelpers;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using Mapster;
using MapsterMapper;
using NSubstitute;

namespace ECommerce.Application.Tests.Discounts;

public sealed class DiscountServiceTests
{
    private const int DiscountId = 42;
    private const int ProductId = 7;
    private const int CategoryId = 13;

    private readonly IDiscountRepository _discounts = Substitute.For<IDiscountRepository>();
    private readonly IProductRepository _products = Substitute.For<IProductRepository>();
    private readonly ICategoryRepository _categories = Substitute.For<ICategoryRepository>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly DiscountService _service;

    public DiscountServiceTests()
    {
        _unitOfWork.ExecuteCategoryMutationAsync(Arg.Any<Func<Task>>()).Returns(call => call.Arg<Func<Task>>()());
        var config = new TypeAdapterConfig();
        new MappingConfig().Register(config);
        _service = new DiscountService(_discounts, _products, _categories, _unitOfWork, new Mapper(config));
    }

    [Fact]
    public async Task GetAllAsync_MapsAllDiscountsAndTargetNames()
    {
        var productDiscount = ExistingDiscount();
        var categoryDiscount = new Discount
        {
            Id = 41,
            Name = "Category promotion",
            Value = 15m,
            Type = DiscountType.Percentage,
            CategoryId = CategoryId,
            Category = new Category { Id = CategoryId, Name = "Audio" },
            StartDate = productDiscount.StartDate,
            EndDate = productDiscount.EndDate,
            CreatedAt = productDiscount.CreatedAt
        };
        _discounts.GetAllWithTargetsAsync().Returns(new[] { productDiscount, categoryDiscount });

        var result = await _service.GetAllAsync();

        Assert.Collection(result,
            item => AssertMapped(productDiscount, item),
            item => AssertMapped(categoryDiscount, item));
    }

    [Fact]
    public async Task GetByIdAsync_ForExistingDiscount_MapsDetailsWithUtcSchedule()
    {
        var discount = ExistingDiscount();
        _discounts.GetDetailsAsync(discount.Id).Returns(discount);

        var result = await _service.GetByIdAsync(discount.Id);

        AssertMapped(discount, result);
        Assert.Equal(DateTimeKind.Utc, result.StartDate.Kind);
        Assert.Equal(DateTimeKind.Utc, result.EndDate.Kind);
        Assert.Equal(DateTimeKind.Utc, result.CreatedAt.Kind);
    }

    [Fact]
    public async Task GetByIdAsync_ForMissingDiscount_ThrowsNotFound()
    {
        _discounts.GetDetailsAsync(DiscountId).Returns((Discount?)null);

        await Assert.ThrowsAsync<NotFoundException>(() => _service.GetByIdAsync(DiscountId));
        await AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(null, null, ProductStatus.Active)]
    [InlineData(ProductId, null, ProductStatus.Active)]
    [InlineData(ProductId, null, ProductStatus.Inactive)]
    [InlineData(null, CategoryId, ProductStatus.Active)]
    public async Task CreateAsync_WithValidTarget_SavesNormalizedValuesAndReturnsMappedDiscount(
        int? productId, int? categoryId, ProductStatus productStatus)
    {
        var request = DiscountRequests.Valid();
        request.ProductId = productId;
        request.CategoryId = categoryId;
        var product = productId is int id ? new Product { Id = id, Name = "Headphones", Status = productStatus } : null;
        var category = categoryId is int idOfCategory ? new Category { Id = idOfCategory, Name = "Audio" } : null;
        var getInserted = ArrangeInsert(product, category);

        var result = await _service.CreateAsync(request);

        var inserted = getInserted();
        Assert.Equal("Summer sale", inserted.Name);
        Assert.Equal("Selected electronics", inserted.Description);
        Assert.Equal(DiscountType.FixedAmount, inserted.Type);
        Assert.Equal(12.34m, inserted.Value);
        Assert.True(inserted.IsActive);
        Assert.Equal(productId, inserted.ProductId);
        Assert.Equal(categoryId, inserted.CategoryId);
        Assert.Equal(new DateTime(2032, 5, 3, 6, 0, 0, DateTimeKind.Utc), inserted.StartDate);
        Assert.Equal(new DateTime(2032, 5, 4, 11, 30, 0, DateTimeKind.Utc), inserted.EndDate);
        Assert.Equal(DateTimeKind.Utc, inserted.StartDate.Kind);
        Assert.Equal(DateTimeKind.Utc, inserted.EndDate.Kind);
        Assert.Equal(DateTimeKind.Utc, inserted.CreatedAt.Kind);
        AssertMapped(inserted, result);

        await _discounts.Received(1).AddAsync(inserted);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await _discounts.Received(1).GetDetailsAsync(DiscountId);
    }

    public static TheoryData<DiscountType, decimal> ValidValueBoundaries => new()
    {
        { DiscountType.Percentage, 0.01m },
        { DiscountType.Percentage, 100m },
        { DiscountType.FixedAmount, 0.01m },
        { DiscountType.FixedAmount, 9999999999999999.99m },
        { DiscountType.FixedAmount, 1.230m }
    };

    [Theory]
    [MemberData(nameof(ValidValueBoundaries))]
    public async Task CreateAsync_WithSupportedMonetaryValue_PreservesValue(DiscountType type, decimal value)
    {
        var request = DiscountRequests.Valid();
        request.Type = type;
        request.Value = value;
        var getInserted = ArrangeInsert();

        var result = await _service.CreateAsync(request);

        Assert.Equal(value, getInserted().Value);
        Assert.Equal(value, result.Value);
        Assert.Equal(type, result.Type);
    }

    public static TheoryData<DiscountType, decimal> InvalidValues => new()
    {
        { DiscountType.Percentage, 0m },
        { DiscountType.Percentage, -1m },
        { DiscountType.Percentage, 100.01m },
        { DiscountType.Percentage, 12.345m },
        { DiscountType.FixedAmount, 0m },
        { DiscountType.FixedAmount, -0.01m },
        { DiscountType.FixedAmount, 1.234m },
        { DiscountType.FixedAmount, 10000000000000000m }
    };

    [Theory]
    [MemberData(nameof(InvalidValues))]
    public async Task CreateAsync_WithUnsupportedValue_RejectsBeforePersistence(DiscountType type, decimal value)
    {
        var request = DiscountRequests.Valid();
        request.Type = type;
        request.Value = value;

        await Assert.ThrowsAsync<BadRequestException>(() => _service.CreateAsync(request));
        await AssertNoWritesAsync();
    }

    [Fact]
    public async Task CreateAsync_WithUnknownType_RejectsBeforePersistence()
    {
        var request = DiscountRequests.Valid();
        request.Type = (DiscountType)999;

        await Assert.ThrowsAsync<BadRequestException>(() => _service.CreateAsync(request));
        await AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task CreateAsync_WhenEndIsAtOrBeforeStart_RejectsBeforePersistence(int endOffsetMinutes)
    {
        var request = DiscountRequests.Valid();
        request.EndDate = request.StartDate!.Value.ToOffset(TimeSpan.Zero).AddMinutes(endOffsetMinutes);

        await Assert.ThrowsAsync<BadRequestException>(() => _service.CreateAsync(request));
        await AssertNoWritesAsync();
    }

    [Fact]
    public async Task CreateAsync_WithBothTargets_RejectsBeforePersistence()
    {
        var request = DiscountRequests.Valid();
        request.ProductId = ProductId;
        request.CategoryId = CategoryId;
        _products.ExistsAsync(ProductId).Returns(true);
        _categories.ExistsAsync(CategoryId).Returns(true);

        await Assert.ThrowsAsync<BadRequestException>(() => _service.CreateAsync(request));
        await AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CreateAsync_WithMissingTarget_ThrowsNotFoundWithoutWriting(bool targetsProduct)
    {
        var request = DiscountRequests.Valid();
        request.ProductId = targetsProduct ? ProductId : null;
        request.CategoryId = targetsProduct ? null : CategoryId;
        _products.ExistsAsync(ProductId).Returns(false);
        _categories.ExistsAsync(CategoryId).Returns(false);

        await Assert.ThrowsAsync<NotFoundException>(() => _service.CreateAsync(request));
        await AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UpdateAsync_WithValidChanges_PersistsTypeTargetScheduleAndActiveState(bool active)
    {
        var discount = ExistingDiscount();
        discount.IsActive = !active;
        var originalCreatedAt = discount.CreatedAt;
        var category = new Category { Id = CategoryId, Name = "Audio" };
        _discounts.GetByIdAsync(discount.Id).Returns(discount);
        _categories.ExistsAsync(category.Id).Returns(true);
        _discounts.GetDetailsAsync(discount.Id).Returns(_ =>
        {
            discount.Product = null;
            discount.Category = category;
            return discount;
        });
        var request = DiscountRequests.Valid();
        request.Name = "  Updated promotion  ";
        request.Description = "   ";
        request.Type = DiscountType.Percentage;
        request.Value = 8.25m;
        request.CategoryId = category.Id;
        request.IsActive = active;

        var result = await _service.UpdateAsync(discount.Id, request);

        Assert.Equal("Updated promotion", discount.Name);
        Assert.Null(discount.Description);
        Assert.Equal(DiscountType.Percentage, discount.Type);
        Assert.Equal(8.25m, discount.Value);
        Assert.Equal(active, discount.IsActive);
        Assert.Null(discount.ProductId);
        Assert.Equal(category.Id, discount.CategoryId);
        Assert.Equal(new DateTime(2032, 5, 3, 6, 0, 0, DateTimeKind.Utc), discount.StartDate);
        Assert.Equal(new DateTime(2032, 5, 4, 11, 30, 0, DateTimeKind.Utc), discount.EndDate);
        Assert.Equal(originalCreatedAt, discount.CreatedAt);
        AssertMapped(discount, result);

        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        Received.InOrder(() =>
        {
            _ = _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>());
            _ = _discounts.GetDetailsAsync(discount.Id);
        });
    }

    [Fact]
    public async Task UpdateAsync_ForMissingDiscount_ThrowsNotFoundWithoutWriting()
    {
        _discounts.GetByIdAsync(DiscountId).Returns((Discount?)null);

        await Assert.ThrowsAsync<NotFoundException>(() => _service.UpdateAsync(DiscountId, DiscountRequests.Valid()));
        await AssertNoWritesAsync();
    }

    [Fact]
    public async Task UpdateAsync_WithInvalidRequest_LeavesTrackedDiscountUntouched()
    {
        var discount = ExistingDiscount();
        _discounts.GetByIdAsync(discount.Id).Returns(discount);
        var request = DiscountRequests.Valid();
        request.StartDate = null;
        request.IsActive = false;

        await Assert.ThrowsAsync<BadRequestException>(() => _service.UpdateAsync(discount.Id, request));

        Assert.Equivalent(ExistingDiscount(), discount, strict: true);
        await AssertNoWritesAsync();
    }

    [Fact]
    public async Task DeleteAsync_ForExistingDiscount_DeletesThenSaves()
    {
        var discount = ExistingDiscount();
        _discounts.GetByIdAsync(discount.Id).Returns(discount);

        await _service.DeleteAsync(discount.Id);

        _discounts.Received(1).Delete(discount);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        Received.InOrder(() =>
        {
            _discounts.Delete(discount);
            _ = _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task DeleteAsync_ForMissingDiscount_ThrowsNotFoundWithoutWriting()
    {
        _discounts.GetByIdAsync(DiscountId).Returns((Discount?)null);

        await Assert.ThrowsAsync<NotFoundException>(() => _service.DeleteAsync(DiscountId));
        await AssertNoWritesAsync();
    }

    private Func<Discount> ArrangeInsert(Product? product = null, Category? category = null)
    {
        if (product is not null)
        {
            _products.ExistsAsync(product.Id).Returns(true);
        }

        if (category is not null)
        {
            _categories.ExistsAsync(category.Id).Returns(true);
        }

        Discount? inserted = null;
        _discounts.When(repo => repo.AddAsync(Arg.Any<Discount>())).Do(call => inserted = call.Arg<Discount>());
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            Assert.IsType<Discount>(inserted).Id = DiscountId;
            return 1;
        });
        _discounts.GetDetailsAsync(DiscountId).Returns(_ =>
        {
            var discount = Assert.IsType<Discount>(inserted);
            discount.Product = product;
            discount.Category = category;
            return discount;
        });

        return () => Assert.IsType<Discount>(inserted);
    }

    private async Task AssertNoWritesAsync()
    {
        await _discounts.DidNotReceive().AddAsync(Arg.Any<Discount>());
        _discounts.DidNotReceive().Update(Arg.Any<Discount>());
        _discounts.DidNotReceive().Delete(Arg.Any<Discount>());
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private static Discount ExistingDiscount() => new()
    {
        Id = DiscountId,
        Name = "Original promotion",
        Description = "Original description",
        Type = DiscountType.FixedAmount,
        Value = 20m,
        ProductId = ProductId,
        Product = new Product { Id = ProductId, Name = "Headphones", CreatedAt = new DateTime(2031, 5, 1) },
        StartDate = new DateTime(2031, 5, 3, 8, 0, 0),
        EndDate = new DateTime(2031, 5, 4, 8, 0, 0),
        CreatedAt = new DateTime(2031, 5, 1, 6, 0, 0),
        IsActive = true
    };

    private static void AssertMapped(Discount discount, DiscountDto dto)
    {
        Assert.Equal(discount.Id, dto.Id);
        Assert.Equal(discount.Name, dto.Name);
        Assert.Equal(discount.Description, dto.Description);
        Assert.Equal(discount.Type, dto.Type);
        Assert.Equal(discount.Value, dto.Value);
        Assert.Equal(discount.ProductId, dto.ProductId);
        Assert.Equal(discount.Product?.Name, dto.ProductName);
        Assert.Equal(discount.CategoryId, dto.CategoryId);
        Assert.Equal(discount.Category?.Name, dto.CategoryName);
        Assert.Equal(discount.IsActive, dto.IsActive);
        Assert.Equal(discount.StartDate, dto.StartDate);
        Assert.Equal(discount.EndDate, dto.EndDate);
        Assert.Equal(discount.CreatedAt, dto.CreatedAt);
    }
}
