using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Common;
using ECommerce.Application.DTOs.Orders;
using ECommerce.Application.Mappings;
using ECommerce.Application.Services;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using ECommerce_API.Controllers;
using ECommerce_API.Middlewares;
using Mapster;
using MapsterMapper;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

var fixture = new CheckoutFixture();
var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { Args = [] });
builder.WebHost.UseKestrel().UseUrls("http://127.0.0.1:0");
builder.Logging.ClearProviders();
builder.Services.AddAuthentication("Fixture")
    .AddScheme<AuthenticationSchemeOptions, FixtureAuthentication>("Fixture", _ => { });
builder.Services.AddAuthorization();
builder.Services.AddControllers().AddApplicationPart(typeof(OrdersController).Assembly);
builder.Services.AddSingleton<IOrderService>(fixture.Service);

await using var host = builder.Build();
host.UseMiddleware<ErrorHandlingMiddleware>();
host.UseRouting();
host.UseAuthentication();
host.UseAuthorization();
host.MapControllers();
await host.StartAsync();
using var client = new HttpClient { BaseAddress = new Uri(host.Urls.Single()) };

foreach (var (label, json) in new[]
{
    ("missing total", """{"addressId":3,"paymentMethod":1,"idempotencyKey":"27f166c1-a624-46dc-aa3b-c24f26ebaba9","confirmationToken":"fixture-confirmation"}"""),
    ("null total", """{"addressId":3,"paymentMethod":1,"expectedTotalAmount":null,"idempotencyKey":"27f166c1-a624-46dc-aa3b-c24f26ebaba9","confirmationToken":"fixture-confirmation"}"""),
    ("negative total", """{"addressId":3,"paymentMethod":1,"expectedTotalAmount":-0.01,"idempotencyKey":"27f166c1-a624-46dc-aa3b-c24f26ebaba9","confirmationToken":"fixture-confirmation"}""")
})
{
    using var response = await client.PostAsync("/api/orders", new StringContent(json, Encoding.UTF8, "application/json"));
    Require(response.StatusCode == HttpStatusCode.BadRequest, label + " returns HTTP 400");
    using var problem = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
    Require(problem.RootElement.GetProperty("errors").TryGetProperty("ExpectedTotalAmount", out _), label + " reports the request field");
}
Require(fixture.Transactions.Started == 0, "invalid input never opened a checkout transaction");
fixture.VerifyUntouched();

// At 50% off, 19.99 rounds to a 10.00 discount. A quantity of two totals 19.98.
fixture.Discounts.Amount = 50m;
var preview = await Preview();
using (var response = await Place(19.99m))
{
    Require(response.StatusCode == HttpStatusCode.Conflict, "a one-cent price mismatch returns HTTP 409");
    using var problem = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
    Require(problem.RootElement.GetProperty("Message").GetString()?.Contains("total has changed") == true,
        "the existing exception middleware returns the price conflict");
}
Require(fixture.Transactions.Started == 1 && fixture.Transactions.Committed == 0, "price comparison ran inside the transaction");
fixture.VerifyUntouched();

fixture.Product.Stock = 1;
using (var response = await Place(19.98m))
{
    Require(response.StatusCode == HttpStatusCode.Conflict, "insufficient stock still conflicts");
}
fixture.VerifyUntouched(1);
fixture.Product.Stock = 7;

using (var response = await Place(19.98m))
{
    Require(response.StatusCode == HttpStatusCode.Created, "the exact rounded total is accepted");
    var order = await ReadOrder(response);
    Require(order is { TotalAmount: 19.98m, Subtotal: 39.98m, DiscountAmount: 20m, ShippingCost: 0m, TaxAmount: 0m },
        "the response uses authoritative order totals");
    Require(order.PaymentStatus == PaymentStatus.Pending && order.PaymentMethod == PaymentMethod.CashOnDelivery,
        "cash on delivery remains pending");
    Require(order.ShippingAddress.AddressLine == "Fixture address" && order.Items.Single().UnitPrice == 19.99m,
        "item prices and shipping address are captured in the snapshot");
    Require(fixture.Cart.Items.Count == 0 && fixture.CartLines.Deletions == 1 && fixture.Product.Stock == 5 &&
        fixture.Inventory.Changes == 1 && fixture.Orders.Created.Count == 1 && fixture.Transactions.Committed == 1,
        "successful checkout performs the original writes");
}

