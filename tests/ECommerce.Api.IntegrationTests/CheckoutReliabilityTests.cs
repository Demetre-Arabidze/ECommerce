using System.Net;
using System.Net.Http.Json;
using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Application.DTOs.Orders;
using ECommerce.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class CheckoutReliabilityTests(ApiFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ReplayAfterCartClearingAndRepopulationSurvivesExpirationAndHostRestart()
    {
        var ct = Ct;
        using var staff = await fixture.SignInAsync("StoreManager");
        var product = await staff.StockedProductAsync("Replay item");
        var account = await fixture.SeedIdentityAsync("Customer");
        var clock = new CheckoutClock();
        int userId, orderId, cartId;
        CreateOrderDto request;
        await using (var firstHost = fixture.CreateCheckoutHost(clock))
        {
            using var customer = firstHost.CreateApiClient();
            var login = await customer.LoginAsync(account);
            userId = login.UserId;
            customer.UseBearer(login.Token);
            var address = await customer.CreateAddressAsync();
            var cart = await customer.AddCartItemAsync(product.Id, 2);
            cartId = cart.Id!.Value;
            var preview = await customer.PreviewAsync(address.Id);
            Assert.Equal(39.98m, preview.Purchase.TotalAmount);
            Assert.Equal(19.99m, Assert.Single(preview.Purchase.Items).FinalUnitPrice);
            await using (var before = fixture.OpenVerificationContext())
            {
                Assert.False(await before.Orders.AnyAsync(row => row.UserId == userId, ct));
                Assert.Equal(8, await before.Products.Where(row => row.Id == product.Id).Select(row => row.Stock).SingleAsync(ct));
                Assert.Equal(2, await before.CartItems.Where(row => row.CartId == cartId).Select(row => row.Quantity).SingleAsync(ct));
                Assert.False(await before.StockMovements.AnyAsync(row => row.ProductId == product.Id && row.Type == StockMovementType.OrderPlaced, ct));
            }

            request = TestData.OrderRequest(preview);
            // Deliberately discard the successful response body, then recover with the same request.
            using (var lost = await customer.PostAsJsonAsync("/api/orders", request, ct))
                Assert.Equal(HttpStatusCode.Created, lost.StatusCode);
            var recovered = await PlaceAsync(customer, request);
            orderId = recovered.Id;
            await customer.AddCartItemAsync(product.Id);
            clock.Now = preview.ExpiresAt.AddSeconds(1);
            Assert.Equal(orderId, (await PlaceAsync(customer, request)).Id);
            var newExpiredRequest = TestData.OrderRequest(preview);
            using var expired = await customer.PostAsJsonAsync("/api/orders", newExpiredRequest, ct);
            await expired.ExpectCheckoutConflictAsync("checkout_confirmation_expired");
        }

        await using (var db = fixture.OpenVerificationContext())
        {
            var saved = await db.Orders.SingleAsync(row => row.Id == orderId, ct);
            saved.Status = OrderStatus.Confirmed;
            var current = await db.Products.SingleAsync(row => row.Id == product.Id, ct);
            current.Price = 34m;
            await db.SaveChangesAsync(ct);
        }

        // This is a new application host and a new synthetic signing key against the same owned catalog.
        await using var restarted = fixture.CreateCheckoutHost(clock);
        using var returning = restarted.CreateApiClient();
        returning.UseBearer((await returning.LoginAsync(account)).Token);
        var replay = await PlaceAsync(returning, request);
        Assert.Equal(orderId, replay.Id);
        Assert.Equal(OrderStatus.Confirmed, replay.Status);
        Assert.Equal(39.98m, replay.TotalAmount);
        Assert.Equal(19.99m, Assert.Single(replay.Items).UnitPrice);
        await using var after = fixture.OpenVerificationContext();
        Assert.Single(await after.Orders.Where(row => row.UserId == userId).ToListAsync(ct));
        Assert.Single(await after.OrderItems.Where(row => row.OrderId == orderId).ToListAsync(ct));
        Assert.Single(await after.StockMovements.Where(row => row.ProductId == product.Id && row.Type == StockMovementType.OrderPlaced).ToListAsync(ct));
        Assert.Equal(6, await after.Products.Where(row => row.Id == product.Id).Select(row => row.Stock).SingleAsync(ct));
        Assert.Equal(1, await after.CartItems.Where(row => row.CartId == cartId).Select(row => row.Quantity).SingleAsync(ct));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConcurrentSameKeyRequestsAreSerialized(bool incompatible)
    {
        using var staff = await fixture.SignInAsync("StoreManager");
        var product = await staff.StockedProductAsync("Same key");
        var person = await fixture.RegisterCustomerAsync();
        using var first = person.OpenClient();
        using var second = person.OpenClient();
        var address = await first.CreateAddressAsync();
        await first.AddCartItemAsync(product.Id);
        var key = Guid.NewGuid();
        var request = TestData.OrderRequest(await first.PreviewAsync(address.Id), key: key);
        var duplicate = incompatible
            ? TestData.OrderRequest(await first.PreviewAsync((await first.CreateAddressAsync()).Id), key: key)
            : request;
        var orderIds = new System.Collections.Concurrent.ConcurrentBag<int>();

        async Task<HttpResponseMessage> Submit(HttpClient client, CreateOrderDto body, CancellationToken ct)
        {
            var response = await client.PostAsJsonAsync("/api/orders", body, ct);
            if (response.StatusCode == HttpStatusCode.Conflict)
                await response.ExpectCheckoutConflictAsync("checkout_key_conflict");
            if (response.StatusCode == HttpStatusCode.Created)
                orderIds.Add((await response.ReadAsync<OrderDto>(HttpStatusCode.Created)).Id);
            return response;
        }

        var outcome = await fixture.AtShoppingLockAsync(
            ct => Submit(first, request, ct), ct => Submit(second, duplicate, ct));
        if (incompatible) outcome.ExpectOneAccepted(HttpStatusCode.Created, HttpStatusCode.Conflict);
        else Assert.All(outcome.Codes, status => Assert.Equal(HttpStatusCode.Created, status));

        var orderId = Assert.Single(orderIds.Distinct());
        await using var db = fixture.OpenVerificationContext();
        var saved = Assert.Single(await db.Orders.Where(row => row.UserId == person.Id).Include(row => row.Items).ToListAsync(Ct));
        Assert.Equal((orderId, (Guid?)key), (saved.Id, saved.CheckoutKey));
        Assert.Single(saved.Items);
        Assert.Single(await db.StockMovements.Where(row => row.ProductId == product.Id && row.Type == StockMovementType.OrderPlaced).ToListAsync(Ct));
    }

    [Fact]
    public async Task CheckoutKeysAreCustomerScopedAndWrongCustomerTokensDoNotAuthorizeAPurchase()
    {
        using var staff = await fixture.SignInAsync("StoreManager");
        var product = await staff.StockedProductAsync("Scoped key");
        var first = await fixture.RegisterCustomerAsync();
        var second = await fixture.RegisterCustomerAsync();
        using var a = first.OpenClient();
        using var b = second.OpenClient();
        var addressA = await a.CreateAddressAsync();
        var addressB = await b.CreateAddressAsync();
        await a.AddCartItemAsync(product.Id);
        await b.AddCartItemAsync(product.Id);
        var key = Guid.NewGuid();
        var previewA = await a.PreviewAsync(addressA.Id);
        var requestA = TestData.OrderRequest(previewA, key: key);
        var requestB = TestData.OrderRequest(await b.PreviewAsync(addressB.Id), key: key);
        var firstOrder = await PlaceAsync(a, requestA);

        var wrong = TestData.OrderRequest(previewA, key: key);
        wrong.AddressId = addressB.Id;
        using var response = await b.PostAsJsonAsync("/api/orders", wrong, Ct);
        await response.ExpectCheckoutConflictAsync("checkout_confirmation_required");

        var secondOrder = await PlaceAsync(b, requestB);
        Assert.Equal(first.Id, firstOrder.UserId);
        Assert.Equal(second.Id, secondOrder.UserId);
        Assert.NotEqual(firstOrder.Id, secondOrder.Id);

        requestA.ConfirmationToken = (await NewPreviewForAsync(a, addressA.Id, product.Id)).ConfirmationToken;
        using var incompatible = await a.PostAsJsonAsync("/api/orders", requestA, Ct);
        await incompatible.ExpectCheckoutConflictAsync("checkout_key_conflict");

        static async Task<CheckoutPreviewDto> NewPreviewForAsync(HttpClient client, int address, int productId)
        {
            await client.AddCartItemAsync(productId);
            return await client.PreviewAsync(address);
        }
    }

    [Theory]
    [InlineData("", null, HttpStatusCode.BadRequest)]
    [InlineData("xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx", null, HttpStatusCode.BadRequest)]
    [InlineData(null, "", HttpStatusCode.BadRequest)]
    [InlineData(null, "tampered", HttpStatusCode.Conflict)]
    public async Task MissingInvalidOrTamperedCheckoutCredentialsAreRejected(string? key, string? token, HttpStatusCode expected)
    {
        using var staff = await fixture.SignInAsync("StoreManager");
        var product = await staff.StockedProductAsync("Invalid credential");
        var session = await fixture.RegisterCustomerAsync();
        using var customer = session.OpenClient();
        var address = await customer.CreateAddressAsync();
        await customer.AddCartItemAsync(product.Id);
        var preview = await customer.PreviewAsync(address.Id);
        var request = TestData.OrderRequest(preview);
        if (key is not null) request.IdempotencyKey = key;
        if (token is not null)
        {
            // Alter a byte of a correctly shaped token without changing the version prefix.
            request.ConfirmationToken = token == "tampered"
                ? preview.ConfirmationToken[..5] + (preview.ConfirmationToken[5] == 'A' ? "B" : "A") + preview.ConfirmationToken[6..]
                : token;
        }
        using var response = await customer.PostAsJsonAsync("/api/orders", request, Ct);
        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.Conflict) await response.ExpectCheckoutConflictAsync("checkout_confirmation_required");
        await using var db = fixture.OpenVerificationContext();
        Assert.False(await db.Orders.AnyAsync(row => row.UserId == session.Id, Ct));
    }

    private static Task<OrderDto> PlaceAsync(HttpClient client, CreateOrderDto request) =>
        client.PostAsync<OrderDto>("/api/orders", request, HttpStatusCode.Created);

    private sealed class CheckoutClock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
