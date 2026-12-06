using ECommerce.Application.DTOs.Common;
using ECommerce.Application.DTOs.Orders;
using ECommerce.Application.Exceptions;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using NSubstitute;
using static ECommerce.Application.Tests.Orders.OrderFixture;

namespace ECommerce.Application.Tests.Orders;

public sealed class OrderServiceTests
{
    private readonly OrderFixture _fixture = new();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GetOrderDetails_ForCustomerOrStaff_MapsHistoricalValues(bool customer)
    {
        var order = HistoricalOrder(OrderStatus.Delivered, PaymentStatus.Paid);
        _fixture.Orders.GetByUserAndIdAsync(Customer, OrderId).Returns(order);
        _fixture.Orders.GetOrderDetailsAsync(OrderId).Returns(order);

        var result = customer
            ? await _fixture.Service.GetMyOrderByIdAsync(Customer, OrderId)
            : await _fixture.Service.GetOrderByIdAsync(OrderId);

        Assert.Equal((OrderId, Customer, OrderStatus.Delivered, PaymentStatus.Paid, 30m),
            (result.Id, result.UserId, result.Status, result.PaymentStatus, result.TotalAmount));
        Assert.Equal("Original address", result.ShippingAddress.AddressLine);
        var item = Assert.Single(result.Items);
        Assert.Equal(("Original product", 20m, 10m, "Original promotion", 30m),
            (item.ProductName, item.UnitPrice, item.DiscountAmount, item.DiscountName, item.FinalTotalPrice));
        if (customer)
        {
            await _fixture.Orders.Received(1).GetByUserAndIdAsync(Customer, OrderId);
            await _fixture.Orders.DidNotReceive().GetOrderDetailsAsync(OrderId);
        }
        else
        {
            await _fixture.Orders.Received(1).GetOrderDetailsAsync(OrderId);
        }
    }

    [Fact]
    public async Task GetMyOrderByIdAsync_WhenOrderBelongsToAnotherCustomer_DoesNotFallBackToStaffDetail()
    {
        _fixture.Orders.GetOrderDetailsAsync(OrderId).Returns(HistoricalOrder());
        _fixture.Orders.GetByUserAndIdAsync(Staff, OrderId).Returns((Order?)null);

        await Assert.ThrowsAsync<NotFoundException>(() => _fixture.Service.GetMyOrderByIdAsync(Staff, OrderId));

        await _fixture.Orders.Received(1).GetByUserAndIdAsync(Staff, OrderId);
        await _fixture.Orders.DidNotReceive().GetOrderDetailsAsync(OrderId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GetOrderDetails_ForMissingOrder_ThrowsNotFound(bool customer)
    {
        _fixture.Orders.GetByUserAndIdAsync(Customer, OrderId).Returns((Order?)null);
        _fixture.Orders.GetOrderDetailsAsync(OrderId).Returns((Order?)null);

        await Assert.ThrowsAsync<NotFoundException>(() => customer
            ? _fixture.Service.GetMyOrderByIdAsync(Customer, OrderId)
            : _fixture.Service.GetOrderByIdAsync(OrderId));
    }

    [Fact]
    public async Task GetMyOrdersAsync_PassesCustomerAndPagingAndMapsSummaries()
    {
        _fixture.Orders.GetByUserIdAsync(Customer, 2, 10).Returns(OrderPage());

        var result = await _fixture.Service.GetMyOrdersAsync(Customer, 2, 10);

        AssertPage(result);
        await _fixture.Orders.Received(1).GetByUserIdAsync(Customer, 2, 10);
    }

    [Fact]
    public async Task GetAllOrdersAsync_PassesStaffFiltersAndMapsSummaries()
    {
        var query = new OrderQueryParameters
        {
            UserId = Customer, Status = OrderStatus.Delivered, PaymentStatus = PaymentStatus.Paid,
            FromDate = new DateTime(2030, 1, 1), ToDate = new DateTime(2030, 2, 1), PageNumber = 2, PageSize = 10
        };
        _fixture.Orders.GetOrdersAsync(query).Returns(OrderPage());

        var result = await _fixture.Service.GetAllOrdersAsync(query);

        AssertPage(result);
        await _fixture.Orders.Received(1).GetOrdersAsync(Arg.Is<OrderQueryParameters>(p =>
            p.UserId == Customer && p.Status == OrderStatus.Delivered && p.PaymentStatus == PaymentStatus.Paid &&
            p.FromDate == new DateTime(2030, 1, 1) && p.ToDate == new DateTime(2030, 2, 1) && p.PageNumber == 2 && p.PageSize == 10));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    public async Task GetMyOrdersAsync_WithInvalidPagination_RejectsBeforeRepository(int page, int size)
    {
        await Assert.ThrowsAsync<BadRequestException>(() => _fixture.Service.GetMyOrdersAsync(Customer, page, size));
        Assert.Empty(_fixture.Orders.ReceivedCalls());
    }

    [Theory]
    [InlineData(0, 10, null, null, null, null)]
    [InlineData(1, 0, null, null, null, null)]
    [InlineData(1, 101, null, null, null, null)]
    [InlineData(1, 10, 0, null, null, null)]
    [InlineData(1, 10, null, (OrderStatus)99, null, null)]
    [InlineData(1, 10, null, null, (PaymentStatus)99, null)]
    [InlineData(1, 10, null, null, null, 0)]
    [InlineData(1, 10, null, null, null, -1)]
    public async Task GetAllOrdersAsync_WithInvalidFilters_RejectsBeforeRepository(int page, int size, int? userId,
        OrderStatus? status, PaymentStatus? paymentStatus, int? endDayOffset)
    {
        var start = new DateTime(2030, 1, 2);
        var query = new OrderQueryParameters
        {
            PageNumber = page, PageSize = size, UserId = userId, Status = status, PaymentStatus = paymentStatus,
            FromDate = start, ToDate = endDayOffset is int offset ? start.AddDays(offset) : null
        };

        await Assert.ThrowsAsync<BadRequestException>(() => _fixture.Service.GetAllOrdersAsync(query));
        Assert.Empty(_fixture.Orders.ReceivedCalls());
    }

    private static PagedResult<Order> OrderPage() => new()
    {
        Items = [HistoricalOrder(OrderStatus.Delivered, PaymentStatus.Paid)], TotalCount = 27, PageNumber = 2, PageSize = 10
    };

    private static void AssertPage(PagedResult<OrderSummaryDto> result)
    {
        Assert.Equal((27, 2, 10, 3, true, true),
            (result.TotalCount, result.PageNumber, result.PageSize, result.TotalPages, result.HasPreviousPage, result.HasNextPage));
        var item = Assert.Single(result.Items);
        Assert.Equal((OrderId, Customer, 2L, 30m, OrderStatus.Delivered, PaymentStatus.Paid),
            (item.Id, item.UserId, item.TotalItems, item.TotalAmount, item.Status, item.PaymentStatus));
    }
}
