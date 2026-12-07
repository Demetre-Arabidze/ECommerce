using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.Services;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using ECommerce.Infrastructure.Data;
using ECommerce.Infrastructure.Data.Seeder;
using ECommerce.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ECommerce.Api.IntegrationTests;

public sealed partial class DemoCatalogSeederTests
{
    private const string Enrich = "--enrich-demo-catalog";
    private const string Galaxy = "Samsung Galaxy S24";

    [Fact]
    public async Task DemoEnrichmentCreatesOpeningMovementsSpecificationsAndValidPromotionsOnce()
    {
        await using var database = new LocalDbDatabase();
        await PrepareAsync(database);
        Assert.Equal(0, (await RunCommandAsync(database)).ExitCode);
        var enriched = await RunCommandAsync(database, command: Enrich);
        Assert.True(enriched.ExitCode == 0, enriched.Output);
        Assert.Contains("72 eligible products, 58 stock movements, 432 specifications, 5 discounts", enriched.Output);

        await using var db = Open(database);
        var products = await db.Products.AsNoTracking().Include(row => row.Specifications).ToListAsync(Ct);
        var movements = await db.StockMovements.AsNoTracking().ToListAsync(Ct);
        Assert.Equal(43, products.Count(row => row.Status == ProductStatus.Active && row.Stock > row.MinimumStock));
        Assert.Equal(15, products.Count(row => row.Status == ProductStatus.Active && row.Stock > 0 && row.Stock <= row.MinimumStock));
        Assert.Equal(8, products.Count(row => row.Status == ProductStatus.Active && row.Stock == 0));
        Assert.Equal(6, products.Count(row => row.Status == ProductStatus.Inactive && row.Stock == 0));
        foreach (var product in products)
        {
            Assert.Equal(6, product.Specifications.Count);
            Assert.Equal(6, product.Specifications.Select(spec => spec.Name).Distinct().Count());
            Assert.Contains(product.Specifications, spec => spec.Name == "Specification source" && spec.Value.StartsWith("Illustrative", StringComparison.Ordinal));
            if (product.Stock == 0)
            {
                Assert.DoesNotContain(movements, movement => movement.ProductId == product.Id);
                continue;
            }
            var row = Assert.Single(movements, movement => movement.ProductId == product.Id);
            Assert.Equal((0, product.Stock, product.Stock, StockMovementType.StockIn),
                (row.PreviousStock, row.NewStock, row.QuantityChange, row.Type));
            Assert.Null(row.PerformedByUserId);
        }

        var now = DateTime.UtcNow;
        var discounts = await db.Discounts.AsNoTracking().ToListAsync(Ct);
        Assert.Equal(5, discounts.Count);
        Assert.All(discounts, row => Assert.True(row.StartDate < row.EndDate));
        Assert.Single(discounts, row => row.IsActive && row.StartDate > now && row.ProductId.HasValue);
        Assert.Single(discounts, row => row.IsActive && row.EndDate < now && row.ProductId is null && row.CategoryId is null);
        Assert.Single(discounts, row => !row.IsActive && row.ProductId is null && row.CategoryId is null);
        var phone = Assert.Single(products, row => row.Name == Galaxy);
        var pricing = new PricingService(new DiscountRepository(db));
        var phonePrice = await pricing.GetPriceAsync(phone);
        Assert.Equal((1999m, 1879m, 120m), (phonePrice.OriginalPrice, phonePrice.FinalPrice, phonePrice.DiscountAmount));
        var monitor = Assert.Single(products, row => row.Name == "Dell UltraSharp U2723QE");
        Assert.Equal(1287.08m, (await pricing.GetPriceAsync(monitor)).FinalPrice);

        await AdjustStockAsync(db, phone.Id, phone.Stock, -phone.Stock);
        var removedSpec = phone.Specifications.First().Id;
        await db.ProductSpecifications.Where(row => row.Id == removedSpec).ExecuteDeleteAsync(Ct);
        var removedDiscount = discounts.Single(row => !row.IsActive).Id;
        await db.Discounts.Where(row => row.Id == removedDiscount).ExecuteDeleteAsync(Ct);
        var repeat = await RunCommandAsync(database, command: Enrich);
        Assert.Equal(0, repeat.ExitCode);
        Assert.Contains("already applied", repeat.Output);
        Assert.Equal(0, await db.Products.Where(row => row.Id == phone.Id).Select(row => row.Stock).SingleAsync(Ct));
        Assert.Equal(59, await db.StockMovements.CountAsync(Ct));
        Assert.Equal(431, await db.ProductSpecifications.CountAsync(Ct));
        var remainingDiscounts = await db.Discounts.AsNoTracking().OrderBy(row => row.Id).ToListAsync(Ct);
        Assert.Equal(discounts.Where(row => row.Id != removedDiscount).OrderBy(row => row.Id).Select(row => (row.Id, row.StartDate, row.EndDate)),
            remainingDiscounts.Select(row => (row.Id, row.StartDate, row.EndDate)));
        Assert.False(await db.OutboxMessages.AnyAsync(Ct));
    }

