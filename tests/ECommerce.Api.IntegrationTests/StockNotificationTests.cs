using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Email;
using ECommerce.Application.DTOs.Inventory;
using ECommerce.Application.DTOs.Orders;
using ECommerce.Application.DTOs.Products;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ECommerce.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class StockNotificationTests(ApiFixture fixture) : IAsyncLifetime
{
    private const string Operations = "inventory@example.test";
    private const string Dispatch = "dispatch@example.test";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task LowStockAlertsOnlyOnDownwardCrossingsAndCanRecurAfterRecovery()
    {
        var transport = new FakeEmailService();
        await using var host = CreateHost(transport);
        using var staff = await SignInStaffAsync(host);
        var product = await staff.StockedProductAsync("Threshold boundaries", stock: 7, minimumStock: 3);

        await AdjustAsync(staff, product.Id, 4);
        await AssertEventsAsync();
        var atMinimum = await ChangeAsync(staff, product.Id, "stock-out", 1);
        await ChangeAsync(staff, product.Id, "stock-out", 1);
        await AdjustAsync(staff, product.Id, 1);
        await ChangeAsync(staff, product.Id, "stock-in", 2);
        await ChangeAsync(staff, product.Id, "stock-out", 1);
        await AssertEventsAsync((atMinimum.Id, "low-stock", Operations));

        await ChangeAsync(staff, product.Id, "stock-in", 4);
        var belowMinimum = await AdjustAsync(staff, product.Id, 2);
        var depleted = await ChangeAsync(staff, product.Id, "stock-out", 2);
        await ChangeAsync(staff, product.Id, "stock-in", 1);
        var depletedAgain = await ChangeAsync(staff, product.Id, "stock-out", 1);

        await AssertEventsAsync((atMinimum.Id, "low-stock", Operations), (belowMinimum.Id, "low-stock", Operations),
            (depleted.Id, "out-of-stock", Operations), (depletedAgain.Id, "out-of-stock", Operations));
        await ProcessAsync(host, 4);
        var first = Assert.Single(transport.Messages, message => message.PlainTextAlternative!.Contains("Previous stock: 4", StringComparison.Ordinal));
        AssertMessage(first, product, Operations, "Low stock", 4, 3, 3);
        Assert.Equal(2, transport.Messages.Count(message => message.Subject.StartsWith("Out of stock", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public async Task DirectDepletionSendsOnlyOutOfStockToEachDistinctRecipient(int minimumStock)
    {
        var transport = new FakeEmailService();
        await using var host = CreateHost(transport, recipients: [$" {Operations} ", Dispatch, "Inventory@EXAMPLE.TEST"]);
        using var staff = await SignInStaffAsync(host);
        var product = await staff.StockedProductAsync("Depletion <fixture>", stock: 5, minimumStock: minimumStock);
        await AdjustAsync(staff, product.Id, 4);
        await AssertEventsAsync();

        var depleted = await AdjustAsync(staff, product.Id, 0);

        await AssertEventsAsync((depleted.Id, "out-of-stock", Operations), (depleted.Id, "out-of-stock", Dispatch));
        await ProcessAsync(host, 2);
        Assert.Equal(new[] { Operations, Dispatch }.Order(), transport.Messages.Select(message => message.RecipientAddress).Order());
        foreach (var email in transport.Messages)
        {
            AssertMessage(email, product, email.RecipientAddress, "Out of stock", 4, 0, minimumStock);
            Assert.Contains("Depletion &lt;fixture&gt;", email.Body);
        }
    }

    [Fact]
    public async Task CreationThresholdChangesAndInactiveProductMovementsDoNotSendAlerts()
    {
        var transport = new FakeEmailService();
        await using var host = CreateHost(transport);
        using var staff = await SignInStaffAsync(host);
        var product = await staff.CreateProductAsync("Inactive threshold", minimumStock: 1);
        await AssertEventsAsync();
        await ChangeAsync(staff, product.Id, "stock-in", 5);
        using (var updated = await staff.PutAsJsonAsync($"/api/products/{product.Id}", new UpdateProductDto
        {
            Name = product.Name, Description = product.Description, Brand = product.Brand, CategoryId = product.CategoryId,
            Price = product.Price, MinimumStock = 5, Status = ProductStatus.Active
        }, Ct))
            Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        await AssertEventsAsync();

        await staff.DeactivateProductAsync(product);
        await AdjustAsync(staff, product.Id, 8);
        var low = await AdjustAsync(staff, product.Id, 1);
        var depleted = await AdjustAsync(staff, product.Id, 0);

        Assert.Equal((8, 1, 0), (low.PreviousStock, low.NewStock, depleted.NewStock));
        await AssertEventsAsync();
        await ProcessAsync(host, 0);
    }

    [Theory]
    [InlineData(false, true, true, true, true)]
    [InlineData(true, false, false, true, true)]
    [InlineData(true, true, true, false, true)]
    [InlineData(true, true, true, true, false)]
    [InlineData(true, true, false, true, true)]
    [InlineData(true, false, true, true, true)]
    public async Task IndependentSwitchesGateEachAlertWithoutBlockingStockWrites(bool staffEnabled, bool low, bool depleted, bool smtp, bool outbox)
    {
        var transport = new FakeEmailService();
        await using var host = CreateHost(transport, staffEnabled, low, depleted, smtp, outbox);
        using var staff = await SignInStaffAsync(host);
        var product = await staff.StockedProductAsync("Switch policy", stock: 5, minimumStock: 3);
        var lowMovement = await AdjustAsync(staff, product.Id, 3);
        var depletedMovement = await AdjustAsync(staff, product.Id, 0);
        await ChangeAsync(staff, product.Id, "stock-in", 6);
        var directDepletion = await AdjustAsync(staff, product.Id, 0);

        var events = new List<(int, string, string)>();
        if (staffEnabled && smtp && outbox)
        {
            if (low)
                events.Add((lowMovement.Id, "low-stock", Operations));
            if (depleted)
            {
                events.Add((depletedMovement.Id, "out-of-stock", Operations));
                events.Add((directDepletion.Id, "out-of-stock", Operations));
            }
        }

        Assert.Equal(0, directDepletion.NewStock);
        await AssertEventsAsync(events.ToArray());
    }

    [Fact]
    public async Task CheckoutReplayAddsNoAlertAndCancellationCanRearmTheThreshold()
    {
        var transport = new FakeEmailService();
        await using var host = CreateHost(transport);
        using var staff = await SignInStaffAsync(host);
        var product = await staff.StockedProductAsync("Checkout alert", stock: 4, minimumStock: 2);
        using var customer = await RegisterCustomerAsync(host);
        var request = await PrepareCheckoutAsync(customer, product.Id);
        var order = await customer.PostAsync<OrderDto>("/api/orders", request, HttpStatusCode.Created);
        Assert.Equal(order.Id, (await customer.PostAsync<OrderDto>("/api/orders", request, HttpStatusCode.Created)).Id);
        var first = Assert.Single(await MovementsAsync(product.Id, StockMovementType.OrderPlaced));
        await AssertEventsAsync((first.Id, "low-stock", Operations));
        using (var cancelled = await customer.PutAsync($"/api/orders/my/{order.Id}/cancel", null, Ct))
            Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        var restored = Assert.Single(await MovementsAsync(product.Id, StockMovementType.OrderCancelled));
        Assert.Equal((2, 4), (restored.PreviousStock, restored.NewStock));
        await AssertEventsAsync((first.Id, "low-stock", Operations));

        await customer.PostAsync<OrderDto>("/api/orders", await PrepareCheckoutAsync(customer, product.Id), HttpStatusCode.Created);
        var second = Assert.Single(await MovementsAsync(product.Id, StockMovementType.OrderPlaced), row => row.Id != first.Id);
        await AssertEventsAsync((first.Id, "low-stock", Operations), (second.Id, "low-stock", Operations));
    }

    [Fact]
    public async Task ConcurrentStockWritesQueueOneAlertForTheCommittedCrossing()
    {
        var transport = new FakeEmailService();
        await using var host = CreateHost(transport);
        using var staff = await SignInStaffAsync(host);
        var product = await staff.StockedProductAsync("Concurrent stock alert", stock: 4, minimumStock: 3);
        var path = $"/api/inventory/{product.Id}/stock-out";
        var change = new StockChangeDto { Quantity = 1, Reason = "Synthetic concurrent reduction" };

        var responses = await fixture.AtStockWriteAsync(token => staff.PostAsJsonAsync(path, change, token),
            token => staff.PostAsJsonAsync(path, change, token));

        responses.ExpectOneAccepted(HttpStatusCode.OK, HttpStatusCode.Conflict);
        var movement = Assert.Single(await MovementsAsync(product.Id, StockMovementType.StockOut));
        Assert.Equal((4, 3), (movement.PreviousStock, movement.NewStock));
        await AssertEventsAsync((movement.Id, "low-stock", Operations));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailureAfterOutboxWritesRollsBackStockMovementAndNotification(bool checkout)
    {
        var transport = new FakeEmailService();
        await using var host = CreateHost(transport);
        using var staff = await SignInStaffAsync(host);
        var product = await staff.StockedProductAsync("Stock alert rollback", stock: 4, minimumStock: 3);
        using var customer = await RegisterCustomerAsync(host);
        var request = checkout ? await PrepareCheckoutAsync(customer, product.Id) : null;
        var written = false;
        fixture.Probes.AfterSave = async (db, ct) =>
        {
            var alert = db.ChangeTracker.Entries<OutboxMessage>().SingleOrDefault();
            if (alert is null)
                return;

            Assert.NotNull(db.Database.CurrentTransaction);
            Assert.True(await db.OutboxMessages.AnyAsync(row => row.Id == alert.Entity.Id, ct));
            Assert.True(await db.StockMovements.AnyAsync(row => row.ProductId == product.Id && row.PreviousStock == 4 && row.NewStock == 2, ct));
            written = true;
            throw new InvalidOperationException("Synthetic failure after writing the stock alert.");
        };

        try
        {
            using var failed = checkout
                ? await customer.PostAsJsonAsync("/api/orders", request, Ct)
                : await staff.PutAsJsonAsync($"/api/inventory/{product.Id}/adjust", new StockAdjustmentDto { NewStock = 2, Reason = "Rollback test" }, Ct);
            await failed.ExpectErrorAsync(HttpStatusCode.InternalServerError, "An unexpected error occurred.");
        }
        finally
        {
            fixture.Probes.AfterSave = null;
        }

        Assert.True(written);
        await AssertEventsAsync();
        await using var verify = fixture.OpenVerificationContext();
        Assert.Equal(4, await verify.Products.Where(row => row.Id == product.Id).Select(row => row.Stock).SingleAsync(Ct));
        Assert.False(await verify.StockMovements.AnyAsync(row => row.ProductId == product.Id && row.NewStock == 2, Ct));
        if (checkout)
        {
            var key = Guid.Parse(request!.IdempotencyKey);
            Assert.False(await verify.Orders.AnyAsync(row => row.CheckoutKey == key, Ct));
            Assert.Equal(2, await verify.CartItems.Where(row => row.ProductId == product.Id).Select(row => row.Quantity).SingleAsync(Ct));
        }
        Assert.Empty(transport.Messages);
    }

    [Fact]
    public async Task DeliveryFailureLeavesTheCommittedMovementAndSchedulesRetry()
    {
        var transport = new FakeEmailService(unavailable: true);
        await using var host = CreateHost(transport);
        using var staff = await SignInStaffAsync(host);
        var product = await staff.StockedProductAsync("Alert SMTP isolation", stock: 4, minimumStock: 2);
        var movement = await AdjustAsync(staff, product.Id, 2);
        Assert.Empty(transport.Messages);

        await ProcessAsync(host, 1);
        await using var verify = fixture.OpenVerificationContext();
        var row = await verify.OutboxMessages.AsNoTracking().SingleAsync(Ct);
        Assert.Equal((OutboxMessageStatus.Pending, 1, "smtp-delivery-failed"), (row.Status, row.AttemptCount, row.LastFailure));
        Assert.Equal(2, await verify.Products.Where(p => p.Id == product.Id).Select(p => p.Stock).SingleAsync(Ct));
        Assert.True(await verify.StockMovements.AnyAsync(entry => entry.Id == movement.Id && entry.NewStock == 2, Ct));
        AssertMessage(Assert.Single(transport.Messages), product, Operations, "Low stock", 4, 2, 2);
    }

    private NexoraWebApplicationFactory CreateHost(FakeEmailService transport, bool staff = true, bool low = true,
        bool depleted = true, bool smtp = true, bool outbox = true, IReadOnlyList<string>? recipients = null) =>
        fixture.CreateOrderEmailHost(new(transport, OrderNotificationsEnabled: false, SmtpEnabled: smtp, OutboxEnabled: outbox,
            StaffNotificationsEnabled: staff, StaffRecipients: recipients ?? [Operations], StaffLowStockEnabled: low, StaffOutOfStockEnabled: depleted));

    private async Task<HttpClient> SignInStaffAsync(NexoraWebApplicationFactory host)
    {
        var account = await fixture.SeedIdentityAsync("StoreManager");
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

    private static async Task<HttpClient> RegisterCustomerAsync(NexoraWebApplicationFactory host)
    {
        var client = host.CreateApiClient();
        try
        {
            client.UseBearer((await client.RegisterAsync(ApiRequests.NewRegistration())).Token);
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private static async Task<CreateOrderDto> PrepareCheckoutAsync(HttpClient customer, int productId)
    {
        var address = await customer.CreateAddressAsync();
        await customer.AddCartItemAsync(productId, quantity: 2);
        return TestData.OrderRequest(await customer.PreviewAsync(address.Id));
    }

    private static Task<StockMovementDto> ChangeAsync(HttpClient staff, int productId, string action, int quantity) =>
        staff.PostAsync<StockMovementDto>($"/api/inventory/{productId}/{action}",
            new StockChangeDto { Quantity = quantity, Reason = "Stock alert check" }, HttpStatusCode.OK);

    private static async Task<StockMovementDto> AdjustAsync(HttpClient staff, int productId, int stock)
    {
        using var response = await staff.PutAsJsonAsync($"/api/inventory/{productId}/adjust",
            new StockAdjustmentDto { NewStock = stock, Reason = "Stock alert check" }, Ct);
        return await response.ReadAsync<StockMovementDto>(HttpStatusCode.OK);
    }

    private async Task<List<StockMovement>> MovementsAsync(int productId, StockMovementType type)
    {
        await using var db = fixture.OpenVerificationContext();
        return await db.StockMovements.AsNoTracking().Where(row => row.ProductId == productId && row.Type == type).ToListAsync(Ct);
    }

    private async Task AssertEventsAsync(params (int MovementId, string EventType, string Recipient)[] events)
    {
        static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

        var expected = events.Select(entry => Hash($"staff-stock:{entry.MovementId}:{entry.EventType}:{Hash(entry.Recipient.ToUpperInvariant())}"));
        await using var db = fixture.OpenVerificationContext();
        var hashes = await db.OutboxMessages.Select(row => row.DeduplicationKeyHash).ToListAsync(Ct);
        Assert.Equal(expected.Order(), hashes.Select(Convert.ToHexString).Order());
    }

    private static async Task ProcessAsync(NexoraWebApplicationFactory host, int count)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var worker = scope.ServiceProvider.GetRequiredService<IEmailOutboxProcessor>();
        for (var index = 0; index < count; index++)
            Assert.True(await worker.ProcessNextAsync(Ct));
        Assert.False(await worker.ProcessNextAsync(Ct));
    }

    private static void AssertMessage(EmailMessageDto message, ProductDto product, string recipient, string title,
        int previous, int current, int minimum)
    {
        var url = $"https://store.example.test/staff/inventory/{product.Id}";
        Assert.Equal(recipient, message.RecipientAddress);
        Assert.Equal($"{title} for product #{product.Id}", message.Subject);
        Assert.True(message.IsHtml);
        Assert.Contains($"href=\"{url}\"", message.Body);
        var text = Assert.IsType<string>(message.PlainTextAlternative);
        Assert.Contains($"Manage inventory: {url}", text);
        Assert.Contains($"Product ID: {product.Id}", text);
        Assert.Contains($"Product name: {product.Name}", text);
        Assert.Contains($"Previous stock: {previous}", text);
        Assert.Contains($"Current stock: {current}", text);
        Assert.Contains($"Minimum stock: {minimum}", text);
    }

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        await using var db = fixture.OpenVerificationContext();
        await db.OutboxMessages.ExecuteDeleteAsync();
    }
}