fixture.RefillCart();
fixture.Discounts.Amount = 100m;
preview = await Preview();
using (var response = await Place(0m))
{
    Require(response.StatusCode == HttpStatusCode.Created, "a fully discounted order accepts an explicit zero total");
    var order = await ReadOrder(response);
    Require(order.TotalAmount == 0m && order.Items.Single().FinalTotalPrice == 0m &&
        fixture.Cart.Items.Count == 0 && fixture.Product.Stock == 3 && fixture.Transactions.Committed == 2,
        "zero-value checkout follows the same transaction");
}

await host.StopAsync();
Console.WriteLine("Checkout verification passed: missing, null and negative totals, price mismatch, stock conflict, rounded positive total, and zero total.");

Task<HttpResponseMessage> Place(decimal expected) => client.PostAsJsonAsync("/api/orders",
    new CreateOrderDto
    {
        AddressId = 3, ExpectedTotalAmount = expected, ConfirmationToken = preview.ConfirmationToken,
        IdempotencyKey = Guid.NewGuid().ToString("D")
    });

async Task<CheckoutPreviewDto> Preview()
{
    using var response = await client.PostAsJsonAsync("/api/orders/checkout-preview", new CheckoutPreviewRequest { AddressId = 3 });
    response.EnsureSuccessStatusCode();
    return await response.Content.ReadFromJsonAsync<CheckoutPreviewDto>()
        ?? throw new InvalidOperationException("Checkout preview was empty.");
}

static async Task<OrderDto> ReadOrder(HttpResponseMessage response) =>
    await response.Content.ReadFromJsonAsync<OrderDto>() ?? throw new InvalidOperationException("Order response was empty.");

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

sealed class CheckoutFixture
{
    public Product Product { get; } = new() { Id = 7, Name = "Fixture product", Stock = 7, Price = 19.99m, Status = ProductStatus.Active };
    public Cart Cart { get; } = new() { Id = 2, UserId = 1 };
    public OrderRepository Orders { get; } = new();
    public FixtureRepository<CartItem> CartLines { get; } = new();
    public DiscountRepository Discounts { get; } = new();
    public TransactionFixture Transactions { get; } = new();
    public InventoryRepository Inventory { get; }
    public OrderService Service { get; }

    public CheckoutFixture()
    {
        RefillCart();
        Inventory = new InventoryRepository(Product);
        var config = new TypeAdapterConfig();
        new MappingConfig().Register(config);
        Service = new OrderService(Orders, new CartRepository(Cart), new AddressRepository(), Inventory,
            CartLines, Transactions, new Mapper(config), new PricingService(Discounts), new FixtureConfirmation());
    }

    public void RefillCart() => Cart.Items.Add(new CartItem { Id = 9, ProductId = Product.Id, Product = Product, Quantity = 2 });

    public void VerifyUntouched(int stock = 7)
    {
        if (Orders.Created.Count != 0 || Transactions.Saves != 0 || Inventory.Changes != 0 ||
            CartLines.Deletions != 0 || Product.Stock != stock || Cart.Items is not { Count: 1 } ||
            Cart.Items.Single().Quantity != 2 || Cart.UpdatedAt != null)
            throw new InvalidOperationException("Rejected checkout touched order, inventory or cart state.");
    }
}

class FixtureRepository<T> : IGenericRepository<T> where T : class
{
    public int Deletions { get; private set; }
    public Task<T?> GetByIdAsync(int id) => throw new NotSupportedException();
    public Task<IReadOnlyList<T>> GetAllAsync() => throw new NotSupportedException();
    public virtual Task AddAsync(T entity) => throw new NotSupportedException();
    public void Update(T entity) => throw new NotSupportedException();
    public void Delete(T entity) => Deletions++;
    public Task<bool> ExistsAsync(int id) => throw new NotSupportedException();
}

sealed class OrderRepository : FixtureRepository<Order>, IOrderRepository
{
    public List<Order> Created { get; } = [];
    public Task<Order?> GetByCheckoutKeyAsync(int userId, Guid key) =>
        Task.FromResult(Created.SingleOrDefault(row => row.UserId == userId && row.CheckoutKey == key));
    public override Task AddAsync(Order order)
    {
        Created.Add(order);
        order.Id = Created.Count;
        return Task.CompletedTask;
    }
    public Task<Order?> GetByUserAndIdAsync(int userId, int orderId) => throw new NotSupportedException();
    public Task<PagedResult<Order>> GetByUserIdAsync(int userId, int pageNumber, int pageSize) => throw new NotSupportedException();
    public Task<Order?> GetOrderDetailsAsync(int orderId) => throw new NotSupportedException();
    public Task<Order?> GetForUpdateAsync(int orderId) => throw new NotSupportedException();
    public Task<PagedResult<Order>> GetOrdersAsync(OrderQueryParameters parameters) => throw new NotSupportedException();
    public Task<bool> HasDeliveredProductAsync(int userId, int productId) => throw new NotSupportedException();
}

