using ECommerce.Application.DTOs.Orders;
using ECommerce.Application.Exceptions;
using ECommerce.Application.Tests.TestHelpers;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using NSubstitute;
using static ECommerce.Application.Tests.Orders.OrderFixture;

namespace ECommerce.Application.Tests.Orders;

public sealed class OrderCancellationTests
{
    private readonly OrderFixture _fixture = new();

    [Theory]
    [InlineData(true, OrderStatus.Pending)]
    [InlineData(true, OrderStatus.Confirmed)]
    [InlineData(false, OrderStatus.Pending)]
    [InlineData(false, OrderStatus.Confirmed)]
    [InlineData(false, OrderStatus.Processing)]
    public async Task CancelOrder_ForEligibleCustomerOrStaff_RestoresStockAndPersistsCancelledStatus(bool customer, OrderStatus before)
    {
        var order = _fixture.ForUpdate(before);

        var result = await CancelAsync(customer);

        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Equal(OrderStatus.Cancelled, result.Status);
        Assert.Equal(PaymentStatus.Pending, result.PaymentStatus);
        Assert.Equal(30m, result.TotalAmount);
        Assert.Equal("Original address", result.ShippingAddress.AddressLine);
        Assert.Equal("Original promotion", Assert.Single(result.Items).DiscountName);
        Assert.NotNull(order.UpdatedAt);
        await _fixture.UnitOfWork.Received(1).ExecuteOrderMutationAsync(OrderId, Arg.Any<Func<Task>>());
        await _fixture.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await _fixture.Inventory.Received(1).ApplyStockChangeAsync(7, 5, 2, StockMovementType.OrderCancelled,
            $"Order #{OrderId} cancelled.", customer ? Customer : Staff);
        Assert.Empty(_fixture.Carts.ReceivedCalls());
        Assert.Empty(_fixture.CartItems.ReceivedCalls());
    }

    [Fact]
    public async Task CancelOrderAsync_WithMultipleLines_GroupsQuantitiesAndRestoresInactiveProduct()
    {
        var order = _fixture.ForUpdate(OrderStatus.Confirmed);
        var original = Assert.Single(order.Items);
        original.Product.Status = ProductStatus.Inactive;
        order.Items.Add(new OrderItem { Id = 78, ProductId = 7, Product = original.Product, Quantity = 3 });
        order.Items.Add(new OrderItem { Id = 79, ProductId = 8, Product = CommerceFixtures.Product(8, stock: 0), Quantity = 4 });

        var result = await _fixture.Service.CancelOrderAsync(OrderId, Staff);

        Assert.Equal(3, result.Items.Count);
        await _fixture.Inventory.ReceivedWithAnyArgs(2).ApplyStockChangeAsync(default, default, default, default, default!, default);
        Received.InOrder(() =>
        {
            _ = _fixture.Inventory.ApplyStockChangeAsync(7, 5, 5, StockMovementType.OrderCancelled, Arg.Any<string>(), Staff);
            _ = _fixture.Inventory.ApplyStockChangeAsync(8, 0, 4, StockMovementType.OrderCancelled, Arg.Any<string>(), Staff);
            _ = _fixture.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>());
        });
    }

    [Theory]
    [InlineData(true, OrderStatus.Processing)]
    [InlineData(true, OrderStatus.Shipped)]
    [InlineData(false, OrderStatus.Shipped)]
    [InlineData(true, OrderStatus.Delivered)]
    [InlineData(false, OrderStatus.Delivered)]
    [InlineData(true, OrderStatus.Cancelled)]
    [InlineData(false, OrderStatus.Cancelled)]
    public async Task CancelOrder_WhenStatusIsIneligible_ConflictsWithoutRestoringStock(bool customer, OrderStatus status)
    {
        var order = _fixture.ForUpdate(status);

        await Assert.ThrowsAsync<ConflictException>(() => CancelAsync(customer));

        Assert.Equal(status, order.Status);
        await _fixture.AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(true, PaymentStatus.Paid)]
    [InlineData(true, PaymentStatus.Refunded)]
    [InlineData(false, PaymentStatus.Paid)]
    [InlineData(false, PaymentStatus.Refunded)]
    public async Task CancelOrder_PaidOrRefunded_ConflictsWithoutWriting(bool customer, PaymentStatus payment)
    {
        var order = _fixture.ForUpdate(OrderStatus.Pending, payment);

        await Assert.ThrowsAsync<ConflictException>(() => CancelAsync(customer));

        Assert.Equal((OrderStatus.Pending, payment), (order.Status, order.PaymentStatus));
        await _fixture.AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancelOrder_ForMissingOrder_ThrowsNotFoundWithoutWriting(bool customer)
    {
        _fixture.Orders.GetForUpdateAsync(OrderId).Returns((Order?)null);

        await Assert.ThrowsAsync<NotFoundException>(() => CancelAsync(customer));
        await _fixture.AssertNoWritesAsync();
    }

    [Fact]
    public async Task CancelMyOrderAsync_ForAnotherCustomersOrder_ThrowsNotFoundWithoutWriting()
    {
        var order = _fixture.ForUpdate(OrderStatus.Pending);

        await Assert.ThrowsAsync<NotFoundException>(() => _fixture.Service.CancelMyOrderAsync(Staff, OrderId));

        Assert.Equal(OrderStatus.Pending, order.Status);
        await _fixture.AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(int.MaxValue, 1)]
    public async Task CancelOrderAsync_WithInvalidCombinedRestorationQuantity_ConflictsBeforeStockChange(int first, int second)
    {
        var order = _fixture.ForUpdate(OrderStatus.Pending);
        var item = Assert.Single(order.Items);
        item.Quantity = first;
        order.Items.Add(new OrderItem { ProductId = item.ProductId, Product = item.Product, Quantity = second });

        await Assert.ThrowsAsync<ConflictException>(() => CancelAsync(customer: false));

        Assert.Equal(OrderStatus.Pending, order.Status);
        await _fixture.AssertNoWritesAsync();
    }

    private Task<OrderDto> CancelAsync(bool customer) => customer
        ? _fixture.Service.CancelMyOrderAsync(Customer, OrderId)
        : _fixture.Service.CancelOrderAsync(OrderId, Staff);
}
