using ECommerce.Application.DTOs.Orders;
using ECommerce.Application.Exceptions;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using NSubstitute;
using static ECommerce.Application.Tests.Orders.OrderFixture;

namespace ECommerce.Application.Tests.Orders;

public sealed class OrderFulfillmentTests
{
    private readonly OrderFixture _fixture = new();

    [Theory]
    [InlineData(OrderStatus.Pending, OrderStatus.Confirmed)]
    [InlineData(OrderStatus.Confirmed, OrderStatus.Processing)]
    [InlineData(OrderStatus.Processing, OrderStatus.Shipped)]
    public async Task UpdateStatusAsync_WithNextStatus_SavesWithoutChangingPayment(OrderStatus oldStatus, OrderStatus next)
    {
        var order = _fixture.ForUpdate(oldStatus);

        var result = await _fixture.Service.UpdateStatusAsync(OrderId, new UpdateOrderStatusDto { Status = next });

        Assert.Equal(next, order.Status);
        Assert.Equal(next, result.Status);
        Assert.Equal(PaymentStatus.Pending, result.PaymentStatus);
        Assert.NotNull(order.UpdatedAt);
        await _fixture.UnitOfWork.Received(1).ExecuteOrderMutationAsync(OrderId, Arg.Any<Func<Task>>());
        await _fixture.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(OrderStatus.Pending, OrderStatus.Processing)]
    [InlineData(OrderStatus.Confirmed, OrderStatus.Shipped)]
    [InlineData(OrderStatus.Processing, OrderStatus.Confirmed)]
    [InlineData(OrderStatus.Shipped, OrderStatus.Processing)]
    [InlineData(OrderStatus.Delivered, OrderStatus.Shipped)]
    [InlineData(OrderStatus.Cancelled, OrderStatus.Confirmed)]
    public async Task UpdateStatusAsync_WithInvalidTransition_ConflictsWithoutWriting(OrderStatus oldStatus, OrderStatus next)
    {
        var order = _fixture.ForUpdate(oldStatus);

        await Assert.ThrowsAsync<ConflictException>(() =>
            _fixture.Service.UpdateStatusAsync(OrderId, new UpdateOrderStatusDto { Status = next }));

        Assert.Equal(oldStatus, order.Status);
        Assert.Null(order.UpdatedAt);
        await _fixture.AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(OrderStatus.Confirmed, PaymentStatus.Pending)]
    [InlineData(OrderStatus.Delivered, PaymentStatus.Paid)]
    public async Task UpdateStatusAsync_WithRepeatedStatus_ReturnsOrderWithoutWriting(OrderStatus status, PaymentStatus payment)
    {
        var order = _fixture.ForUpdate(status, payment);
        order.UpdatedAt = new DateTime(2030, 1, 3);

        var result = await _fixture.Service.UpdateStatusAsync(OrderId, new UpdateOrderStatusDto { Status = status });

        Assert.Equal((status, payment, order.UpdatedAt), (result.Status, result.PaymentStatus, result.UpdatedAt));
        await _fixture.AssertNoWritesAsync();
    }

    [Theory]
    [InlineData((OrderStatus)99, false)]
    [InlineData(OrderStatus.Cancelled, false)]
    [InlineData(OrderStatus.Shipped, true)]
    public async Task UpdateStatusAsync_WithInvalidRequest_RejectsBeforeTransaction(OrderStatus status, bool paymentReceived)
    {
        await Assert.ThrowsAsync<BadRequestException>(() => _fixture.Service.UpdateStatusAsync(OrderId,
            new UpdateOrderStatusDto { Status = status, PaymentReceived = paymentReceived }));

        await _fixture.UnitOfWork.DidNotReceive().ExecuteOrderMutationAsync(OrderId, Arg.Any<Func<Task>>());
        await _fixture.AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(false, PaymentStatus.Pending)]
    [InlineData(false, PaymentStatus.Paid)]
    [InlineData(true, PaymentStatus.Pending)]
    public async Task UpdateStatusAsync_WithConfirmedOrZeroValueDelivery_MarksOrderPaid(bool zeroTotal, PaymentStatus previous)
    {
        var order = _fixture.ForUpdate(OrderStatus.Shipped, previous);
        if (zeroTotal)
        {
            order.TotalAmount = 0m;
            order.DiscountAmount = order.Subtotal;
        }

        var result = await _fixture.Service.UpdateStatusAsync(OrderId,
            new UpdateOrderStatusDto { Status = OrderStatus.Delivered, PaymentReceived = !zeroTotal });

        Assert.Equal((OrderStatus.Delivered, PaymentStatus.Paid), (order.Status, order.PaymentStatus));
        Assert.Equal((OrderStatus.Delivered, PaymentStatus.Paid), (result.Status, result.PaymentStatus));
        await _fixture.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(PaymentStatus.Pending)]
    [InlineData(PaymentStatus.Paid)]
    public async Task UpdateStatusAsync_WithPositiveDeliveryAndNoConfirmation_RejectsWithoutWriting(PaymentStatus previous)
    {
        var order = _fixture.ForUpdate(OrderStatus.Shipped, previous);

        await Assert.ThrowsAsync<BadRequestException>(() => _fixture.Service.UpdateStatusAsync(OrderId,
            new UpdateOrderStatusDto { Status = OrderStatus.Delivered }));

        Assert.Equal((OrderStatus.Shipped, previous), (order.Status, order.PaymentStatus));
        await _fixture.AssertNoWritesAsync();
    }

    [Fact]
    public async Task UpdateStatusAsync_WithUnsupportedDeliveryPaymentMethod_ConflictsWithoutWriting()
    {
        var order = _fixture.ForUpdate(OrderStatus.Shipped);
        order.PaymentMethod = PaymentMethod.Card;

        await Assert.ThrowsAsync<ConflictException>(() => _fixture.Service.UpdateStatusAsync(OrderId,
            new UpdateOrderStatusDto { Status = OrderStatus.Delivered, PaymentReceived = true }));

        Assert.Equal((OrderStatus.Shipped, PaymentStatus.Pending), (order.Status, order.PaymentStatus));
        await _fixture.AssertNoWritesAsync();
    }

    [Fact]
    public async Task UpdateStatusAsync_ForMissingOrder_ThrowsNotFoundWithoutWriting()
    {
        _fixture.Orders.GetForUpdateAsync(OrderId).Returns((Order?)null);

        await Assert.ThrowsAsync<NotFoundException>(() => _fixture.Service.UpdateStatusAsync(OrderId,
            new UpdateOrderStatusDto { Status = OrderStatus.Confirmed }));

        await _fixture.AssertNoWritesAsync();
    }
}
