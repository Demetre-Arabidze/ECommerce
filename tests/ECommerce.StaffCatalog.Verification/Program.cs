using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Common;
using ECommerce.Application.DTOs.Products;
using ECommerce.Application.Mappings;
using ECommerce.Application.Services;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using ECommerce.Infrastructure.Data;
using ECommerce.Infrastructure.Identity;
using ECommerce.Infrastructure.Repositories;
using ECommerce_API.Controllers;
using ECommerce_API.Middlewares;
using Mapster;
using MapsterMapper;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

// Only this process uses the randomly named LocalDB catalog.
var databaseName = "NexoraStaffCatalogVerification_" + Guid.NewGuid().ToString("N");
var connection = $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Integrated Security=true;TrustServerCertificate=true;Connect Timeout=15";
var counter = new ReadCounter();
var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { Args = [] });
builder.WebHost.UseKestrel().UseUrls("http://127.0.0.1:0");
builder.Logging.ClearProviders();
builder.Services.AddAuthentication("Fixture")
    .AddScheme<AuthenticationSchemeOptions, FixtureAuthentication>("Fixture", _ => { });
builder.Services.AddAuthorization();
builder.Services.AddControllers().AddApplicationPart(typeof(ProductsController).Assembly);
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(connection).AddInterceptors(counter));
builder.Services.AddScoped(typeof(IGenericRepository<>), typeof(GenericRepository<>));
builder.Services.AddScoped<IProductRepository, ProductRepository>();
builder.Services.AddScoped<IProductReviewRepository, ProductReviewRepository>();
builder.Services.AddScoped<IDiscountRepository, DiscountRepository>();
builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
builder.Services.AddScoped<IPricingService, PricingService>();
builder.Services.AddScoped<IProductService, ProductService>();
var mapping = new TypeAdapterConfig();
new MappingConfig().Register(mapping);
builder.Services.AddSingleton<IMapper>(new Mapper(mapping));

await using var host = builder.Build();
host.UseMiddleware<ErrorHandlingMiddleware>();
host.UseRouting();
host.UseAuthentication();
host.UseAuthorization();
host.MapControllers();

