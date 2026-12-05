using System.Net;
using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Application.DTOs.Adresses;
using ECommerce.Application.DTOs.Orders;
using ECommerce.Domain.Entities;

namespace ECommerce.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class OwnershipTests(ApiFixture fixture)
{
    private static CancellationToken TestCancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AnotherCustomerCannotRetrieveAnExistingSavedAddress()
    {
        using var owner = await fixture.SignInAsync("Customer");
        using var other = await fixture.SignInAsync("Customer");
        var address = await owner.CreateAddressAsync();
        var path = $"/api/addresses/{address.Id}";

        using var denied = await other.GetAsync(path, TestCancellation);

        await denied.ExpectErrorAsync(HttpStatusCode.NotFound, "Address not found.");
        var owned = await owner.GetAsync<AddressDto>(path);
        Assert.Equal(address.Id, owned.Id);
        Assert.Equal(address.AddressLine, owned.AddressLine);
    }

    [Fact]
    public async Task AnotherCustomerCannotRetrieveAnExistingOrder()
    {
        using var owner = fixture.CreateClient();
        var session = await owner.RegisterAsync(ApiRequests.NewRegistration());
        owner.UseBearer(session.Token);
        using var other = await fixture.SignInAsync("Customer");
        var address = await owner.CreateAddressAsync();
        var order = new Order
        {
            UserId = session.UserId,
            RecipientName = address.RecipientName,
            PhoneNumber = address.PhoneNumber,
            AddressLine = address.AddressLine,
            City = address.City,
            PostalCode = address.PostalCode,
            Country = address.Country,
            Subtotal = 10m,
            TotalAmount = 10m
        };
        await using (var db = fixture.OpenVerificationContext())
        {
            db.Orders.Add(order);
            await db.SaveChangesAsync(TestCancellation);
        }

        var path = $"/api/orders/my/{order.Id}";
        using var denied = await other.GetAsync(path, TestCancellation);

        await denied.ExpectErrorAsync(HttpStatusCode.NotFound, "Order not found.");
        var owned = await owner.GetAsync<OrderDto>(path);
        Assert.Equal(order.Id, owned.Id);
        Assert.Equal(session.UserId, owned.UserId);
        Assert.Equal(address.RecipientName, owned.ShippingAddress.RecipientName);
        Assert.Equal(order.TotalAmount, owned.TotalAmount);
    }
}
