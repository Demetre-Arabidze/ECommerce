using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.DTOs.Discounts;
using ECommerce.Application.Services;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using NSubstitute;

namespace ECommerce.Application.Tests.Pricing;

public sealed class PricingServiceTests
{
    private const int ProductId = 7;
    private const int CategoryId = 13;

    private readonly IDiscountRepository _discounts = Substitute.For<IDiscountRepository>();

    private PricingService Service => new(_discounts);

    [Fact]
    public async Task GetPriceAsync_WithoutCandidates_ReturnsOriginalPriceWithoutDiscount()
    {
        var product = NewProduct(19.99m);
        ReturnCandidates();

        var result = await Service.GetPriceAsync(product);

        AssertPricing(result, 19.99m, 19.99m, 0m);
    }

    [Fact]
    public async Task GetPriceAsync_ForZeroPrice_DoesNotApplyFixedDiscount()
    {
        var product = NewProduct(0m);
        ReturnCandidates(Promotion(1, DiscountType.FixedAmount, 10m));

        var result = await Service.GetPriceAsync(product);

        AssertPricing(result, 0m, 0m, 0m);
    }

    public static TheoryData<decimal, decimal, decimal, decimal> PercentagePrices => new()
    {
        { 80m, 15m, 12m, 68m },
        { 100m, 12.34m, 12.34m, 87.66m },
        { 23.45m, 100m, 23.45m, 0m },
        { 19.99m, 50m, 10m, 9.99m },
        { 0.01m, 50m, 0.01m, 0m },
        { 0.01m, 25m, 0m, 0.01m }
    };

    [Theory]
    [MemberData(nameof(PercentagePrices))]
    public async Task GetPriceAsync_WithPercentage_RoundsSavingsAndPreservesOriginalPrice(
        decimal price, decimal rate, decimal savings, decimal finalPrice)
    {
        var product = NewProduct(price);
        var promotion = Promotion(1, DiscountType.Percentage, rate);
        ReturnCandidates(promotion);

        var result = await Service.GetPriceAsync(product);

        AssertPricing(result, price, finalPrice, savings, savings > 0 ? promotion : null);
        Assert.Equal(price, product.Price);
    }

    public static TheoryData<decimal, decimal, decimal> FixedPrices => new()
    {
        { 3.25m, 3.25m, 6.75m },
        { 10m, 10m, 0m },
        { 11m, 10m, 0m }
    };

    [Theory]
    [MemberData(nameof(FixedPrices))]
    public async Task GetPriceAsync_WithFixedAmount_CapsSavingsAtOriginalPrice(
        decimal amount, decimal savings, decimal finalPrice)
    {
        var promotion = Promotion(1, DiscountType.FixedAmount, amount);
        ReturnCandidates(promotion);

        var result = await Service.GetPriceAsync(NewProduct(10m));

        AssertPricing(result, 10m, finalPrice, savings, promotion);
    }

    public static TheoryData<DiscountType, decimal, DiscountType, decimal> CompetingDiscounts => new()
    {
        { DiscountType.Percentage, 8m, DiscountType.Percentage, 15m },
        { DiscountType.FixedAmount, 20m, DiscountType.FixedAmount, 30m },
        { DiscountType.Percentage, 10m, DiscountType.FixedAmount, 30m },
        { DiscountType.FixedAmount, 25m, DiscountType.Percentage, 15m }
    };

    [Theory]
    [MemberData(nameof(CompetingDiscounts))]
    public async Task GetPriceAsync_WithCompetingDiscounts_UsesOnlyGreatestSavings(
        DiscountType lesserType, decimal lesserValue, DiscountType greaterType, decimal greaterValue)
    {
        var lesser = Promotion(1, lesserType, lesserValue);
        var greater = Promotion(2, greaterType, greaterValue);
        ReturnCandidates(lesser, greater);

        var result = await Service.GetPriceAsync(NewProduct(200m));

        AssertPricing(result, 200m, 170m, 30m, greater);
    }

    [Fact]
    public async Task GetPriceAsync_WithEqualRoundedSavings_ChoosesLowestId()
    {
        var higherId = Promotion(8, DiscountType.FixedAmount, 10m);
        var lowerId = Promotion(2, DiscountType.Percentage, 50m);
        ReturnCandidates(higherId, lowerId);

        var result = await Service.GetPriceAsync(NewProduct(19.99m));

        AssertPricing(result, 19.99m, 9.99m, 10m, lowerId);
    }

