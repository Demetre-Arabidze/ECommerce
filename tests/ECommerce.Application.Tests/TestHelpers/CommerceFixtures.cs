using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Discounts;
using ECommerce.Application.Mappings;
using ECommerce.Domain.Entities;
using Mapster;
using MapsterMapper;
using NSubstitute;

namespace ECommerce.Application.Tests.TestHelpers;

internal static class CommerceFixtures
{
    internal static IMapper CreateMapper()
    {
        var config = new TypeAdapterConfig();
        new MappingConfig().Register(config);
        return new Mapper(config);
    }

    internal static void RunTransactionCallbacks(this IUnitOfWork unitOfWork) =>
        unitOfWork.ExecuteInTransactionAsync(Arg.Any<Func<Task>>()).Returns(call => call.Arg<Func<Task>>()());

    internal static Product Product(int id, int stock = 5, decimal price = 20m) => new()
    {
        Id = id, Name = $"Product {id}", Stock = stock, Price = price, CategoryId = 1
    };

    internal static void ReturnPrices(this IPricingService pricing, params (int Id, ProductPricingDto Price)[] entries) =>
        pricing.GetPricesAsync(Arg.Any<IEnumerable<Product>>()).Returns(entries.ToDictionary(entry => entry.Id, entry => entry.Price));

    internal static ProductPricingDto Price(decimal original, decimal final, decimal discount = 0m, string? name = null) => new()
    {
        OriginalPrice = original, FinalPrice = final, DiscountAmount = discount, DiscountName = name
    };

    internal static Task AssertNoStockChangeAsync(this IInventoryRepository inventory) =>
        inventory.DidNotReceiveWithAnyArgs().ApplyStockChangeAsync(default, default, default, default, default!, default);
}
