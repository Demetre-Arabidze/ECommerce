using System.ComponentModel.DataAnnotations;
using ECommerce.Application.DTOs.Orders;
using ECommerce.Application.Exceptions;
using ECommerce.Application.Services;
using ECommerce.Application.Tests.TestHelpers;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using NSubstitute;
using CustomerCart = ECommerce.Domain.Entities.Cart;
using static ECommerce.Application.Tests.Orders.OrderFixture;
using static ECommerce.Application.Tests.TestHelpers.CommerceFixtures;

namespace ECommerce.Application.Tests.Orders;

public sealed class OrderCheckoutTests
{
    private const int AddressId = 18;
    private const decimal Total = 29.48m;
    private readonly OrderFixture _fixture = new();

    [Fact]
    public async Task PreviewFingerprintIsStableForReorderedLinesAndSensitiveToSameTotalChanges()
    {
        var cart = ArrangeCart();
        var preview = await _fixture.Service.PreviewAsync(Customer, new CheckoutPreviewRequest { AddressId = AddressId });
        var snapshot = preview.Purchase;
        var fingerprint = CheckoutFingerprint.Purchase(snapshot);

        Assert.Equal(fingerprint, CheckoutFingerprint.Purchase(snapshot with
        {
            Items = snapshot.Items.Reverse().ToArray(), TotalAmount = 29.4800m
        }));
        Assert.NotEqual(fingerprint, CheckoutFingerprint.Purchase(snapshot with
        {
            Items = snapshot.Items.Select(line => line.ProductId == 7 ? line with { DiscountId = 35 } : line).ToArray()
        }));
        Assert.NotEqual(fingerprint, CheckoutFingerprint.Purchase(snapshot with { AddressId = AddressId + 1 }));
        Assert.Equal(2, cart.Items.Count);
        await _fixture.AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ExistingOrderChecksOriginalRequestBeforeConfirmationOrCart(bool incompatible, bool legacyTotal)
    {
        var request = Request(legacyTotal ? CommerceLimits.MaxOrderSubtotal + 0.01m : Total);
        var order = HistoricalOrder();
        order.TotalAmount = request.ExpectedTotalAmount!.Value;
        order.CheckoutKey = Guid.Parse(request.IdempotencyKey);
        order.CheckoutRequestFingerprint = CheckoutFingerprint.Submission(request);
        _fixture.Orders.GetByCheckoutKeyAsync(Customer, order.CheckoutKey.Value).Returns(order);

        if (incompatible)
        {
            request.ConfirmationToken = "different";
            var error = await Assert.ThrowsAsync<CheckoutConflictException>(
                () => _fixture.Service.CreateOrderAsync(Customer, request));
            Assert.Equal(CheckoutConflictException.IncompatibleKey, error.Code);
        }
        else
        {
            var replay = await _fixture.Service.CreateOrderAsync(Customer, request);
            Assert.Equal(order.Id, replay.Id);
            Assert.Equal(order.TotalAmount, replay.TotalAmount);
            Assert.Equal(order.AddressLine, replay.ShippingAddress.AddressLine);
            Assert.Equal(20m, Assert.Single(replay.Items).UnitPrice);
        }

        Assert.Empty(_fixture.Confirmation.ReceivedCalls());
        Assert.Empty(_fixture.Pricing.ReceivedCalls());
        Assert.Empty(_fixture.Carts.ReceivedCalls());
        await _fixture.AssertNoWritesAsync();
    }

    [Fact]
    public async Task CreateOrderAsync_WithValidCart_SnapshotsPricesAndAddressThenDeductsStockAndClearsCart()
    {
        var cart = ArrangeCart();
        var first = cart.Items.First();
        var second = cart.Items.Last();
        Order? inserted = null;
        _fixture.Orders.When(repo => repo.AddAsync(Arg.Any<Order>())).Do(call =>
        {
            inserted = call.Arg<Order>();
            inserted.Id = OrderId;
        });

        var result = await _fixture.Service.CreateOrderAsync(Customer, await ReviewedRequestAsync());

        var order = Assert.IsType<Order>(inserted);
        Assert.Equal(OrderId, result.Id);
        Assert.Equal(Customer, order.UserId);
        Assert.Equal(Customer, result.UserId);
        Assert.Equal(OrderStatus.Pending, result.Status);
        Assert.Equal(PaymentStatus.Pending, result.PaymentStatus);
        Assert.Equal(PaymentMethod.CashOnDelivery, result.PaymentMethod);
        Assert.Equal(49.48m, result.Subtotal);
        Assert.Equal(20m, result.DiscountAmount);
        Assert.Equal(Total, result.TotalAmount);
        Assert.Equal(0m, result.ShippingCost);
        Assert.Equal(0m, result.TaxAmount);
        var shipping = result.ShippingAddress;
        Assert.Equal(("Recipient", "555-0100", "18 Test Road", "Tbilisi", "0100", "Georgia"),
            (shipping.RecipientName, shipping.PhoneNumber, shipping.AddressLine, shipping.City, shipping.PostalCode, shipping.Country));
        var discounted = Assert.Single(result.Items, item => item.ProductId == 7);
        Assert.Equal(("Product 7", 19.99m, 2, 39.98m, 20m, "Sale", 19.98m),
            (discounted.ProductName, discounted.UnitPrice, discounted.Quantity, discounted.TotalPrice, discounted.DiscountAmount, discounted.DiscountName, discounted.FinalTotalPrice));
        var undiscounted = Assert.Single(result.Items, item => item.ProductId == 9);
        Assert.Equal((1, 9.50m, 0m, 9.50m), (undiscounted.Quantity, undiscounted.UnitPrice, undiscounted.DiscountAmount, undiscounted.FinalTotalPrice));
        Assert.Equal(2, order.Items.Count);
        Assert.Empty(cart.Items);
        Assert.NotNull(cart.UpdatedAt);
        await _fixture.Carts.Received(1).GetByUserIdAsync(Customer);
        await _fixture.Addresses.Received(1).GetByUserAndIdAsync(Customer, AddressId);
        await _fixture.UnitOfWork.Received(1).ExecuteCheckoutAsync(Customer, Arg.Any<Func<Task>>());
        await _fixture.UnitOfWork.Received(2).SaveChangesAsync(Arg.Any<CancellationToken>());
        Received.InOrder(() =>
        {
            _ = _fixture.Orders.AddAsync(order);
            _ = _fixture.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>());
            _ = _fixture.Inventory.ApplyStockChangeAsync(7, 5, -2, StockMovementType.OrderPlaced, $"Order #{OrderId} placed.", Customer);
            _ = _fixture.Inventory.ApplyStockChangeAsync(9, 4, -1, StockMovementType.OrderPlaced, $"Order #{OrderId} placed.", Customer);
            _fixture.CartItems.Delete(first);
            _fixture.CartItems.Delete(second);
            _ = _fixture.Notifications.StagePlacedAsync(order);
            _ = _fixture.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task CreateOrderAsync_WithFullyDiscountedCart_AcceptsExplicitZero()
    {
        var cart = ArrangeCart();
        cart.Items.Remove(cart.Items.Last());
        _fixture.Pricing.ReturnPrices((7, Price(19.99m, 0m, 19.99m, "Full discount")));

        var result = await _fixture.Service.CreateOrderAsync(Customer, await ReviewedRequestAsync(0m));

        Assert.Equal(0m, result.TotalAmount);
        Assert.Equal(39.98m, result.Subtotal);
        Assert.Equal(39.98m, result.DiscountAmount);
        Assert.Equal(0m, Assert.Single(result.Items).FinalTotalPrice);
        Assert.Equal(PaymentStatus.Pending, result.PaymentStatus);
        Assert.Empty(cart.Items);
        await _fixture.Inventory.Received(1).ApplyStockChangeAsync(7, 5, -2, StockMovementType.OrderPlaced, Arg.Any<string>(), Customer);
    }

    public static TheoryData<int, PaymentMethod, decimal?> InvalidRequests => new()
    {
        { 0, PaymentMethod.CashOnDelivery, Total },
        { AddressId, PaymentMethod.Card, Total },
        { AddressId, PaymentMethod.CashOnDelivery, null },
        { AddressId, PaymentMethod.CashOnDelivery, -0.01m }
    };

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public async Task CreateOrderAsync_WithInvalidRequest_RejectsWithoutWrites(int addressId, PaymentMethod method, decimal? expected)
    {
        var request = Request();
        request.AddressId = addressId;
        request.PaymentMethod = method;
        request.ExpectedTotalAmount = expected;

        await Assert.ThrowsAsync<BadRequestException>(() => _fixture.Service.CreateOrderAsync(Customer, request));

        await _fixture.UnitOfWork.Received(method == PaymentMethod.Card ? 1 : 0)
            .ExecuteCheckoutAsync(Customer, Arg.Any<Func<Task>>());
        await _fixture.AssertNoWritesAsync();
    }

    [Fact]
    public void CreateOrderDto_ExpectedTotalBeyondDecimalStorageRange_FailsAnnotationValidation()
    {
        var request = Request(10000000000000000m);
        var errors = new List<ValidationResult>();

        Assert.False(Validator.TryValidateObject(request, new ValidationContext(request), errors, validateAllProperties: true));
        Assert.Contains(nameof(CreateOrderDto.ExpectedTotalAmount), Assert.Single(errors).MemberNames);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateOrderAsync_WithoutCartItems_RejectsInsideTransactionWithoutWriting(bool cartExists)
    {
        _fixture.Carts.GetByUserIdAsync(Customer).Returns(cartExists ? new CustomerCart { UserId = Customer } : null);

        await Assert.ThrowsAsync<BadRequestException>(() => _fixture.Service.CreateOrderAsync(Customer, Request()));

        await _fixture.UnitOfWork.Received(1).ExecuteCheckoutAsync(Customer, Arg.Any<Func<Task>>());
        Assert.Empty(_fixture.Addresses.ReceivedCalls());
        await _fixture.AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateOrderAsync_WithoutOwnedAddress_ReturnsNotFoundBeforeWrites(bool belongsToAnotherCustomer)
    {
        ArrangeCart();
        _fixture.Addresses.GetByUserAndIdAsync(Customer, AddressId).Returns((Address?)null);
        if (belongsToAnotherCustomer)
        {
            _fixture.Addresses.GetByUserAndIdAsync(Staff, AddressId).Returns(new Address { Id = AddressId, UserId = Staff });
        }

        await Assert.ThrowsAsync<NotFoundException>(() => _fixture.Service.CreateOrderAsync(Customer, Request()));

        await _fixture.Addresses.Received(1).GetByUserAndIdAsync(Customer, AddressId);
        await _fixture.AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(101)]
    public async Task CreateOrderAsync_WithInvalidCartQuantity_RejectsBeforePricing(int quantity)
    {
        var cart = ArrangeCart();
        cart.Items.First().Quantity = quantity;

        await Assert.ThrowsAsync<BadRequestException>(() => _fixture.Service.CreateOrderAsync(Customer, Request()));

        Assert.Empty(_fixture.Pricing.ReceivedCalls());
        await _fixture.AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(ProductStatus.Inactive, 5)]
    [InlineData(ProductStatus.Active, 1)]
    public async Task CreateOrderAsync_WithUnavailableLine_ConflictsBeforePricing(ProductStatus status, int stock)
    {
        var product = ArrangeCart().Items.First().Product;
        product.Status = status;
        product.Stock = stock;

        await Assert.ThrowsAsync<ConflictException>(() => _fixture.Service.CreateOrderAsync(Customer, Request()));

        Assert.Empty(_fixture.Pricing.ReceivedCalls());
        await _fixture.AssertNoWritesAsync();
    }

    [Fact]
    public async Task CreateOrderAsync_WithOneCentMismatch_DoesNotChangeCartOrInventory()
    {
        var cart = ArrangeCart();

        var request = await ReviewedRequestAsync(29.49m);
        await Assert.ThrowsAsync<CheckoutConflictException>(() => _fixture.Service.CreateOrderAsync(Customer, request));

        Assert.Equal(2, cart.Items.Count);
        Assert.Null(cart.UpdatedAt);
        await _fixture.AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(2, 1)]
    [InlineData(1, 1)]
    public async Task CreateOrderAsync_WithLineOrCombinedGrossSubtotalBeyondPurchaseLimit_RejectsBeforeWrites(int first, int second)
    {
        var cart = ArrangeCart();
        cart.Items.First().Quantity = first;
        cart.Items.Last().Quantity = second;
        foreach (var item in cart.Items)
        {
            item.Product.Stock = 100;
            item.Product.Price = CommerceLimits.MaxProductPrice;
        }

        var error = await Assert.ThrowsAsync<BadRequestException>(() => _fixture.Service.CreateOrderAsync(Customer, Request()));

        Assert.Contains("Order subtotal", error.Message);
        Assert.Empty(_fixture.Pricing.ReceivedCalls());
        await _fixture.AssertNoWritesAsync();
    }

    [Fact]
    public async Task CreateOrderAsync_WhenSecondInventoryWriteFails_PropagatesConflictAndStopsBeforeClearingCart()
    {
        var cart = ArrangeCart();
        var conflict = new ConflictException("Stock changed");
        _fixture.Inventory.ApplyStockChangeAsync(9, 4, -1, StockMovementType.OrderPlaced, Arg.Any<string>(), Customer)
            .Returns(Task.FromException<StockMovement>(conflict));

        var request = await ReviewedRequestAsync();
        var error = await Assert.ThrowsAsync<ConflictException>(() => _fixture.Service.CreateOrderAsync(Customer, request));

        Assert.Same(conflict, error);
        await _fixture.Orders.Received(1).AddAsync(Arg.Any<Order>());
        await _fixture.Inventory.Received(1).ApplyStockChangeAsync(7, 5, -2, StockMovementType.OrderPlaced, Arg.Any<string>(), Customer);
        await _fixture.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        _fixture.CartItems.DidNotReceive().Delete(Arg.Any<CartItem>());
        Assert.Equal(2, cart.Items.Count);
        Assert.Null(cart.UpdatedAt);
    }

    private CustomerCart ArrangeCart()
    {
        var cart = new CustomerCart
        {
            UserId = Customer,
            Items = [new CartItem { Id = 71, ProductId = 7, Product = Product(7), Quantity = 2 },
                new CartItem { Id = 91, ProductId = 9, Product = Product(9, stock: 4), Quantity = 1 }]
        };
        _fixture.Carts.GetByUserIdAsync(Customer).Returns(cart);
        _fixture.Addresses.GetByUserAndIdAsync(Customer, AddressId).Returns(new Address
        {
            Id = AddressId, UserId = Customer, RecipientName = "Recipient", PhoneNumber = "555-0100",
            AddressLine = "18 Test Road", City = "Tbilisi", PostalCode = "0100", Country = "Georgia"
        });
        _fixture.Pricing.ReturnPrices((7, Price(19.99m, 9.99m, 10m, "Sale")), (9, Price(9.50m, 9.50m)));
        return cart;
    }

    private async Task<CreateOrderDto> ReviewedRequestAsync(decimal total = Total)
    {
        var preview = await _fixture.Service.PreviewAsync(Customer, new CheckoutPreviewRequest { AddressId = AddressId });
        _fixture.Carts.ClearReceivedCalls();
        _fixture.Addresses.ClearReceivedCalls();
        _fixture.Pricing.ClearReceivedCalls();
        var request = Request(total);
        request.ConfirmationToken = preview.ConfirmationToken;
        return request;
    }

    private static CreateOrderDto Request(decimal total = Total) => new()
    {
        AddressId = AddressId, ExpectedTotalAmount = total,
        IdempotencyKey = Guid.NewGuid().ToString("D"), ConfirmationToken = "fixture-confirmation"
    };
}
