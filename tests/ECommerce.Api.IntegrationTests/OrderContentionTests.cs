using System.Net;
using System.Net.Http.Json;
using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Application.DTOs.Inventory;
using ECommerce.Application.DTOs.Orders;
using ECommerce.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class OrderContentionTests(ApiFixture fixture)
{
    [Fact]
    public async Task Cor03_FinalUnitCheckoutCommitsExactlyOneOrderAndRejectsTheOtherAsConflict()
    {
        var ct = TestContext.Current.CancellationToken;
        using var staff = await fixture.SignInAsync("StoreManager");
        var product = await staff.StockedProductAsync("Final checkout unit", stock: 1);
        var first = await fixture.RegisterCustomerAsync();
        var second = await fixture.RegisterCustomerAsync();
        using var left = first.OpenClient();
        using var right = second.OpenClient();
        var leftAddress = await left.CreateAddressAsync();
        var rightAddress = await right.CreateAddressAsync();
        var leftCart = await left.AddCartItemAsync(product.Id);
        var rightCart = await right.AddCartItemAsync(product.Id);
        var leftPurchase = await left.PrepareOrderAsync(leftAddress.Id, leftCart.TotalPrice);
        var rightPurchase = await right.PrepareOrderAsync(rightAddress.Id, rightCart.TotalPrice);

        static async Task<HttpResponseMessage> PlaceAsync(HttpClient client, CreateOrderDto request, CancellationToken token)
        {
            var response = await client.PostAsJsonAsync("/api/orders", request, token);
            if (response.StatusCode == HttpStatusCode.Conflict)
                await response.ExpectCheckoutConflictAsync("checkout_contention");
            return response;
        }
        var outcome = await fixture.AtStockWriteAsync(
            token => PlaceAsync(left, leftPurchase, token),
            token => PlaceAsync(right, rightPurchase, token));

        await using var db = fixture.OpenVerificationContext();
        var order = Assert.Single(await db.Orders.AsNoTracking()
            .Where(row => row.UserId == first.Id || row.UserId == second.Id).ToListAsync(ct));
        Assert.Contains(order.UserId, new[] { first.Id, second.Id });
        var line = Assert.Single(await db.OrderItems.AsNoTracking().Where(row => row.ProductId == product.Id).ToListAsync(ct));
        Assert.Equal(order.Id, line.OrderId);
        Assert.Equal(1, line.Quantity);
        await VerifyDeductionAsync(db, product.Id, StockMovementType.OrderPlaced, ct);
        var losingCart = order.UserId == first.Id ? rightCart : leftCart;
        var winningCart = order.UserId == first.Id ? leftCart : rightCart;
        var savedLine = Assert.Single(await db.CartItems.AsNoTracking()
            .Where(row => row.CartId == losingCart.Id || row.CartId == winningCart.Id).ToListAsync(ct));
        Assert.Equal(losingCart.Id, savedLine.CartId);
        Assert.Equal(product.Id, savedLine.ProductId);
        Assert.Equal(1, savedLine.Quantity);
        Assert.Equal(order.UserId == first.Id ? HttpStatusCode.Created : HttpStatusCode.Conflict, outcome.First);
        outcome.ExpectOneAccepted(HttpStatusCode.Created, HttpStatusCode.Conflict);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cor03_OverlappingStockOutDeductsOnceAndRejectsTheOtherAsConflict(bool competeWithAdjustment)
    {
        using var left = await fixture.SignInAsync("StoreManager");
        using var right = await fixture.SignInAsync("Admin");
        var product = await left.StockedProductAsync("Final inventory unit", stock: 1);
        var path = $"/api/inventory/{product.Id}/stock-out";
        var request = new StockChangeDto { Quantity = 1, Reason = "Synthetic stock-out" };
        var adjustment = new StockAdjustmentDto { NewStock = 0, Reason = "Synthetic stock adjustment" };

        static async Task<HttpResponseMessage> VerifyConflictAsync(Task<HttpResponseMessage> send)
        {
            var response = await send;
            if (response.StatusCode == HttpStatusCode.Conflict)
                await response.ExpectErrorAsync(HttpStatusCode.Conflict,
                    "Inventory update was rolled back due to contention. Refresh and try again.");
            return response;
        }

        var outcome = await fixture.AtStockWriteAsync(
            ct => VerifyConflictAsync(left.PostAsJsonAsync(path, request, ct)),
            ct => VerifyConflictAsync(competeWithAdjustment
                ? right.PutAsJsonAsync($"/api/inventory/{product.Id}/adjust", adjustment, ct)
                : right.PostAsJsonAsync(path, request, ct)));

        var winningType = competeWithAdjustment && outcome.Second == HttpStatusCode.OK
            ? StockMovementType.Adjustment
            : StockMovementType.StockOut;
        await using var db = fixture.OpenVerificationContext();
        await VerifyDeductionAsync(db, product.Id, winningType, TestContext.Current.CancellationToken);
        Assert.Equal(2, await db.StockMovements.CountAsync(row => row.ProductId == product.Id,
            TestContext.Current.CancellationToken));
        outcome.ExpectOneAccepted(HttpStatusCode.OK, HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Cor03_OwnerAndStaffCancelTheSameOrderWithOneRestoration()
    {
        var ct = TestContext.Current.CancellationToken;
        using var staff = await fixture.SignInAsync("StoreManager");
        var person = await fixture.RegisterCustomerAsync();
        using var customer = person.OpenClient();
        var product = await staff.StockedProductAsync("Overlapping cancellation");
        var address = await customer.CreateAddressAsync();
        var cart = await customer.AddCartItemAsync(product.Id, quantity: 2);
        var order = await customer.PostAsync<OrderDto>("/api/orders",
            await customer.PrepareOrderAsync(address.Id, cart.TotalPrice), HttpStatusCode.Created);
        var ownPath = $"/api/orders/my/{order.Id}/cancel";
        var staffPath = $"/api/orders/{order.Id}/cancel";

        var outcome = await fixture.AtShoppingLockAsync(
            token => customer.PutAsync(ownPath, null, token),
            token => staff.PutAsync(staffPath, null, token));

        using var repeat = await customer.PutAsync(ownPath, null, ct);
        await repeat.ExpectErrorAsync(HttpStatusCode.Conflict, "This order has already been cancelled.");
        await using var db = fixture.OpenVerificationContext();
        var saved = await db.Orders.AsNoTracking().Include(row => row.Items).SingleAsync(row => row.Id == order.Id, ct);
        Assert.Equal(OrderStatus.Cancelled, saved.Status);
        Assert.Equal((order.Subtotal, order.DiscountAmount, order.ShippingCost, order.TaxAmount, order.TotalAmount),
            (saved.Subtotal, saved.DiscountAmount, saved.ShippingCost, saved.TaxAmount, saved.TotalAmount));
        Assert.Equal(order.PaymentStatus, saved.PaymentStatus);
        Assert.Equal(order.PaymentMethod, saved.PaymentMethod);
        var addressSnapshot = order.ShippingAddress;
        Assert.Equal((addressSnapshot.RecipientName, addressSnapshot.PhoneNumber, addressSnapshot.AddressLine,
                addressSnapshot.City, addressSnapshot.PostalCode, addressSnapshot.Country),
            (saved.RecipientName, saved.PhoneNumber, saved.AddressLine, saved.City, saved.PostalCode, saved.Country));
        var snapshot = Assert.Single(saved.Items);
        var original = Assert.Single(order.Items);
        Assert.Equal((original.Id, original.ProductId, original.ProductName, original.UnitPrice, original.Quantity,
                original.TotalPrice, original.DiscountAmount, original.DiscountName),
            (snapshot.Id, snapshot.ProductId, snapshot.ProductName, snapshot.UnitPrice, snapshot.Quantity,
                snapshot.TotalPrice, snapshot.DiscountAmount, snapshot.DiscountName));
        Assert.Equal(8, await db.Products.Where(row => row.Id == product.Id).Select(row => row.Stock).SingleAsync(ct));
        var restore = Assert.Single(await db.StockMovements.AsNoTracking()
            .Where(row => row.ProductId == product.Id && row.Type == StockMovementType.OrderCancelled).ToListAsync(ct));
        Assert.Equal((2, 6, 8), (restore.QuantityChange, restore.PreviousStock, restore.NewStock));
        Assert.False(await db.CartItems.AnyAsync(row => row.CartId == cart.Id, ct));
        outcome.ExpectOneAccepted(HttpStatusCode.OK, HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task StaffCancellationAndShipmentCommitOnlyOneTransition()
    {
        var ct = TestContext.Current.CancellationToken;
        using var manager = await fixture.SignInAsync("StoreManager");
        using var admin = await fixture.SignInAsync("Admin");
        var person = await fixture.RegisterCustomerAsync();
        using var customer = person.OpenClient();
        var product = await manager.StockedProductAsync("Cancellation versus shipment");
        var address = await customer.CreateAddressAsync();
        var cart = await customer.AddCartItemAsync(product.Id, quantity: 2);
        var order = await customer.PostAsync<OrderDto>("/api/orders",
            await customer.PrepareOrderAsync(address.Id, cart.TotalPrice), HttpStatusCode.Created);
        var statusPath = $"/api/orders/{order.Id}/status";
        foreach (var status in new[] { OrderStatus.Confirmed, OrderStatus.Processing })
        {
            using var advance = await manager.PutAsJsonAsync(statusPath, new UpdateOrderStatusDto { Status = status }, ct);
            Assert.Equal(HttpStatusCode.OK, advance.StatusCode);
        }

        var outcome = await fixture.AtShoppingLockAsync(async token =>
        {
            var response = await manager.PutAsync($"/api/orders/{order.Id}/cancel", null, token);
            if (response.StatusCode == HttpStatusCode.Conflict)
                await response.ExpectErrorAsync(HttpStatusCode.Conflict, "An order with status 'Shipped' cannot be cancelled.");
            return response;
        }, async token =>
        {
            var response = await admin.PutAsJsonAsync(statusPath, new UpdateOrderStatusDto { Status = OrderStatus.Shipped }, token);
            if (response.StatusCode == HttpStatusCode.Conflict)
                await response.ExpectErrorAsync(HttpStatusCode.Conflict, "Cannot change order status from Cancelled to Shipped.");
            return response;
        });

        outcome.ExpectOneAccepted(HttpStatusCode.OK, HttpStatusCode.Conflict);
        var cancelled = outcome.First == HttpStatusCode.OK;
        await using var db = fixture.OpenVerificationContext();
        var saved = await db.Orders.AsNoTracking().SingleAsync(row => row.Id == order.Id, ct);
        Assert.Equal(cancelled ? OrderStatus.Cancelled : OrderStatus.Shipped, saved.Status);
        Assert.Equal(order.PaymentStatus, saved.PaymentStatus);
        Assert.Equal(cancelled ? 8 : 6, await db.Products.Where(row => row.Id == product.Id).Select(row => row.Stock).SingleAsync(ct));
        var movements = await db.StockMovements.AsNoTracking().Where(row => row.ProductId == product.Id).ToListAsync(ct);
        Assert.Equal(cancelled ? 3 : 2, movements.Count);
        var deduction = Assert.Single(movements, row => row.Type == StockMovementType.OrderPlaced);
        Assert.Equal((-2, 8, 6), (deduction.QuantityChange, deduction.PreviousStock, deduction.NewStock));
        if (cancelled)
        {
            var restoration = Assert.Single(movements, row => row.Type == StockMovementType.OrderCancelled);
            Assert.Equal((2, 6, 8), (restoration.QuantityChange, restoration.PreviousStock, restoration.NewStock));
        }
        else
        {
            Assert.DoesNotContain(movements, row => row.Type == StockMovementType.OrderCancelled);
        }
    }

    private static async Task VerifyDeductionAsync(ECommerce.Infrastructure.Data.ApplicationDbContext db, int productId,
        StockMovementType type, CancellationToken ct)
    {
        Assert.Equal(0, await db.Products.Where(row => row.Id == productId).Select(row => row.Stock).SingleAsync(ct));
        var movements = await db.StockMovements.AsNoTracking().Where(row => row.ProductId == productId).ToListAsync(ct);
        Assert.All(movements, row => Assert.True(row.NewStock >= 0));
        var deduction = Assert.Single(movements, row => row.Type == type);
        Assert.Equal((-1, 1, 0), (deduction.QuantityChange, deduction.PreviousStock, deduction.NewStock));
    }
}
