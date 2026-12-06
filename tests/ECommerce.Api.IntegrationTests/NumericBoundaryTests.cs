using System.Net;
using System.Net.Http.Json;
using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Application.DTOs.Cart;
using ECommerce.Application.DTOs.Inventory;
using ECommerce.Application.DTOs.Orders;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class NumericBoundaryTests(ApiFixture fixture)
{
    [Fact(Explicit = true)]
    public async Task Cor08_AggregateAboveInt32RemainsReadableAndCheckoutEligible()
    {
        var ct = TestContext.Current.CancellationToken;
        using var staff = await fixture.SignInAsync("StoreManager");
        var bulk = await staff.StockedProductAsync("Aggregate high", stock: int.MaxValue, price: 0.01m);
        var single = await staff.StockedProductAsync("Aggregate one", stock: 1, price: 0.01m);
        var session = await fixture.RegisterCustomerAsync();
        using var client = session.OpenClient();
        var address = await client.CreateAddressAsync();
        var cart = await client.AddCartItemAsync(bulk.Id, int.MaxValue);
        Assert.True(cart.CanCheckout);
        Assert.Equal(int.MaxValue, cart.TotalItems);
        fixture.Diagnostics.Drain();

        using var add = await client.PostAsJsonAsync("/api/cart/items",
            new AddCartItemDto { ProductId = single.Id, Quantity = 1 }, ct);
        using var get = await client.GetAsync("/api/cart", ct);

        await using (var db = fixture.OpenVerificationContext())
        {
            var saved = await db.CartItems.AsNoTracking().Where(row => row.CartId == cart.Id)
                .OrderBy(row => row.ProductId).Select(row => row.Quantity).ToArrayAsync(ct);
            Assert.Equal(new[] { int.MaxValue, 1 }, saved);
        }

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"Cart POST HTTP {(int)add.StatusCode}; cart GET HTTP {(int)get.StatusCode}; both quantities committed. " +
            $"Server exceptions: {string.Join("; ", fixture.Diagnostics.Drain())}");

        // Checkout validates the lines and monetary total independently of CartDto.TotalItems.
        var expected = ((long)int.MaxValue + 1) * 0.01m;
        var order = await client.PostAsync<OrderDto>("/api/orders", await client.PrepareOrderAsync(address.Id, expected), HttpStatusCode.Created);
        Assert.Equal(expected, order.TotalAmount);
        Assert.Equal(2, order.Items.Count);
        await using (var after = fixture.OpenVerificationContext())
        {
            Assert.False(await after.CartItems.AnyAsync(row => row.CartId == cart.Id, ct));
            Assert.False(await after.Products.AnyAsync(row => (row.Id == bulk.Id || row.Id == single.Id) && row.Stock != 0, ct));
        }

        Assert.Equal(HttpStatusCode.OK, add.StatusCode);
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        using var payload = System.Text.Json.JsonDocument.Parse(await get.Content.ReadAsStringAsync(ct));
        Assert.Equal((long)int.MaxValue + 1, payload.RootElement.GetProperty("totalItems").GetInt64());
        Assert.True(payload.RootElement.GetProperty("canCheckout").GetBoolean());
    }

    [Fact]
    public async Task StockAboveInt32IsRejectedWithoutStockOrLedgerChanges()
    {
        var ct = TestContext.Current.CancellationToken;
        using var staff = await fixture.SignInAsync("StoreManager");
        var product = await staff.StockedProductAsync("Inventory upper limit", stock: int.MaxValue);
        using var response = await staff.PostAsJsonAsync($"/api/inventory/{product.Id}/stock-in",
            new StockChangeDto { Quantity = 1, Reason = "Overflow boundary" }, ct);
        await response.ExpectErrorAsync(HttpStatusCode.BadRequest, "Stock quantity exceeds the allowed limit.");

        await using var db = fixture.OpenVerificationContext();
        Assert.Equal(int.MaxValue, await db.Products.Where(row => row.Id == product.Id).Select(row => row.Stock).SingleAsync(ct));
        Assert.Single(await db.StockMovements.AsNoTracking().Where(row => row.ProductId == product.Id).ToListAsync(ct));
    }

    [Fact]
    public async Task TotalAboveOrderDecimalLimitCannotBeConfirmedOrPersisted()
    {
        var ct = TestContext.Current.CancellationToken;
        using var staff = await fixture.SignInAsync("StoreManager");
        const int quantity = 10_000_001;
        const decimal price = 999_999_999.99m;
        const decimal maxOrderTotal = 9_999_999_999_999_999.99m;
        var product = await staff.StockedProductAsync("Order decimal boundary", quantity, price);
        var session = await fixture.RegisterCustomerAsync();
        using var client = session.OpenClient();
        var address = await client.CreateAddressAsync();
        await client.AddCartItemAsync(product.Id);
        var preview = await client.PreviewAsync(address.Id);
        var cart = await client.AddCartItemAsync(product.Id, quantity - 1);
        Assert.Equal(price * quantity, cart.TotalPrice);
        Assert.True(cart.TotalPrice > maxOrderTotal);

        using var rejected = await client.PostAsJsonAsync("/api/orders", TestData.OrderRequest(preview, cart.TotalPrice), ct);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Equal("application/problem+json", rejected.Content.Headers.ContentType?.MediaType);
        using var cap = await client.PostAsJsonAsync("/api/orders", TestData.OrderRequest(preview, maxOrderTotal), ct);
        await cap.ExpectErrorAsync(HttpStatusCode.BadRequest, "Order subtotal exceeds the allowed limit.");

        await using var db = fixture.OpenVerificationContext();
        Assert.False(await db.Orders.AnyAsync(row => row.UserId == session.Id, ct));
        Assert.Equal(quantity, await db.Products.Where(row => row.Id == product.Id).Select(row => row.Stock).SingleAsync(ct));
        Assert.Equal(quantity, await db.CartItems.Where(row => row.CartId == cart.Id).Select(row => row.Quantity).SingleAsync(ct));
        Assert.Single(await db.StockMovements.AsNoTracking().Where(row => row.ProductId == product.Id).ToListAsync(ct));
    }
}
