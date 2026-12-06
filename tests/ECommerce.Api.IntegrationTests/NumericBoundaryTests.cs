using System.Net;
using System.Net.Http.Json;
using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Application.DTOs.Cart;
using ECommerce.Application.DTOs.Inventory;
using ECommerce.Application.DTOs.Orders;
using ECommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class NumericBoundaryTests(ApiFixture fixture)
{
    [Fact]
    public async Task Cor08_LegacyAggregateAboveInt32RemainsReadableAndCanBeReduced()
    {
        var ct = TestContext.Current.CancellationToken;
        using var staff = await fixture.SignInAsync("StoreManager");
        var bulk = await staff.StockedProductAsync("Aggregate high", stock: int.MaxValue, price: 0.01m);
        var single = await staff.StockedProductAsync("Aggregate one", stock: 1, price: 0.01m);
        var session = await fixture.RegisterCustomerAsync();
        using var client = session.OpenClient();
        var address = await client.CreateAddressAsync();
        var cart = await client.AddCartItemAsync(bulk.Id);
        var preview = await client.PreviewAsync(address.Id);
        var line = Assert.Single(cart.Items);

        await using (var seed = fixture.OpenVerificationContext())
        {
            var saved = await seed.CartItems.SingleAsync(row => row.Id == line.Id, ct);
            saved.Quantity = int.MaxValue;
            seed.CartItems.Add(new CartItem { CartId = saved.CartId, ProductId = single.Id, Quantity = 1 });
            await seed.SaveChangesAsync(ct);
        }

        var legacy = await client.GetAsync<CartDto>("/api/cart");
        Assert.Equal((long)int.MaxValue + 1, legacy.TotalItems);
        Assert.Equal(21_474_836.48m, legacy.TotalPrice);
        Assert.False(legacy.CanCheckout);
        Assert.NotNull(legacy.CheckoutLimitMessage);

        using var overflow = await client.PostAsJsonAsync("/api/cart/items",
            new AddCartItemDto { ProductId = bulk.Id, Quantity = 1 }, ct);
        Assert.Equal(HttpStatusCode.Conflict, overflow.StatusCode);
        using var invalidUpdate = await client.PutAsJsonAsync($"/api/cart/items/{line.Id}",
            new UpdateCartItemDto { Quantity = 101 }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalidUpdate.StatusCode);
        using var unreviewable = await client.PostAsJsonAsync("/api/orders/checkout-preview",
            new CheckoutPreviewRequest { AddressId = address.Id }, ct);
        await unreviewable.ExpectErrorAsync(HttpStatusCode.BadRequest, "Each cart product must have between 1 and 100 units.");
        using var rejected = await client.PostAsJsonAsync("/api/orders", TestData.OrderRequest(preview), ct);
        await rejected.ExpectErrorAsync(HttpStatusCode.BadRequest, "Each cart product must have between 1 and 100 units.");

        await using var db = fixture.OpenVerificationContext();
        Assert.Equal(new[] { int.MaxValue, 1 }, await db.CartItems.AsNoTracking().Where(row => row.CartId == cart.Id)
            .OrderBy(row => row.ProductId).Select(row => row.Quantity).ToArrayAsync(ct));
        Assert.False(await db.Orders.AnyAsync(row => row.UserId == session.Id, ct));
        Assert.Equal(int.MaxValue, await db.Products.Where(row => row.Id == bulk.Id).Select(row => row.Stock).SingleAsync(ct));
        Assert.Equal(1, await db.Products.Where(row => row.Id == single.Id).Select(row => row.Stock).SingleAsync(ct));
        Assert.Equal(2, await db.StockMovements.CountAsync(row => row.ProductId == bulk.Id || row.ProductId == single.Id, ct));

        using var reduction = await client.PutAsJsonAsync($"/api/cart/items/{line.Id}",
            new UpdateCartItemDto { Quantity = 100 }, ct);
        var recovered = await reduction.ReadAsync<CartDto>(HttpStatusCode.OK);
        Assert.True(recovered.CanCheckout);
        Assert.Equal(101L, recovered.TotalItems);
        Assert.Equal(100, await db.CartItems.Where(row => row.Id == line.Id).Select(row => row.Quantity).SingleAsync(ct));
    }

    [Fact]
    public async Task CartAcceptsExactLineAggregateAndDistinctLimitsAndRejectsIncreasesBeyondThem()
    {
        var ct = TestContext.Current.CancellationToken;
        using var staff = await fixture.SignInAsync("StoreManager");
        var bulk = await staff.StockedProductAsync("Cart quantity boundary", stock: 101, price: 0.01m);
        var session = await fixture.RegisterCustomerAsync();
        using var client = session.OpenClient();
        var cart = await client.AddCartItemAsync(bulk.Id, 100);
        var bulkLine = Assert.Single(cart.Items);

        await using var db = fixture.OpenVerificationContext();
        var products = Enumerable.Range(0, 100).Select(index => new Product
        {
            Name = $"Synthetic limit product {index}", Price = 0.01m, Stock = 101, CategoryId = bulk.CategoryId
        }).ToArray();
        db.Products.AddRange(products);
        db.CartItems.AddRange(products.Take(98).Select((product, index) => new CartItem
        {
            CartId = cart.Id!.Value, Product = product, Quantity = index < 8 ? 100 : index == 8 ? 10 : 1
        }));
        await db.SaveChangesAsync(ct);

        var full = await client.AddCartItemAsync(products[98].Id);
        Assert.Equal(1_000L, full.TotalItems);
        Assert.Equal(100, full.Items.Count);
        Assert.True(full.CanCheckout);
        Assert.Equal(10m, full.Subtotal);
        var spare = Assert.Single(full.Items, item => item.ProductId == products[98].Id);

        using var line = await client.PostAsJsonAsync("/api/cart/items",
            new AddCartItemDto { ProductId = bulk.Id, Quantity = 1 }, ct);
        await line.ExpectErrorAsync(HttpStatusCode.BadRequest, "Each cart product must have between 1 and 100 units.");
        using var total = await client.PutAsJsonAsync($"/api/cart/items/{spare.Id}", new UpdateCartItemDto { Quantity = 2 }, ct);
        await total.ExpectErrorAsync(HttpStatusCode.BadRequest, "A cart can contain up to 1,000 units.");
        using var tooLarge = await client.PostAsJsonAsync("/api/cart/items",
            new AddCartItemDto { ProductId = products[99].Id, Quantity = 101 }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, tooLarge.StatusCode);

        using var reduction = await client.PutAsJsonAsync($"/api/cart/items/{bulkLine.Id}",
            new UpdateCartItemDto { Quantity = 99 }, ct);
        Assert.Equal(999L, (await reduction.ReadAsync<CartDto>(HttpStatusCode.OK)).TotalItems);
        using var distinct = await client.PostAsJsonAsync("/api/cart/items",
            new AddCartItemDto { ProductId = products[99].Id, Quantity = 1 }, ct);
        await distinct.ExpectErrorAsync(HttpStatusCode.BadRequest, "A cart can contain up to 100 distinct products.");

        var saved = await db.CartItems.AsNoTracking().Where(row => row.CartId == cart.Id).ToListAsync(ct);
        Assert.Equal(100, saved.Count);
        Assert.Equal(999, saved.Sum(row => row.Quantity));
        Assert.DoesNotContain(saved, row => row.ProductId == products[99].Id);
        Assert.Equal(1, Assert.Single(saved, row => row.Id == spare.Id).Quantity);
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
    public async Task OrderSubtotalBoundaryIsAcceptedAndOneCentOverIsRejected()
    {
        var ct = TestContext.Current.CancellationToken;
        using var staff = await fixture.SignInAsync("StoreManager");
        const decimal price = 999_999_999.99m;
        var product = await staff.StockedProductAsync("Order decimal boundary", 2, price);
        var extra = await staff.StockedProductAsync("One cent above the limit", 1, 0.01m);
        var session = await fixture.RegisterCustomerAsync();
        using var client = session.OpenClient();
        var address = await client.CreateAddressAsync();
        var cart = await client.AddCartItemAsync(product.Id);
        var preview = await client.PreviewAsync(address.Id);
        Assert.Equal(price, preview.Purchase.TotalAmount);
        using var rejected = await client.PostAsJsonAsync("/api/cart/items",
            new AddCartItemDto { ProductId = extra.Id, Quantity = 1 }, ct);
        await rejected.ExpectErrorAsync(HttpStatusCode.BadRequest, "Order subtotal cannot exceed GEL 999,999,999.99.");
        await using var db = fixture.OpenVerificationContext();
        Assert.False(await db.CartItems.AnyAsync(row => row.CartId == cart.Id && row.ProductId == extra.Id, ct));

        var legacy = new CartItem { CartId = cart.Id!.Value, ProductId = extra.Id, Quantity = 1 };
        db.CartItems.Add(legacy);
        await db.SaveChangesAsync(ct);
        using var cap = await client.PostAsJsonAsync("/api/orders", TestData.OrderRequest(preview), ct);
        await cap.ExpectErrorAsync(HttpStatusCode.BadRequest, "Order subtotal cannot exceed GEL 999,999,999.99.");
        Assert.False(await db.Orders.AnyAsync(row => row.UserId == session.Id, ct));
        Assert.Equal(2, await db.Products.Where(row => row.Id == product.Id).Select(row => row.Stock).SingleAsync(ct));
        Assert.Equal(2, await db.CartItems.CountAsync(row => row.CartId == cart.Id, ct));
        Assert.Single(await db.StockMovements.AsNoTracking().Where(row => row.ProductId == product.Id).ToListAsync(ct));

        using var removed = await client.DeleteAsync($"/api/cart/items/{legacy.Id}", ct);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        var request = TestData.OrderRequest(preview);
        var placed = await client.PostAsync<OrderDto>("/api/orders", request, HttpStatusCode.Created);
        var replayed = await client.PostAsync<OrderDto>("/api/orders", request, HttpStatusCode.Created);
        Assert.Equal((price, price), (placed.Subtotal, placed.TotalAmount));
        Assert.Equal(placed.Id, replayed.Id);
        Assert.Equal(placed.Id, await db.Orders.Where(row => row.UserId == session.Id).Select(row => row.Id).SingleAsync(ct));
        Assert.Equal(1, await db.Products.Where(row => row.Id == product.Id).Select(row => row.Stock).SingleAsync(ct));
    }
}
