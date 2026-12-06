using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Email;
using ECommerce.Application.DTOs.Orders;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ECommerce.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class StaffOrderNotificationTests(ApiFixture fixture) : IAsyncLifetime
{
    private const string OperationsAddress = "Ops@example.test";
    private const string DispatchAddress = "dispatch@example.test";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CheckoutAndReplayQueueOneStaffEmailPerMailboxRegardlessOfCustomerConfirmation(bool confirmed)
    {
        var transport = new FakeEmailService();
        await using var host = CreateHost(transport, customerEmails: true,
            recipients: [$"  {OperationsAddress}  ", DispatchAddress, "ops@EXAMPLE.TEST"]);
        using var client = host.CreateApiClient();
        var sale = await PrepareAsync(host, client, confirmed);
        var order = await PlaceAsync(client, sale.Request);

        var replay = await PlaceAsync(client, sale.Request);
        Assert.Equal(order.Id, replay.Id);
        await AssertOutboxKeysAsync(order.Id, confirmed, OperationsAddress, DispatchAddress);
        Assert.Empty(transport.Messages);

        await ProcessEmailsAsync(host, confirmed ? 3 : 2);
        var staffEmails = transport.Messages.Where(message => message.Subject == $"New order #{order.Id}").ToArray();
        Assert.Equal(new[] { OperationsAddress, DispatchAddress }.Order(), staffEmails.Select(message => message.RecipientAddress).Order());
        foreach (var email in staffEmails)
            AssertStaffMessage(email, order, sale.CustomerEmail);

        if (confirmed)
        {
            var customerEmail = Assert.Single(transport.Messages, message => message.RecipientAddress == sale.CustomerEmail);
            Assert.Equal($"Order #{order.Id} placed", customerEmail.Subject);
            Assert.Contains($"https://store.example.test/orders/{order.Id}", customerEmail.PlainTextAlternative);
        }
        else
        {
            Assert.DoesNotContain(transport.Messages, message => message.RecipientAddress == sale.CustomerEmail);
        }
    }

    [Theory]
    [InlineData(false, true, true, true)]
    [InlineData(true, false, true, true)]
    [InlineData(true, true, false, true)]
    [InlineData(true, true, true, false)]
    public async Task BothStaffSwitchesAndDeliveryFlagsAreRequired(bool staff, bool newOrder, bool smtp, bool outbox)
    {
        var transport = new FakeEmailService();
        await using var host = CreateHost(transport, staffEnabled: staff, newOrderEnabled: newOrder, smtp: smtp, outbox: outbox,
            customerEmails: true);
        using var client = host.CreateApiClient();
        var sale = await PrepareAsync(host, client, confirmed: true);
        var order = await PlaceAsync(client, sale.Request);

        var customerEligible = smtp && outbox;
        await AssertOutboxKeysAsync(order.Id, customerEligible);
        await ProcessEmailsAsync(host, customerEligible ? 1 : 0);
        Assert.All(transport.Messages, email => Assert.Equal(sale.CustomerEmail, email.RecipientAddress));
    }

    [Fact]
    public async Task ConcurrentReplayCommitsOneOrderAndOneRowPerRecipient()
    {
        var transport = new FakeEmailService();
        await using var host = CreateHost(transport, recipients: [OperationsAddress, DispatchAddress]);
        using var client = host.CreateApiClient();
        var sale = await PrepareAsync(host, client);

        var outcome = await fixture.AtShoppingLockAsync(
            token => client.PostAsJsonAsync("/api/orders", sale.Request, token),
            token => client.PostAsJsonAsync("/api/orders", sale.Request, token));

        Assert.All(outcome.Codes, code => Assert.Equal(HttpStatusCode.Created, code));
        await using var db = fixture.OpenVerificationContext();
        var key = Guid.Parse(sale.Request.IdempotencyKey);
        var order = await db.Orders.AsNoTracking().SingleAsync(row => row.CheckoutKey == key, Ct);
        await AssertOutboxKeysAsync(order.Id, customerEmail: false, OperationsAddress, DispatchAddress);
        Assert.Equal(1, await db.StockMovements.CountAsync(row => row.ProductId == sale.ProductId && row.Type == StockMovementType.OrderPlaced, Ct));
    }

    [Fact]
    public async Task CheckoutRollbackDiscardsAllStaffMessagesAndBusinessWrites()
    {
        var transport = new FakeEmailService();
        await using var host = CreateHost(transport, recipients: [OperationsAddress, DispatchAddress]);
        using var client = host.CreateApiClient();
        var sale = await PrepareAsync(host, client);
        var rowsWrittenBeforeRollback = false;
        fixture.Probes.AfterSave = async (db, ct) =>
        {
            var outboxIds = db.ChangeTracker.Entries<OutboxMessage>().Select(entry => entry.Entity.Id).ToArray();
            if (outboxIds.Length == 0)
                return;

            Assert.NotNull(db.Database.CurrentTransaction);
            Assert.Equal(2, await db.OutboxMessages.CountAsync(row => outboxIds.Contains(row.Id), ct));
            rowsWrittenBeforeRollback = true;
            throw new InvalidOperationException("Synthetic checkout failure after writing staff emails.");
        };

        try
        {
            using var failed = await client.PostAsJsonAsync("/api/orders", sale.Request, Ct);
            await failed.ExpectErrorAsync(HttpStatusCode.InternalServerError, "An unexpected error occurred.");
        }
        finally
        {
            fixture.Probes.AfterSave = null;
        }

        Assert.True(rowsWrittenBeforeRollback);
        await using var verify = fixture.OpenVerificationContext();
        var key = Guid.Parse(sale.Request.IdempotencyKey);
        Assert.False(await verify.OutboxMessages.AnyAsync(Ct));
        Assert.False(await verify.Orders.AnyAsync(row => row.CheckoutKey == key, Ct));
        Assert.Equal(8, await verify.Products.Where(row => row.Id == sale.ProductId).Select(row => row.Stock).SingleAsync(Ct));
        Assert.Equal(2, await verify.CartItems.Where(row => row.ProductId == sale.ProductId).Select(row => row.Quantity).SingleAsync(Ct));
        Assert.False(await verify.StockMovements.AnyAsync(row => row.ProductId == sale.ProductId && row.Type == StockMovementType.OrderPlaced, Ct));
        Assert.Empty(transport.Messages);

        var recovered = await PlaceAsync(client, sale.Request);
        await AssertOutboxKeysAsync(recovered.Id, customerEmail: false, OperationsAddress, DispatchAddress);
    }

    [Fact]
    public async Task SmtpFailureOnlyAffectsDeliveryAfterTheOrderCommits()
    {
        var transport = new FakeEmailService(unavailable: true);
        await using var host = CreateHost(transport);
        using var client = host.CreateApiClient();
        var sale = await PrepareAsync(host, client);
        var order = await PlaceAsync(client, sale.Request);
        Assert.Empty(transport.Messages);

        await ProcessEmailsAsync(host, 1);
        await using var db = fixture.OpenVerificationContext();
        var queued = await db.OutboxMessages.AsNoTracking().SingleAsync(Ct);
        Assert.Equal((OutboxMessageStatus.Pending, 1, "smtp-delivery-failed"), (queued.Status, queued.AttemptCount, queued.LastFailure));
        Assert.Equal(OrderStatus.Pending, await db.Orders.Where(row => row.Id == order.Id).Select(row => row.Status).SingleAsync(Ct));
        Assert.Equal(6, await db.Products.Where(row => row.Id == sale.ProductId).Select(row => row.Stock).SingleAsync(Ct));
        AssertStaffMessage(Assert.Single(transport.Messages), order, sale.CustomerEmail);
    }

    private NexoraWebApplicationFactory CreateHost(FakeEmailService transport, bool staffEnabled = true, bool newOrderEnabled = true,
        bool smtp = true, bool outbox = true, bool customerEmails = false, IReadOnlyList<string>? recipients = null) =>
        fixture.CreateOrderEmailHost(new(transport, OrderNotificationsEnabled: customerEmails, SmtpEnabled: smtp, OutboxEnabled: outbox,
            StaffNotificationsEnabled: staffEnabled, StaffNewOrderEnabled: newOrderEnabled, StaffRecipients: recipients ?? [OperationsAddress]));

    private async Task<Checkout> PrepareAsync(NexoraWebApplicationFactory host, HttpClient customer, bool confirmed = false)
    {
        var staffAccount = await fixture.SeedIdentityAsync("StoreManager");
        using var staff = host.CreateApiClient();
        staff.UseBearer((await staff.LoginAsync(staffAccount)).Token);
        var first = await staff.StockedProductAsync("Staff alert product", price: 12.50m);
        var second = await staff.StockedProductAsync("Staff alert accessory", price: 5m);
        var account = ApiRequests.NewRegistration();
        var session = await customer.RegisterAsync(account);
        if (confirmed)
        {
            await using var db = fixture.OpenVerificationContext();
            Assert.Equal(1, await db.Users.Where(row => row.Id == session.UserId)
                .ExecuteUpdateAsync(update => update.SetProperty(row => row.EmailConfirmed, true), Ct));
        }
        customer.UseBearer(session.Token);
        var address = await customer.CreateAddressAsync();
        await customer.AddCartItemAsync(first.Id, quantity: 2);
        await customer.AddCartItemAsync(second.Id);
        return new Checkout(TestData.OrderRequest(await customer.PreviewAsync(address.Id)), account.Email, first.Id);
    }

    private static Task<OrderDto> PlaceAsync(HttpClient client, CreateOrderDto request) =>
        client.PostAsync<OrderDto>("/api/orders", request, HttpStatusCode.Created);

    private async Task AssertOutboxKeysAsync(int orderId, bool customerEmail, params string[] staffRecipients)
    {
        static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

        var keys = staffRecipients.Select(address => $"staff-order:{orderId}:placed:{Hash(address.ToUpperInvariant())}").ToList();
        if (customerEmail)
            keys.Add($"order:{orderId}:placed");
        await using var db = fixture.OpenVerificationContext();
        var storedHashes = await db.OutboxMessages.Select(row => row.DeduplicationKeyHash).ToListAsync(Ct);
        Assert.Equal(keys.Select(Hash).Order(), storedHashes.Select(Convert.ToHexString).Order());
    }

    private static async Task ProcessEmailsAsync(NexoraWebApplicationFactory host, int count)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var worker = scope.ServiceProvider.GetRequiredService<IEmailOutboxProcessor>();
        for (var attempt = 0; attempt < count; attempt++)
            Assert.True(await worker.ProcessNextAsync(Ct));
        Assert.False(await worker.ProcessNextAsync(Ct));
    }

    private static void AssertStaffMessage(EmailMessageDto message, OrderDto order, string customerEmail)
    {
        Assert.Equal((3, 30m), (order.Items.Sum(item => item.Quantity), order.TotalAmount));
        Assert.Equal($"New order #{order.Id}", message.Subject);
        Assert.True(message.IsHtml);
        var url = $"https://store.example.test/staff/orders/{order.Id}";
        Assert.Contains($"href=\"{url}\"", message.Body);
        Assert.Contains("Nexora", message.Body);
        var text = Assert.IsType<string>(message.PlainTextAlternative);
        Assert.Contains($"View order in staff dashboard: {url}", text);
        Assert.Contains($"Order number: #{order.Id}", text);
        Assert.Contains("Item count: 3", text);
        Assert.Contains("Total: 30.00 GEL", text);
        Assert.Contains("Order status: Pending", text);
        Assert.Contains("Payment method: Cash on delivery", text);
        Assert.Contains("Payment status: Pending", text);
        foreach (var privateValue in new[] { customerEmail, order.ShippingAddress.RecipientName, order.ShippingAddress.AddressLine, order.ShippingAddress.PhoneNumber })
        {
            Assert.DoesNotContain(privateValue, message.Body);
            Assert.DoesNotContain(privateValue, text);
        }
    }

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        await using var db = fixture.OpenVerificationContext();
        await db.OutboxMessages.ExecuteDeleteAsync();
    }

    private sealed record Checkout(CreateOrderDto Request, string CustomerEmail, int ProductId);
}