    [Fact]
    public async Task UnmarkedMatchesManualMovementsSpecificationsAndDiscountsArePreserved()
    {
        await using var database = new LocalDbDatabase();
        await PrepareAsync(database);
        await using var db = Open(database);
        var root = new Category { Name = "Computers & Laptops" };
        var unmarked = new Product
        {
            Name = "Apple MacBook Air 13-inch (M3)", Brand = "Apple", Description = "Existing laptop",
            Price = 100m, MinimumStock = 1, Category = new Category { Name = "Laptops", Parent = root }
        };
        db.Products.Add(unmarked);
        await db.SaveChangesAsync(Ct);
        var rejected = await RunCommandAsync(database, command: Enrich);
        Assert.Equal(3, rejected.ExitCode);
        Assert.Contains("No demo ownership", rejected.Output);
        Assert.Equal(0, (await RunCommandAsync(database)).ExitCode);
        var phone = await db.Products.AsNoTracking().SingleAsync(row => row.Name == Galaxy, Ct);
        await AdjustStockAsync(db, phone.Id, 0, 7);
        await AdjustStockAsync(db, phone.Id, 7, -7);
        var manualSpec = new ProductSpecification { ProductId = phone.Id, Name = " brand ", Value = "User-managed value" };
        var monitorCategory = await db.Categories.SingleAsync(row => row.Name == "Monitors", Ct);
        var existingPromo = new Discount
        {
            Name = "Demo - Galaxy S24 launch offer", Type = DiscountType.FixedAmount, Value = 1m, ProductId = phone.Id,
            StartDate = DateTime.UtcNow.AddDays(-30), EndDate = DateTime.UtcNow.AddDays(-29)
        };
        db.ProductSpecifications.Add(manualSpec);
        db.Discounts.Add(existingPromo);
        db.Products.Add(new Product { Name = "Private monitor", Category = monitorCategory, Price = 100m });
        await db.SaveChangesAsync(Ct);

        var report = await RunCommandAsync(database, command: Enrich);
        Assert.True(report.ExitCode == 3, report.Output);
        Assert.Contains("No", rejected.Output);
        Assert.Contains("existing stock", report.Output);
        Assert.Contains("existing discount name was preserved", report.Output);
        Assert.Contains("unowned or contains unverified products", report.Output);
        Assert.False(await db.ProductSpecifications.AnyAsync(row => row.ProductId == unmarked.Id, Ct));
        Assert.False(await db.StockMovements.AnyAsync(row => row.ProductId == unmarked.Id, Ct));
        Assert.Equal(2, await db.StockMovements.CountAsync(row => row.ProductId == phone.Id, Ct));
        Assert.Equal(0, await db.Products.Where(row => row.Id == phone.Id).Select(row => row.Stock).SingleAsync(Ct));
        Assert.Equal(6, await db.ProductSpecifications.CountAsync(row => row.ProductId == phone.Id, Ct));
        Assert.Equal("User-managed value", await db.ProductSpecifications.Where(row => row.Id == manualSpec.Id).Select(row => row.Value).SingleAsync(Ct));
        var savedPromo = await db.Discounts.AsNoTracking().SingleAsync(row => row.Name == existingPromo.Name, Ct);
        Assert.Equal((existingPromo.Id, existingPromo.Value, existingPromo.StartDate, existingPromo.EndDate),
            (savedPromo.Id, savedPromo.Value, savedPromo.StartDate, savedPromo.EndDate));
        Assert.False(await db.Discounts.AnyAsync(row => row.CategoryId == monitorCategory.Id, Ct));
        Assert.False(await db.OutboxMessages.AnyAsync(Ct));
    }

    [Fact]
    public async Task FailedEnrichmentRollsBackMovementsSpecificationsDiscountsAndAllowsRetry()
    {
        await using var database = new LocalDbDatabase();
        await PrepareAsync(database);
        Assert.Equal(0, (await RunCommandAsync(database)).ExitCode);
        var wroteEnrichment = false;
        var probes = new DatabaseProbes
        {
            AfterSave = async (context, ct) =>
            {
                if (!context.ChangeTracker.Entries<Discount>().Any())
                    return;
                Assert.NotNull(context.Database.CurrentTransaction);
                Assert.Equal(58, await context.StockMovements.CountAsync(ct));
                Assert.Equal(432, await context.ProductSpecifications.CountAsync(ct));
                Assert.Equal(5, await context.Discounts.CountAsync(ct));
                wroteEnrichment = true;
                throw new InvalidOperationException("Synthetic failure after writing demo enrichment.");
            }
        };
        await using (var failing = Open(database, probes))
        {
            var enricher = new DemoCatalogEnricher(failing, new UnitOfWork(failing, NullLogger<UnitOfWork>.Instance), TimeProvider.System);
            await Assert.ThrowsAsync<InvalidOperationException>(() => enricher.EnrichAsync());
        }

        Assert.True(wroteEnrichment);
        await using var db = Open(database);
        Assert.Equal(72, await db.Products.CountAsync(row => row.Stock == 0, Ct));
        Assert.False(await db.StockMovements.AnyAsync(Ct));
        Assert.False(await db.ProductSpecifications.AnyAsync(Ct));
        Assert.False(await db.Discounts.AnyAsync(Ct));
        var retry = await RunCommandAsync(database, command: Enrich);
        Assert.True(retry.ExitCode == 0, retry.Output);
        Assert.Contains("58 stock movements, 432 specifications, 5 discounts", retry.Output);
    }

    private static Task AdjustStockAsync(ApplicationDbContext db, int productId, int expected, int change)
    {
        var unit = new UnitOfWork(db, NullLogger<UnitOfWork>.Instance);
        var inventory = new InventoryRepository(db, new SilentNotifications());
        return unit.ExecuteInventoryMutationAsync(() => inventory.ApplyStockChangeAsync(productId, expected, change,
            StockMovementType.Adjustment, "Synthetic stock adjustment.", null));
    }

    private sealed class SilentNotifications : IStaffStockNotificationService
    {
        public Task<bool> TryStageAsync(StockMovement movement) => Task.FromResult(false);
    }
}
