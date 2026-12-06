using System.Net;
using System.Net.Http.Json;
using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Application.DTOs.Cart;
using ECommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class ShoppingContentionTests(ApiFixture fixture)
{
    [Theory]
    [InlineData("FirstCart", Explicit = true)]
    [InlineData("SameNewLine", Explicit = true)]
    [InlineData("ExistingQuantity", Explicit = true)]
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
        var outcome = await fixture.AtSaveAsync<Cart>(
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
        Assert.Contains(HttpStatusCode.OK, outcome.Codes);
        Assert.All(outcome.Codes, status => Assert.Contains(status, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }));
    }

    [Theory]
    [InlineData("FirstWishlist", Explicit = true)]
    [InlineData("DuplicateProduct", Explicit = true)]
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
        var outcome = await fixture.AtSaveAsync<WishlistItem>(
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
            Assert.Contains(HttpStatusCode.OK, outcome.Codes);
            Assert.All(outcome.Codes, status => Assert.Contains(status, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }));
        }
    }
}