await using var fixtureScope = host.Services.CreateAsyncScope();
var db = fixtureScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
var created = false;
try
{
    created = await db.Database.EnsureCreatedAsync();
    Require(created, "the isolated database is new");
    var category = new Category { Name = "Fixture audio" };
    var retired = Product("Fixture headphones", ProductStatus.Inactive, category);
    var second = Product("Fixture speaker", ProductStatus.Inactive, category);
    var active = Product("Fixture transmitter", ProductStatus.Active, category);
    retired.Images.Add(new ProductImage { ImageUrl = "https://example.test/secondary.jpg", DisplayOrder = 0 });
    retired.Images.Add(new ProductImage { ImageUrl = "https://example.test/primary.jpg", DisplayOrder = 5, IsPrimary = true });
    retired.Specifications.Add(new ProductSpecification { Name = "Input", Value = "USB-C" });
    var reviewer = new ApplicationUser { UserName = "fixture-reviewer", FirstName = "Fixture", LastName = "Reviewer" };
    var moderatorFixture = new ApplicationUser { UserName = "fixture-hidden", FirstName = "Fixture", LastName = "Hidden" };
    db.AddRange(retired, second, active, reviewer, moderatorFixture);
    await db.SaveChangesAsync();
    db.AddRange(
        new ProductReview { ProductId = retired.Id, UserId = reviewer.Id, Rating = 5, Comment = "Visible fixture" },
        new ProductReview { ProductId = retired.Id, UserId = moderatorFixture.Id, Rating = 1, Comment = "Hidden fixture", IsHidden = true },
        new Discount { ProductId = retired.Id, Name = "Fixture promotion", IsActive = true,
            Type = DiscountType.FixedAmount, Value = 20m, StartDate = DateTime.UtcNow.AddDays(-1), EndDate = DateTime.UtcNow.AddDays(1) }
    );
    await db.SaveChangesAsync();
    await host.StartAsync();
    using var client = new HttpClient { BaseAddress = new Uri(host.Urls.Single()) };
    const string products = "/api/products";
    const string staff = products + "/admin";

    foreach (var path in new[] { staff, $"{staff}/{retired.Id}", $"{staff}/{retired.Id}/images", $"{staff}/{retired.Id}/specifications" })
    {
        await Status(client, path, null, HttpStatusCode.Unauthorized);
        await Status(client, path, "Customer", HttpStatusCode.Forbidden);
    }

    foreach (var role in new[] { "Admin", "StoreManager" })
    {
        var start = counter.Value;
        var all = await Read<PagedResult<ProductDto>>(client, staff, role);
        var manyReads = counter.Value - start;
        Require(all.TotalCount == 3 && all.Items.Count(p => p.Status == ProductStatus.Inactive) == 2, "both statuses appear");
        start = counter.Value;
        var first = await Read<PagedResult<ProductDto>>(client,
            $"{staff}?status=2&search=Fixture&categoryId={category.Id}&brand=Studio&minPrice=100&maxPrice=100&inStock=true&sortBy=priceasc&pageSize=1",
            role);
        var singleRead = counter.Value - start;
        Require(singleRead == manyReads && manyReads > 0 && manyReads <= 6, "query count is bounded and does not grow with products");
        Require(first.TotalCount == 2 && first.Items.Single().Id == retired.Id && first.HasNextPage, "combined filters and stable first page work");
        var next = await Read<PagedResult<ProductDto>>(client, $"{staff}?status=2&sortBy=priceasc&pageNumber=2&pageSize=1", role);
        Require(next.Items.Single().Id == second.Id && next.HasPreviousPage && !next.HasNextPage, "stable second page");
        var detail = await Read<ProductDto>(client, $"{staff}/{retired.Id}", role);
        foreach (var item in new[] { first.Items.Single(), detail })
        {
            Require(item.Pricing.FinalPrice == 80m && item.Price == 100m && item.ReviewCount == 1 && item.AverageRating == 5m &&
                item.PrimaryImageUrl == "https://example.test/primary.jpg", "pricing, published ratings and primary image match");
        }
        var images = await Read<List<ProductImageDto>>(client, $"{staff}/{retired.Id}/images", role);
        Require(images.Count == 2 && images[0].IsPrimary && images[0].DisplayOrder == 5, "inactive image reads preserve primary ordering");
        var specs = await Read<List<ProductSpecificationDto>>(client, $"{staff}/{retired.Id}/specifications", role);
        Require(specs.Single().Value == "USB-C", "inactive specifications are readable");
        await Status(client, $"{staff}/{int.MaxValue}", role, HttpStatusCode.NotFound);
        await Status(client, $"{staff}?status=3", role, HttpStatusCode.BadRequest);
        await Status(client, $"{staff}?pageSize=101", role, HttpStatusCode.BadRequest);
    }

    var publicPage = await Read<PagedResult<ProductDto>>(client, products + "?status=2");
    Require(publicPage.Items.Single().Id == active.Id, "public filters cannot include inactive products");
    foreach (var suffix in new[] { "", "/images", "/specifications" })
        await Status(client, $"{products}/{retired.Id}{suffix}", null, HttpStatusCode.NotFound);

    using (var update = Request(HttpMethod.Put, $"{products}/{retired.Id}", "StoreManager"))
    {
        update.Content = JsonContent.Create(new UpdateProductDto {
            Name = retired.Name, Description = "", Brand = retired.Brand, Price = retired.Price,
            CategoryId = category.Id, MinimumStock = 2, Status = ProductStatus.Active,
        });
        using var response = await client.SendAsync(update);
        Require(response.StatusCode == HttpStatusCode.OK, "StoreManager can reactivate");
        var changed = await response.Content.ReadFromJsonAsync<ProductDto>();
        Require(changed is { Status: ProductStatus.Active, Stock: 3, MinimumStock: 2 },
            "status and threshold changes leave existing inventory quantities intact");
    }
    foreach (var suffix in new[] { "", "/images", "/specifications" })
        await Status(client, $"{products}/{retired.Id}{suffix}", null, HttpStatusCode.OK);

    foreach (var (role, code) in new[] { ("StoreManager", HttpStatusCode.Forbidden), ("Admin", HttpStatusCode.NoContent) })
    {
        using var delete = Request(HttpMethod.Delete, $"{products}/{retired.Id}", role);
        using var response = await client.SendAsync(delete);
        Require(response.StatusCode == code, "product DELETE remains Admin-only");
    }
    var softDeleted = await Read<ProductDto>(client, $"{staff}/{retired.Id}", "Admin");
    Require(softDeleted.Status == ProductStatus.Inactive && softDeleted.Stock == 3, "soft deletion preserves product and stock");
    await Status(client, $"{products}/{retired.Id}", null, HttpStatusCode.NotFound);
    await host.StopAsync();
    Console.WriteLine("Staff catalog verification passed: SQL filters, stable paging, bounded query count, enrichment, authorization, visibility, reactivation and soft deletion.");
}
finally
{
    if (created) await db.Database.EnsureDeletedAsync();
}

static Product Product(string name, ProductStatus status, Category category) => new()
{
    Name = name, Description = "", Price = 100m, Stock = 3, Brand = "Studio", Category = category, Status = status,
};

static HttpRequestMessage Request(HttpMethod method, string path, string? role)
{
    var request = new HttpRequestMessage(method, path);
    if (role is not null) request.Headers.Add("X-Fixture-Role", role);
    return request;
}

static async Task<T> Read<T>(HttpClient client, string path, string? role = null)
{
    using var request = Request(HttpMethod.Get, path, role);
    using var response = await client.SendAsync(request);
    Require(response.StatusCode == HttpStatusCode.OK, $"GET {path} returned {(int)response.StatusCode}");
    return await response.Content.ReadFromJsonAsync<T>() ?? throw new InvalidOperationException("Missing response body.");
}

static async Task Status(HttpClient client, string path, string? role, HttpStatusCode expected)
{
    using var request = Request(HttpMethod.Get, path, role);
    using var response = await client.SendAsync(request);
    Require(response.StatusCode == expected, $"GET {path}: expected {(int)expected}, got {(int)response.StatusCode}");
}

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

sealed class ReadCounter : DbCommandInterceptor
{
    private int _value;
    public int Value => Volatile.Read(ref _value);

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
        CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _value);
        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }
}

sealed class FixtureAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("X-Fixture-Role", out var role)) return Task.FromResult(AuthenticateResult.NoResult());
        Claim[] claims = [new(ClaimTypes.NameIdentifier, "1"), new(ClaimTypes.Role, role.ToString())];
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
    }
}