sealed class CartRepository(Cart cart) : FixtureRepository<Cart>, ICartRepository
{
    public Task<Cart?> GetByUserIdAsync(int userId) => Task.FromResult<Cart?>(userId == cart.UserId ? cart : null);
}

sealed class AddressRepository : FixtureRepository<Address>, IAddressRepository
{
    public Task<IReadOnlyList<Address>> GetByUserIdAsync(int userId) => throw new NotSupportedException();
    public Task<Address?> GetByUserAndIdAsync(int userId, int addressId) =>
        Task.FromResult<Address?>(userId == 1 && addressId == 3
            ? new Address { Id = 3, UserId = 1, AddressLine = "Fixture address" }
            : null);
}

sealed class DiscountRepository : FixtureRepository<Discount>, IDiscountRepository
{
    public decimal Amount { get; set; }
    public Task<IReadOnlyList<Discount>> GetAllWithTargetsAsync() => throw new NotSupportedException();
    public Task<Discount?> GetDetailsAsync(int id) => throw new NotSupportedException();
    public Task<IReadOnlyList<Discount>> GetApplicableDiscountsAsync(int[] productIds, int[] categoryIds, DateTime utcNow) =>
        Task.FromResult<IReadOnlyList<Discount>>([new Discount { Id = 1, Type = DiscountType.Percentage, Value = Amount, Name = "Fixture discount" }]);
}

sealed class InventoryRepository(Product product) : IInventoryRepository
{
    public int Changes { get; private set; }
    public Task<Product?> GetProductStockAsync(int productId) => throw new NotSupportedException();
    public Task<IReadOnlyList<StockMovement>> GetMovementsAsync(int productId) => throw new NotSupportedException();
    public Task<StockMovement> ApplyStockChangeAsync(int productId, int expectedStock, int quantityChange,
        StockMovementType type, string reason, int? performedByUserId)
    {
        if (productId != product.Id || expectedStock != product.Stock)
            throw new InvalidOperationException("Unexpected stock update.");
        product.Stock += quantityChange;
        Changes++;
        return Task.FromResult(new StockMovement());
    }
}

sealed class TransactionFixture : IUnitOfWork
{
    public int Saves { get; private set; }
    public int Started { get; private set; }
    public int Committed { get; private set; }
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(++Saves);
    public Task ExecuteCheckoutAsync(int userId, Func<Task> operation) => ExecuteInTransactionAsync(operation);
    public Task ExecuteCartMutationAsync(int userId, Func<Task> operation) => ExecuteInTransactionAsync(operation);
    public Task ExecuteWishlistMutationAsync(int userId, Func<Task> operation) => ExecuteInTransactionAsync(operation);
    public Task ExecuteOrderMutationAsync(int orderId, Func<Task> operation) => ExecuteInTransactionAsync(operation);
    public Task ExecuteInventoryMutationAsync(Func<Task> operation) => ExecuteInTransactionAsync(operation);
    public Task ExecuteAddressMutationAsync(int userId, Func<Task> operation) => ExecuteInTransactionAsync(operation);
    public Task ExecuteCategoryMutationAsync(Func<Task> operation) => ExecuteInTransactionAsync(operation);
    public Task ExecuteProductImageMutationAsync(int productId, Func<Task> operation) => ExecuteInTransactionAsync(operation);
    public async Task ExecuteInTransactionAsync(Func<Task> operation)
    {
        Started++;
        await operation();
        Committed++;
    }
}

sealed class FixtureConfirmation : ICheckoutConfirmation
{
    public (string Token, DateTimeOffset ExpiresAt) Issue(int userId, string fingerprint) =>
        (fingerprint, DateTimeOffset.UtcNow.AddMinutes(10));
    public string Validate(int userId, string token) => token;
}

sealed class FixtureAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        Claim[] claims = [new(ClaimTypes.NameIdentifier, "1"), new(ClaimTypes.Role, "Customer")];
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
    }
}
