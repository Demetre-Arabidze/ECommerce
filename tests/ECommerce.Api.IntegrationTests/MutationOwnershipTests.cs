using System.Net;
using System.Net.Http.Json;
using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Application.DTOs.Adresses;
using ECommerce.Application.DTOs.Cart;
using ECommerce.Application.DTOs.Orders;
using ECommerce.Application.DTOs.ProductReviews;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class MutationOwnershipTests(ApiFixture fixture)
{
    [Fact]
    public async Task AnotherCustomerCannotCancelPlacedOrderOrRestoreItsStock()
    {
        var ct = TestContext.Current.CancellationToken;
        var session = await fixture.RegisterCustomerAsync();
        using var owner = session.OpenClient();
        using var other = await fixture.SignInAsync("Customer");
        using var staff = await fixture.SignInAsync("StoreManager");
        var product = await staff.StockedProductAsync("Order ownership");
        var address = await owner.CreateAddressAsync();
        var cart = await owner.AddCartItemAsync(product.Id);
        var order = await owner.PostAsync<OrderDto>("/api/orders", await owner.PrepareOrderAsync(address.Id, cart.TotalPrice), HttpStatusCode.Created);

        using var denied = await other.PutAsync($"/api/orders/my/{order.Id}/cancel", null, ct);
        await denied.ExpectErrorAsync(HttpStatusCode.NotFound, "Order not found.");

        await using var db = fixture.OpenVerificationContext();
        Assert.Equal(OrderStatus.Pending, await db.Orders.Where(row => row.Id == order.Id).Select(row => row.Status).SingleAsync(ct));
        Assert.Equal(7, await db.Products.Where(row => row.Id == product.Id).Select(row => row.Stock).SingleAsync(ct));
        Assert.False(await db.StockMovements.AnyAsync(row => row.ProductId == product.Id && row.Type == StockMovementType.OrderCancelled, ct));
    }

    [Fact]
    public async Task AnotherCustomerCannotUpdateOrDeleteOwnersAddress()
    {
        var ct = TestContext.Current.CancellationToken;
        var session = await fixture.RegisterCustomerAsync();
        using var owner = session.OpenClient();
        using var other = await fixture.SignInAsync("Customer");
        var address = await owner.CreateAddressAsync();
        var path = $"/api/addresses/{address.Id}";

        using var put = await other.PutAsJsonAsync(path, new UpdateAddressDto
        {
            RecipientName = address.RecipientName,
            AddressLine = "Changed address",
            City = address.City,
            Country = address.Country,
            PostalCode = address.PostalCode,
            PhoneNumber = address.PhoneNumber
        }, ct);
        using var delete = await other.DeleteAsync(path, ct);
        await put.ExpectErrorAsync(HttpStatusCode.NotFound, "Address not found.");
        await delete.ExpectErrorAsync(HttpStatusCode.NotFound, "Address not found.");

        await using var db = fixture.OpenVerificationContext();
        var saved = await db.Addresses.AsNoTracking().SingleAsync(row => row.Id == address.Id, ct);
        Assert.Equal(session.Id, saved.UserId);
        Assert.Equal(address.AddressLine, saved.AddressLine);
        Assert.True(saved.IsDefault);
    }

    [Fact]
    public async Task AnotherCustomerCannotUpdateOrDeleteAnItemFromOwnersCart()
    {
        var ct = TestContext.Current.CancellationToken;
        using var staff = await fixture.SignInAsync("StoreManager");
        using var owner = await fixture.SignInAsync("Customer");
        using var other = await fixture.SignInAsync("Customer");
        var product = await staff.StockedProductAsync("Cart ownership");
        var ownCart = await owner.AddCartItemAsync(product.Id, quantity: 2);
        var otherCart = await other.AddCartItemAsync(product.Id);
        var line = Assert.Single(ownCart.Items);
        var path = $"/api/cart/items/{line.Id}";

        using var put = await other.PutAsJsonAsync(path, new UpdateCartItemDto { Quantity = 3 }, ct);
        using var delete = await other.DeleteAsync(path, ct);
        await put.ExpectErrorAsync(HttpStatusCode.NotFound, "Cart item not found.");
        await delete.ExpectErrorAsync(HttpStatusCode.NotFound, "Cart item not found.");

        await using var db = fixture.OpenVerificationContext();
        var rows = await db.CartItems.AsNoTracking().Where(row => row.CartId == ownCart.Id || row.CartId == otherCart.Id)
            .OrderBy(row => row.Id).Select(row => new { row.Id, row.Quantity }).ToArrayAsync(ct);
        Assert.Equal(new[] { line.Id, Assert.Single(otherCart.Items).Id }, rows.Select(row => row.Id));
        Assert.Equal(new[] { 2, 1 }, rows.Select(row => row.Quantity));
    }

    [Fact]
    public async Task MyReviewMutationsCannotChangeAnotherCustomersReviewForTheSameProduct()
    {
        var ct = TestContext.Current.CancellationToken;
        using var staff = await fixture.SignInAsync("StoreManager");
        var author = await fixture.RegisterCustomerAsync();
        using var other = await fixture.SignInAsync("Customer");
        var product = await staff.CreateProductAsync("Review ownership");
        const string comment = "The original synthetic review.";
        var review = new ProductReview { UserId = author.Id, ProductId = product.Id, Rating = 4, Comment = comment };
        await using (var seed = fixture.OpenVerificationContext())
        {
            seed.ProductReviews.Add(review);
            await seed.SaveChangesAsync(ct);
        }

        var path = $"/api/products/{product.Id}/reviews/my";
        using var put = await other.PutAsJsonAsync(path, new SaveProductReviewDto { Rating = 1, Comment = "Different review comment" }, ct);
        using var delete = await other.DeleteAsync(path, ct);
        await put.ExpectErrorAsync(HttpStatusCode.NotFound, "Review not found.");
        await delete.ExpectErrorAsync(HttpStatusCode.NotFound, "Review not found.");

        await using var db = fixture.OpenVerificationContext();
        var saved = await db.ProductReviews.AsNoTracking().SingleAsync(row => row.Id == review.Id, ct);
        Assert.Equal(author.Id, saved.UserId);
        Assert.Equal(product.Id, saved.ProductId);
        Assert.Equal(4, saved.Rating);
        Assert.Equal(comment, saved.Comment);
    }
}
