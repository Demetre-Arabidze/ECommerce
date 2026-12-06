using System.Net;
using System.Net.Http.Json;
using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Application.DTOs.Cart;
using ECommerce.Application.DTOs.Orders;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class ShoppingContentionTests(ApiFixture fixture)
{
    [Fact]
    public async Task CartAdditionAndCheckoutSerializeAndReplayPreservesTheCart()
    {
        var ct = TestContext.Current.CancellationToken;
        using var staff = await fixture.SignInAsync("StoreManager");
        var original = await staff.StockedProductAsync("Reviewed product");
        var added = await staff.StockedProductAsync("Concurrent addition");
        var session = await fixture.RegisterCustomerAsync();
        using var checkout = session.OpenClient();
        using var cart = session.OpenClient();
        var address = await checkout.CreateAddressAsync();
        var before = await cart.AddCartItemAsync(original.Id);
        var request = await checkout.PrepareOrderAsync(address.Id, before.TotalPrice);
        OrderDto? order = null;
        var outcome = await fixture.AtShoppingLockAsync(async token =>
        {
            var response = await checkout.PostAsJsonAsync("/api/orders", request, token);
            if (response.StatusCode == HttpStatusCode.Created)
                order = await response.ReadAsync<OrderDto>(HttpStatusCode.Created);
            else
                await response.ExpectCheckoutConflictAsync("checkout_confirmation_required");
            return response;
        }, token => cart.PostAsJsonAsync("/api/cart/items", new AddCartItemDto
        {
            ProductId = added.Id, Quantity = 2
        }, token));
        Assert.Equal(HttpStatusCode.OK, outcome.Second);

        await using var db = fixture.OpenVerificationContext();
        var saved = await db.CartItems.AsNoTracking().Where(row => row.CartId == before.Id).ToListAsync(ct);
        Assert.Equal(2, Assert.Single(saved, row => row.ProductId == added.Id).Quantity);
        if (order is null)
        {
            Assert.Equal(HttpStatusCode.Conflict, outcome.First);
            Assert.Equal(1, Assert.Single(saved, row => row.ProductId == original.Id).Quantity);
            Assert.False(await db.Orders.AnyAsync(row => row.UserId == session.Id, ct));
            request = TestData.OrderRequest(await checkout.PreviewAsync(address.Id));
            order = await checkout.PostAsync<OrderDto>("/api/orders", request, HttpStatusCode.Created);
            Assert.Equal(new[] { original.Id, added.Id }, order.Items.Select(row => row.ProductId).Order());
            await cart.AddCartItemAsync(added.Id, 2);
        }
        else
        {
            Assert.Equal(original.Id, Assert.Single(order.Items).ProductId);
            Assert.Single(saved);
        }

        var replay = await checkout.PostAsync<OrderDto>("/api/orders", request, HttpStatusCode.Created);
        Assert.Equal(order.Id, replay.Id);
        Assert.Single(await db.Orders.AsNoTracking().Where(row => row.UserId == session.Id).ToListAsync(ct));
        var remaining = Assert.Single(await db.CartItems.AsNoTracking()
            .Where(row => row.CartId == before.Id).ToListAsync(ct));
        Assert.Equal((added.Id, 2), (remaining.ProductId, remaining.Quantity));
    }

    [Theory]
    [InlineData("FirstCart")]
    [InlineData("SameNewLine")]
    [InlineData("ExistingQuantity")]
    [InlineData("DistinctLines")]
    public async Task Cor02_CartWritesPreserveEveryAcceptedIncrement(string scenario)
    {
        var ct = TestContext.Current.CancellationToken;
        using var staff = await fixture.SignInAsync("StoreManager");
        var target = await staff.StockedProductAsync("Cart target");
        var other = await staff.StockedProductAsync("Cart distinct");
        var seed = await staff.StockedProductAsync("Cart seed");
        var session = await fixture.RegisterCustomerAsync();
        using var first = session.OpenClient();
        using var second = session.OpenClient();

        if (scenario != "FirstCart")
        {
            await first.AddCartItemAsync(scenario == "ExistingQuantity" ? target.Id : seed.Id);
        }

        var secondProduct = scenario is "FirstCart" or "DistinctLines" ? other.Id : target.Id;
        var left = new AddCartItemDto { ProductId = target.Id, Quantity = 2 };
        var right = new AddCartItemDto { ProductId = secondProduct, Quantity = 3 };
        var outcome = await fixture.AtShoppingLockAsync(
            token => first.PostAsJsonAsync("/api/cart/items", left, token),
            token => second.PostAsJsonAsync("/api/cart/items", right, token));

        await using var db = fixture.OpenVerificationContext();
        var cart = Assert.Single(await db.Carts.AsNoTracking().Include(row => row.Items)
            .Where(row => row.UserId == session.Id).ToListAsync(ct));
        Assert.All(cart.Items, row => Assert.InRange(row.Quantity, 1, 8));
        Assert.Equal(cart.Items.Count, cart.Items.Select(row => row.ProductId).Distinct().Count());

        var accepted = new List<(int ProductId, int Quantity)>();
        if (scenario != "FirstCart")
        {
            accepted.Add((scenario == "ExistingQuantity" ? target.Id : seed.Id, 1));
        }
        if (outcome.First == HttpStatusCode.OK)
        {
            accepted.Add((left.ProductId, left.Quantity));
        }
        if (outcome.Second == HttpStatusCode.OK)
        {
            accepted.Add((right.ProductId, right.Quantity));
        }
        Assert.Equal(accepted.GroupBy(row => row.ProductId).Select(group => (group.Key, group.Sum(row => row.Quantity))).Order(),
            cart.Items.Select(row => (row.ProductId, row.Quantity)).Order());
        Assert.All(outcome.Codes, status => Assert.Equal(HttpStatusCode.OK, status));
    }

    [Theory]
    [InlineData("FirstWishlist")]
    [InlineData("DuplicateProduct")]
    [InlineData("DistinctProducts")]
    public async Task Cor02_WishlistWritesPreserveDistinctMembershipAndRejectDuplicates(string scenario)
    {
        var ct = TestContext.Current.CancellationToken;
        using var staff = await fixture.SignInAsync("StoreManager");
        var target = await staff.CreateProductAsync("Wishlist target");
        var other = await staff.CreateProductAsync("Wishlist distinct");
        var seed = await staff.CreateProductAsync("Wishlist seed");
        var session = await fixture.RegisterCustomerAsync();
        using var first = session.OpenClient();
        using var second = session.OpenClient();

        if (scenario != "FirstWishlist")
        {
            using var added = await first.PostAsync($"/api/wishlist/{seed.Id}", null, ct);
            Assert.Equal(HttpStatusCode.OK, added.StatusCode);
        }

        var rightProduct = scenario == "DuplicateProduct" ? target.Id : other.Id;
        var outcome = await fixture.AtShoppingLockAsync(
            token => first.PostAsync($"/api/wishlist/{target.Id}", null, token),
            token => second.PostAsync($"/api/wishlist/{rightProduct}", null, token));

        await using var db = fixture.OpenVerificationContext();
        var saved = Assert.Single(await db.Wishlists.AsNoTracking().Include(row => row.Items)
            .Where(row => row.UserId == session.Id).ToListAsync(ct));
        Assert.Equal(saved.Items.Count, saved.Items.Select(row => row.ProductId).Distinct().Count());
        var accepted = new HashSet<int>();
        if (scenario != "FirstWishlist")
        {
            accepted.Add(seed.Id);
        }
        if (outcome.First == HttpStatusCode.OK)
        {
            accepted.Add(target.Id);
        }
        if (outcome.Second == HttpStatusCode.OK)
        {
            accepted.Add(rightProduct);
        }
        Assert.Equal(accepted.Order(), saved.Items.Select(row => row.ProductId).Order());

        var acceptedProduct = outcome.First == HttpStatusCode.OK ? target.Id : rightProduct;
        Assert.Contains(saved.Items, row => row.ProductId == acceptedProduct);
        using var duplicate = await first.PostAsync($"/api/wishlist/{acceptedProduct}", null, ct);
        await duplicate.ExpectErrorAsync(HttpStatusCode.Conflict, "Product is already in your wishlist.");
        if (scenario == "DuplicateProduct")
        {
            outcome.ExpectOneAccepted(HttpStatusCode.OK, HttpStatusCode.Conflict);
        }
        else
        {
            Assert.All(outcome.Codes, status => Assert.Equal(HttpStatusCode.OK, status));
        }
    }
}