    [Theory]
    [InlineData(null, null, true)]
    [InlineData(ProductId, null, true)]
    [InlineData(99, null, false)]
    [InlineData(null, CategoryId, true)]
    [InlineData(null, 99, false)]
    public async Task GetPriceAsync_WithTargetedCandidate_RequiresProductOrExactCategoryMatch(
        int? productId, int? categoryId, bool applies)
    {
        var promotion = Promotion(1, DiscountType.FixedAmount, 5m, productId, categoryId);
        ReturnCandidates(promotion);

        var result = await Service.GetPriceAsync(NewProduct(20m));

        if (applies)
        {
            AssertPricing(result, 20m, 15m, 5m, promotion);
        }
        else
        {
            AssertPricing(result, 20m, 20m, 0m);
        }
    }

    [Fact]
    public async Task GetPriceAsync_ForDescendantCategory_IgnoresParentCategoryDiscount()
    {
        var parent = new Category { Id = 5 };
        var product = NewProduct(30m);
        product.Category = new Category { Id = CategoryId, ParentId = parent.Id, Parent = parent };
        ReturnCandidates(Promotion(1, DiscountType.FixedAmount, 10m, categoryId: parent.Id));

        var result = await Service.GetPriceAsync(product);

        AssertPricing(result, 30m, 30m, 0m);
    }

    [Fact]
    public async Task GetPricesAsync_ForEmptyBatch_DoesNotQueryDiscounts()
    {
        var result = await Service.GetPricesAsync([]);

        Assert.Empty(result);
        Assert.Empty(_discounts.ReceivedCalls());
    }

    [Fact]
    public async Task GetPricesAsync_ForMultipleProducts_FetchesCandidatesOnceAndPricesEachProduct()
    {
        var small = NewProduct(40m);
        var large = new Product { Id = 8, CategoryId = CategoryId, Price = 200m };
        var targeted = new Product { Id = 9, CategoryId = 31, Price = 50m };
        var percentage = Promotion(1, DiscountType.Percentage, 10m);
        var fixedAmount = Promotion(2, DiscountType.FixedAmount, 15m);
        var productOnly = Promotion(3, DiscountType.FixedAmount, 20m, productId: targeted.Id);
        ReturnCandidates(percentage, fixedAmount, productOnly);

        var result = await Service.GetPricesAsync([small, large, targeted, small]);

        Assert.Equal(3, result.Count);
        AssertPricing(result[small.Id], 40m, 25m, 15m, fixedAmount);
        AssertPricing(result[large.Id], 200m, 180m, 20m, percentage);
        AssertPricing(result[targeted.Id], 50m, 30m, 20m, productOnly);
        await _discounts.ReceivedWithAnyArgs(1).GetApplicableDiscountsAsync(default!, default!, default);
        await _discounts.Received().GetApplicableDiscountsAsync(
            Arg.Is<int[]>(ids => ids.Order().SequenceEqual(new[] { ProductId, 8, 9 })),
            Arg.Is<int[]>(ids => ids.Order().SequenceEqual(new[] { CategoryId, 31 })),
            Arg.Is<DateTime>(instant => instant.Kind == DateTimeKind.Utc));
    }

    private void ReturnCandidates(params Discount[] discounts) =>
        _discounts.GetApplicableDiscountsAsync(Arg.Any<int[]>(), Arg.Any<int[]>(), Arg.Any<DateTime>())
            .Returns(discounts);

    private static Product NewProduct(decimal price) => new() { Id = ProductId, CategoryId = CategoryId, Price = price };

    private static Discount Promotion(int id, DiscountType type, decimal value, int? productId = null, int? categoryId = null) => new()
    {
        Id = id,
        Name = $"Promotion {id}",
        Type = type,
        Value = value,
        IsActive = true,
        ProductId = productId,
        CategoryId = categoryId
    };

    private static void AssertPricing(ProductPricingDto price, decimal original, decimal final, decimal savings, Discount? selected = null)
    {
        Assert.Equal(original, price.OriginalPrice);
        Assert.Equal(final, price.FinalPrice);
        Assert.Equal(savings, price.DiscountAmount);
        Assert.Equal(selected?.Id, price.DiscountId);
        Assert.Equal(selected?.Name, price.DiscountName);
        Assert.Equal(selected is not null, price.HasDiscount);
    }
}
