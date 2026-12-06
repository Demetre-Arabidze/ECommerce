using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.Services;
using ECommerce.Application.Tests.TestHelpers;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using NSubstitute;

namespace ECommerce.Application.Tests.Orders;

internal sealed class OrderFixture
{
    internal const int Customer = 11;
    internal const int Staff = 22;
    internal const int OrderId = 41;

    internal IOrderRepository Orders { get; } = Substitute.For<IOrderRepository>();
    internal ICartRepository Carts { get; } = Substitute.For<ICartRepository>();
    internal IAddressRepository Addresses { get; } = Substitute.For<IAddressRepository>();
    internal IInventoryRepository Inventory { get; } = Substitute.For<IInventoryRepository>();
    internal IGenericRepository<CartItem> CartItems { get; } = Substitute.For<IGenericRepository<CartItem>>();
    internal IUnitOfWork UnitOfWork { get; } = Substitute.For<IUnitOfWork>();
    internal IPricingService Pricing { get; } = Substitute.For<IPricingService>();
    internal ICheckoutConfirmation Confirmation { get; } = Substitute.For<ICheckoutConfirmation>();
    internal IOrderNotificationService Notifications { get; } = Substitute.For<IOrderNotificationService>();
    internal OrderService Service { get; }

    internal OrderFixture()
    {
        UnitOfWork.ExecuteOrderMutationAsync(Arg.Any<int>(), Arg.Any<Func<Task>>()).Returns(call => call.Arg<Func<Task>>()());
        UnitOfWork.ExecuteCheckoutAsync(Arg.Any<int>(), Arg.Any<Func<Task>>())
            .Returns(call => call.Arg<Func<Task>>()());
        var fingerprint = string.Empty;
        Confirmation.Issue(Arg.Any<int>(), Arg.Any<string>()).Returns(call =>
        {
            fingerprint = call.Arg<string>();
            return ("fixture-confirmation", DateTimeOffset.UtcNow.AddMinutes(10));
        });
        Confirmation.Validate(Arg.Any<int>(), "fixture-confirmation").Returns(_ => fingerprint);
        Service = new(Orders, Carts, Addresses, Inventory, CartItems, UnitOfWork, CommerceFixtures.CreateMapper(), Pricing, Confirmation, Notifications);
    }

    internal static Order HistoricalOrder(OrderStatus status = OrderStatus.Pending, PaymentStatus payment = PaymentStatus.Pending) => new()
    {
        Id = OrderId, UserId = Customer, Status = status, PaymentStatus = payment,
        PaymentMethod = PaymentMethod.CashOnDelivery, Subtotal = 40m, DiscountAmount = 10m, TotalAmount = 30m,
        RecipientName = "Original recipient", PhoneNumber = "555-0100", AddressLine = "Original address",
        City = "Tbilisi", PostalCode = "0100", Country = "Georgia",
        CreatedAt = new DateTime(2030, 1, 2, 0, 0, 0, DateTimeKind.Utc),
        Items = [new OrderItem
        {
            Id = 77, ProductId = 7, Product = CommerceFixtures.Product(7, price: 99m), ProductName = "Original product",
            UnitPrice = 20m, Quantity = 2, TotalPrice = 40m, DiscountAmount = 10m, DiscountName = "Original promotion"
        }]
    };

    internal Order ForUpdate(OrderStatus status, PaymentStatus payment = PaymentStatus.Pending)
    {
        var order = HistoricalOrder(status, payment);
        Orders.GetForUpdateAsync(OrderId).Returns(order);
        return order;
    }

    internal async Task AssertNoWritesAsync()
    {
        await Orders.DidNotReceive().AddAsync(Arg.Any<Order>());
        await UnitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await Inventory.AssertNoStockChangeAsync();
        CartItems.DidNotReceive().Delete(Arg.Any<CartItem>());
        Assert.Empty(Notifications.ReceivedCalls());
    }
}
