using System.Net;
using System.Net.Http.Json;
using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Application.DTOs.Orders;
using ECommerce.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class OrderRollbackTests(ApiFixture fixture)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LaterStockFailureRollsBackCheckoutOrCancellation(bool cancelExistingOrder)
    {
        var ct = TestContext.Current.CancellationToken;
        using var staff = await fixture.SignInAsync("StoreManager");
        var session = await fixture.RegisterCustomerAsync();
        using var customer = session.OpenClient();
        var first = await staff.StockedProductAsync("Rollback first");
        var second = await staff.StockedProductAsync("Rollback second");
        var address = await customer.CreateAddressAsync();
        await customer.AddCartItemAsync(first.Id);
        var cart = await customer.AddCartItemAsync(second.Id);
        var request = await customer.PrepareOrderAsync(address.Id, cart.TotalPrice);
        var order = cancelExistingOrder
            ? await customer.PostAsync<OrderDto>("/api/orders", request, HttpStatusCode.Created)
            : null;

        var type = cancelExistingOrder ? StockMovementType.OrderCancelled : StockMovementType.OrderPlaced;
        int? orderIdInsideTransaction = null;
        fixture.Probes.BeforeStock = async write =>
        {
            if (write.ProductId != second.Id || write.Type != type)
            {
                return;
            }

            Assert.NotNull(write.Db.Database.CurrentTransaction);
            var writtenOrder = await write.Db.Orders.AsNoTracking().Include(row => row.Items)
                .SingleAsync(row => row.UserId == session.Id, ct);
            Assert.Equal(new[] { first.Id, second.Id }, writtenOrder.Items.Select(row => row.ProductId).Order());
            Assert.Equal(Guid.Parse(request.IdempotencyKey), writtenOrder.CheckoutKey);
            Assert.NotNull(writtenOrder.CheckoutRequestFingerprint);
            var writtenStock = await write.Db.Products.Where(row => row.Id == first.Id).Select(row => row.Stock).SingleAsync(ct);
            Assert.Equal(cancelExistingOrder ? 8 : 7, writtenStock);
            var movement = await write.Db.StockMovements.AsNoTracking()
                .SingleAsync(row => row.ProductId == first.Id && row.Type == type, ct);
            Assert.Equal(cancelExistingOrder ? 1 : -1, movement.QuantityChange);
            Assert.Equal(writtenStock, movement.NewStock);
            orderIdInsideTransaction = writtenOrder.Id;

            throw new InvalidOperationException("Controlled failure before second stock write.");
        };

        try
        {
            using var response = order is null
                ? await customer.PostAsJsonAsync("/api/orders", request, ct)
                : await customer.PutAsync($"/api/orders/my/{order.Id}/cancel", null, ct);
            await response.ExpectErrorAsync(HttpStatusCode.InternalServerError, "An unexpected error occurred.");
        }
        finally
        {
            fixture.Probes.BeforeStock = null;
        }

        // This is set only after rereading actual writes inside the active transaction.
        Assert.NotNull(orderIdInsideTransaction);
        await using var db = fixture.OpenVerificationContext();
        var ids = new[] { first.Id, second.Id };
        var persistedOrders = await db.Orders.AsNoTracking().Where(row => row.UserId == session.Id).ToListAsync(ct);
        var persistedItems = await db.OrderItems.AsNoTracking().Where(row => ids.Contains(row.ProductId)).ToListAsync(ct);
        var lines = await db.CartItems.AsNoTracking().Where(row => row.CartId == cart.Id).ToListAsync(ct);
        var stocks = await db.Products.Where(row => ids.Contains(row.Id)).OrderBy(row => row.Id).Select(row => row.Stock).ToListAsync(ct);
        Assert.False(await db.StockMovements.AnyAsync(row => ids.Contains(row.ProductId) && row.Type == type, ct));

        if (order is null)
        {
            Assert.Empty(persistedOrders);
            Assert.Empty(persistedItems);
            Assert.Equal(new[] { 8, 8 }, stocks);
            Assert.Equal(cart.Items.Select(row => (row.Id, row.Quantity)).Order(), lines.Select(row => (row.Id, row.Quantity)).Order());
            var recovered = await customer.PostAsync<OrderDto>("/api/orders", request, HttpStatusCode.Created);
            Assert.Equal(cart.TotalPrice, recovered.TotalAmount);
            Assert.Equal(Guid.Parse(request.IdempotencyKey), await db.Orders.AsNoTracking()
                .Where(row => row.Id == recovered.Id).Select(row => row.CheckoutKey).SingleAsync(ct));
        }
        else
        {
            var persisted = Assert.Single(persistedOrders);
            Assert.Equal(order.Id, persisted.Id);
            Assert.Equal(order.Status, persisted.Status);
            Assert.Equal(order.TotalAmount, persisted.TotalAmount);
            Assert.Equal(order.Items.Select(row => (row.Id, row.UnitPrice, row.Quantity)).Order(),
                persistedItems.Select(row => (row.Id, row.UnitPrice, row.Quantity)).Order());
            Assert.Equal(new[] { 7, 7 }, stocks);
            Assert.Empty(lines);
        }
    }
}
