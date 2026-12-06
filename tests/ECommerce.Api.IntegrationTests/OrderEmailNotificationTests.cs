using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Auth;
using ECommerce.Application.DTOs.Discounts;
using ECommerce.Application.DTOs.Email;
using ECommerce.Application.DTOs.Orders;
using ECommerce.Application.Exceptions;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ECommerce.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class OrderEmailNotificationTests(ApiFixture fixture) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CheckoutAndReplayCommitOneNotificationWithTheOriginalPurchaseDetails()
    {
        var transport = new FakeEmailService();
        await using var host = fixture.CreateOrderEmailHost(new(transport));
        using var staff = await StaffAsync(host);
        var account = ApiRequests.NewRegistration();
        using var customer = await CustomerAsync(host, account);
        var product = await staff.StockedProductAsync("Notification <product>", price: 20m);
        await staff.PostAsync<DiscountDto>("/api/discounts", new SaveDiscountDto
        {
            Name = "Synthetic order discount", ProductId = product.Id, Type = DiscountType.FixedAmount, Value = 5m,
            StartDate = DateTimeOffset.UtcNow.AddHours(-1), EndDate = DateTimeOffset.UtcNow.AddHours(1)
        }, HttpStatusCode.Created);
        var request = await PreparePurchaseAsync(customer, product.Id, quantity: 2);
        var order = await PlaceAsync(customer, request);
        Assert.Equal((40m, 10m, 30m), (order.Subtotal, order.DiscountAmount, order.TotalAmount));

        await using (var db = fixture.OpenVerificationContext())
        {
            await db.Products.Where(row => row.Id == product.Id).ExecuteUpdateAsync(update => update
                .SetProperty(row => row.Name, "Renamed after checkout").SetProperty(row => row.Price, 99m), Ct);
        }

        Assert.Equal(order.Id, (await PlaceAsync(customer, request)).Id);
        await AssertEventsAsync(order.Id, "placed");
        Assert.Empty(transport.Messages);

        Assert.True(await ProcessNextAsync(host));
        Assert.False(await ProcessNextAsync(host));
        var message = Assert.Single(transport.Messages);
        AssertMessage(message, account.Email, order.Id, "placed", "Pending confirmation");
        var text = Assert.IsType<string>(message.PlainTextAlternative);
        Assert.Contains($"{product.Name}: 2 × 20.00 GEL", text);
        Assert.Contains("Discount: 10.00 GEL (Synthetic order discount)", text);
        Assert.Contains("Line total: 30.00 GEL", text);
        Assert.Contains("Subtotal: 40.00 GEL", text);
        Assert.Contains("Discounts: 10.00 GEL", text);
        Assert.Contains("Total: 30.00 GEL", text);
        Assert.Contains("Payment method: Cash on delivery", text);
        Assert.DoesNotContain("99.00 GEL", text);
        Assert.DoesNotContain("Renamed after checkout", text);
        Assert.DoesNotContain(order.ShippingAddress.AddressLine, text);
        Assert.Contains("Notification &lt;product&gt;", message.Body);
    }

    [Fact]
    public async Task FulfillmentQueuesOnlySuccessfulConfirmedShippedAndDeliveredTransitions()
    {
        var transport = new FakeEmailService();
        await using var host = fixture.CreateOrderEmailHost(new(transport));
        using var staff = await StaffAsync(host);
        var account = ApiRequests.NewRegistration();
        using var customer = await CustomerAsync(host, account);
        var product = await staff.StockedProductAsync("Fulfillment notifications");
        var order = await PlaceAsync(customer, await PreparePurchaseAsync(customer, product.Id));

        using (var invalid = await SetStatusAsync(staff, order.Id, OrderStatus.Shipped, Ct))
            Assert.Equal(HttpStatusCode.Conflict, invalid.StatusCode);
        await AssertEventsAsync(order.Id, "placed");

        await AdvanceAsync(staff, order.Id, OrderStatus.Confirmed);
        await AssertEventsAsync(order.Id, "placed", "confirmed");
        await AdvanceAsync(staff, order.Id, OrderStatus.Processing);
        await AssertEventsAsync(order.Id, "placed", "confirmed");
        await AdvanceAsync(staff, order.Id, OrderStatus.Shipped);
        await AssertEventsAsync(order.Id, "placed", "confirmed", "shipped");
        using (var invalid = await SetStatusAsync(staff, order.Id, OrderStatus.Delivered, Ct))
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        await AssertEventsAsync(order.Id, "placed", "confirmed", "shipped");
        await AdvanceAsync(staff, order.Id, OrderStatus.Delivered);
        await AssertEventsAsync(order.Id, "placed", "confirmed", "shipped", "delivered");

        await DrainAsync(host, 4);
        foreach (var (eventName, status) in new[] { ("confirmed", "Confirmed"), ("shipped", "Shipped"), ("delivered", "Delivered") })
            AssertMessage(Assert.Single(transport.Messages, msg => msg.Subject == $"Order #{order.Id} {eventName}"),
                account.Email, order.Id, eventName, status);
        await using var db = fixture.OpenVerificationContext();
        var saved = await db.Orders.AsNoTracking().SingleAsync(row => row.Id == order.Id, Ct);
        Assert.Equal((OrderStatus.Delivered, PaymentStatus.Paid), (saved.Status, saved.PaymentStatus));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CustomerAndStaffCancellationsNotifyTheOrderOwner(bool byStaff)
    {
        var transport = new FakeEmailService();
        await using var host = fixture.CreateOrderEmailHost(new(transport));
        using var staff = await StaffAsync(host);
        var account = ApiRequests.NewRegistration();
        using var customer = await CustomerAsync(host, account);
        var product = await staff.StockedProductAsync("Cancellation notification");
        var order = await PlaceAsync(customer, await PreparePurchaseAsync(customer, product.Id, quantity: 2));
        var actor = byStaff ? staff : customer;
        var path = byStaff ? $"/api/orders/{order.Id}/cancel" : $"/api/orders/my/{order.Id}/cancel";

        using (var response = await actor.PutAsync(path, null, Ct))
            Assert.Equal(OrderStatus.Cancelled, (await response.ReadAsync<OrderDto>(HttpStatusCode.OK)).Status);
        using (var duplicate = await actor.PutAsync(path, null, Ct))
            Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        await AssertEventsAsync(order.Id, "placed", "cancelled");
        await DrainAsync(host, 2);
        AssertMessage(Assert.Single(transport.Messages, msg => msg.Subject.EndsWith(" cancelled", StringComparison.Ordinal)),
            account.Email, order.Id, "cancelled", "Cancelled");

        await using var db = fixture.OpenVerificationContext();
        Assert.Equal(8, await db.Products.Where(row => row.Id == product.Id).Select(row => row.Stock).SingleAsync(Ct));
        Assert.Equal(1, await db.StockMovements.CountAsync(row => row.ProductId == product.Id && row.Type == StockMovementType.OrderCancelled, Ct));
    }

    [Theory]
    [InlineData("placed")]
    [InlineData("confirmed")]
    [InlineData("cancelled")]
    public async Task FailureAfterTheDatabaseWritesRollsBackTheEmailAndBusinessOperation(string eventName)
    {
        var transport = new FakeEmailService();
        await using var host = fixture.CreateOrderEmailHost(new(transport));
        using var staff = await StaffAsync(host);
        using var customer = await CustomerAsync(host, ApiRequests.NewRegistration());
        var product = await staff.StockedProductAsync("Notification rollback");
        var request = await PreparePurchaseAsync(customer, product.Id);
        var order = eventName == "placed" ? null : await PlaceAsync(customer, request);
        Guid? rolledBackId = null;
        fixture.Probes.AfterSave = async (db, ct) =>
        {
            var tracked = db.ChangeTracker.Entries<OutboxMessage>().SingleOrDefault();
            if (tracked is null)
                return;

            Assert.NotNull(db.Database.CurrentTransaction);
            Assert.True(await db.OutboxMessages.AnyAsync(row => row.Id == tracked.Entity.Id, ct));
            rolledBackId = tracked.Entity.Id;
            throw new InvalidOperationException("Synthetic failure after order and email were written.");
        };

        try
        {
            using var response = eventName switch
            {
                "placed" => await customer.PostAsJsonAsync("/api/orders", request, Ct),
                "confirmed" => await SetStatusAsync(staff, order!.Id, OrderStatus.Confirmed, Ct),
                _ => await staff.PutAsync($"/api/orders/{order!.Id}/cancel", null, Ct)
            };
            await response.ExpectErrorAsync(HttpStatusCode.InternalServerError, "An unexpected error occurred.");
        }
        finally
        {
            fixture.Probes.AfterSave = null;
        }

        Assert.NotNull(rolledBackId);
        await using var verify = fixture.OpenVerificationContext();
        Assert.False(await verify.OutboxMessages.AnyAsync(row => row.Id == rolledBackId, Ct));
        Assert.Equal(order is null ? 8 : 7, await verify.Products.Where(row => row.Id == product.Id).Select(row => row.Stock).SingleAsync(Ct));
        var checkoutKey = Guid.Parse(request.IdempotencyKey);
        var committed = await verify.Orders.AsNoTracking().SingleOrDefaultAsync(row => row.CheckoutKey == checkoutKey, Ct);
        if (order is null)
        {
            Assert.Null(committed);
            Assert.Empty(await verify.OutboxMessages.ToListAsync(Ct));
            Assert.True(await verify.CartItems.AnyAsync(row => row.ProductId == product.Id, Ct));
        }
        else
        {
            Assert.Equal(OrderStatus.Pending, committed?.Status);
            await AssertEventsAsync(order.Id, "placed");
        }
        Assert.False(await verify.StockMovements.AnyAsync(row => row.ProductId == product.Id && row.Type == StockMovementType.OrderCancelled, Ct));
        Assert.Empty(transport.Messages);
    }

    [Fact]
    public async Task ConcurrentConfirmationRequestsCommitOneNotification()
    {
        var transport = new FakeEmailService();
        await using var host = fixture.CreateOrderEmailHost(new(transport));
        using var manager = await StaffAsync(host);
        using var admin = await StaffAsync(host, "Admin");
        using var customer = await CustomerAsync(host, ApiRequests.NewRegistration());
        var product = await manager.StockedProductAsync("Concurrent confirmation email");
        var order = await PlaceAsync(customer, await PreparePurchaseAsync(customer, product.Id));

        var results = await fixture.AtShoppingLockAsync(
            token => SetStatusAsync(manager, order.Id, OrderStatus.Confirmed, token),
            token => SetStatusAsync(admin, order.Id, OrderStatus.Confirmed, token));

        Assert.All(results.Codes, code => Assert.Equal(HttpStatusCode.OK, code));
        await AssertEventsAsync(order.Id, "placed", "confirmed");
        await DrainAsync(host, 2);
        Assert.Single(transport.Messages, msg => msg.Subject == $"Order #{order.Id} confirmed");
    }

    [Fact]
    public async Task SmtpFailureOnlyAffectsTheDeliveryAttemptAfterCheckoutCommits()
    {
        var transport = new FakeEmailService(unavailable: true);
        await using var host = fixture.CreateOrderEmailHost(new(transport));
        using var staff = await StaffAsync(host);
        using var customer = await CustomerAsync(host, ApiRequests.NewRegistration());
        var product = await staff.StockedProductAsync("SMTP isolation");
        var order = await PlaceAsync(customer, await PreparePurchaseAsync(customer, product.Id));
        await AssertEventsAsync(order.Id, "placed");
        Assert.Empty(transport.Messages);

        Assert.True(await ProcessNextAsync(host));
        await using var db = fixture.OpenVerificationContext();
        var queued = await db.OutboxMessages.AsNoTracking().SingleAsync(Ct);
        Assert.Equal((OutboxMessageStatus.Pending, 1, "smtp-delivery-failed"), (queued.Status, queued.AttemptCount, queued.LastFailure));
        Assert.Equal(OrderStatus.Pending, (await db.Orders.AsNoTracking().SingleAsync(row => row.Id == order.Id, Ct)).Status);
        Assert.Equal(7, await db.Products.Where(row => row.Id == product.Id).Select(row => row.Stock).SingleAsync(Ct));
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public async Task DisabledFlagsAllowCheckoutAndFulfillmentWithoutAnEncryptionKey(bool notifications, bool smtp, bool outbox)
    {
        var transport = new FakeEmailService();
        await using var host = fixture.CreateOrderEmailHost(new(transport, notifications, smtp, outbox));
        using var staff = await StaffAsync(host);
        using var customer = await CustomerAsync(host, ApiRequests.NewRegistration());
        var product = await staff.StockedProductAsync("Disabled notification order");
        var order = await PlaceAsync(customer, await PreparePurchaseAsync(customer, product.Id));
        await AdvanceAsync(staff, order.Id, OrderStatus.Confirmed);

        await AssertEventsAsync(order.Id);
        Assert.Empty(transport.Messages);
    }

    [Fact]
    public async Task UnconfirmedAccountIsSkippedAndLaterConfirmationDoesNotBackfillPlacement()
    {
        var transport = new FakeEmailService();
        await using var host = fixture.CreateOrderEmailHost(new(transport));
        using var staff = await StaffAsync(host);
        var account = ApiRequests.NewRegistration();
        using var customer = await CustomerAsync(host, account, confirmed: false);
        var product = await staff.StockedProductAsync("Unconfirmed email order");
        var request = await PreparePurchaseAsync(customer, product.Id);
        var order = await PlaceAsync(customer, request);
        await AssertEventsAsync(order.Id);

        await ConfirmAccountAsync(order.UserId);
        Assert.Equal(order.Id, (await PlaceAsync(customer, request)).Id);
        await AssertEventsAsync(order.Id);
        await AdvanceAsync(staff, order.Id, OrderStatus.Confirmed);
        await AssertEventsAsync(order.Id, "confirmed");
        await DrainAsync(host, 1);
        AssertMessage(Assert.Single(transport.Messages), account.Email, order.Id, "confirmed", "Confirmed");
    }

    private async Task<HttpClient> StaffAsync(NexoraWebApplicationFactory host, string role = "StoreManager")
    {
        var account = await fixture.SeedIdentityAsync(role);
        var client = host.CreateApiClient();
        try
        {
            client.UseBearer((await client.LoginAsync(account)).Token);
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private async Task<HttpClient> CustomerAsync(NexoraWebApplicationFactory host, RegisterRequestDto account, bool confirmed = true)
    {
        var client = host.CreateApiClient();
        try
        {
            var session = await client.RegisterAsync(account);
            if (confirmed)
                await ConfirmAccountAsync(session.UserId);
            client.UseBearer(session.Token);
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private async Task ConfirmAccountAsync(int id)
    {
        await using var db = fixture.OpenVerificationContext();
        Assert.Equal(1, await db.Users.Where(row => row.Id == id)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.EmailConfirmed, true), Ct));
    }

    private static async Task<CreateOrderDto> PreparePurchaseAsync(HttpClient customer, int productId, int quantity = 1)
    {
        var address = await customer.CreateAddressAsync();
        await customer.AddCartItemAsync(productId, quantity);
        return TestData.OrderRequest(await customer.PreviewAsync(address.Id));
    }

    private static Task<OrderDto> PlaceAsync(HttpClient customer, CreateOrderDto request) =>
        customer.PostAsync<OrderDto>("/api/orders", request, HttpStatusCode.Created);

    private static Task<HttpResponseMessage> SetStatusAsync(HttpClient staff, int id, OrderStatus status, CancellationToken ct,
        bool paymentReceived = false) => staff.PutAsJsonAsync($"/api/orders/{id}/status",
        new UpdateOrderStatusDto { Status = status, PaymentReceived = paymentReceived }, ct);

    private static async Task AdvanceAsync(HttpClient staff, int id, OrderStatus status)
    {
        using var response = await SetStatusAsync(staff, id, status, Ct, paymentReceived: status == OrderStatus.Delivered);
        Assert.Equal(status, (await response.ReadAsync<OrderDto>(HttpStatusCode.OK)).Status);
    }

    private async Task AssertEventsAsync(int orderId, params string[] events)
    {
        await using var db = fixture.OpenVerificationContext();
        var hashes = await db.OutboxMessages.Select(row => row.DeduplicationKeyHash).ToListAsync(Ct);
        var expected = events.Select(eventName => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"order:{orderId}:{eventName}"))));
        Assert.Equal(expected.Order(), hashes.Select(Convert.ToHexString).Order());
    }

    private static async Task<bool> ProcessNextAsync(NexoraWebApplicationFactory host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IEmailOutboxProcessor>().ProcessNextAsync(Ct);
    }

    private static async Task DrainAsync(NexoraWebApplicationFactory host, int count)
    {
        for (var index = 0; index < count; index++)
            Assert.True(await ProcessNextAsync(host));
        Assert.False(await ProcessNextAsync(host));
    }

    private static void AssertMessage(EmailMessageDto message, string email, int id, string eventName, string status)
    {
        Assert.Equal(email, message.RecipientAddress);
        Assert.Equal($"Order #{id} {eventName}", message.Subject);
        Assert.True(message.IsHtml);
        Assert.Contains($"href=\"https://store.example.test/orders/{id}\"", message.Body);
        Assert.Contains($"https://store.example.test/orders/{id}", message.PlainTextAlternative);
        Assert.Contains($"Status: {status}", message.PlainTextAlternative);
    }

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        // The fixture is isolated, and its collection runs serially. Other email suites can start with an empty queue.
        await using var db = fixture.OpenVerificationContext();
        await db.OutboxMessages.ExecuteDeleteAsync();
    }

    private sealed class FakeEmailService(bool unavailable = false) : IEmailService
    {
        public List<EmailMessageDto> Messages { get; } = [];

        public Task SendAsync(EmailMessageDto message, CancellationToken cancellationToken = default)
        {
            Messages.Add(message);
            return unavailable ? Task.FromException(new EmailDeliveryException("Synthetic SMTP unavailable")) : Task.CompletedTask;
        }
    }
}
