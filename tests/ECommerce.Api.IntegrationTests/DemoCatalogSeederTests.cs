using System.Diagnostics;
using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using ECommerce.Infrastructure.Data;
using ECommerce.Infrastructure.Data.Seeder;
using ECommerce.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;

namespace ECommerce.Api.IntegrationTests;

public sealed partial class DemoCatalogSeederTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ExplicitCommandRejectsAnUnmigratedCatalog()
    {
        await using var database = new LocalDbDatabase();
        await database.InitializeAsync();

        var result = await RunCommandAsync(database);

        Assert.Equal(2, result.ExitCode);
        Assert.Contains("must have the complete migration history before seeding", result.Output);
        await using var db = Open(database);
        Assert.Empty(await db.Database.GetAppliedMigrationsAsync(Ct));
        Assert.Null(await db.Database.SqlQueryRaw<string>("""
            SELECT CONVERT(nvarchar(128), [name]) AS [Value] FROM sys.extended_properties
            WHERE class = 0 AND name = N'NexoraDemoCatalogV1'
            """).SingleOrDefaultAsync(Ct));
    }

    [Fact]
    public async Task ExplicitCommandVerifiesTargetAndSeedsOnlyTheCatalogThenSkipsOnRepeat()
    {
        await using var database = new LocalDbDatabase();
        await PrepareAsync(database);
        var production = await RunCommandAsync(database, environment: "Production");
        var mismatch = await RunCommandAsync(database, confirm: false);
        Assert.Equal(2, production.ExitCode);
        Assert.Equal(2, mismatch.ExitCode);

        await using var db = Open(database);
        Assert.False(await db.Categories.AnyAsync(Ct));
        var first = await RunCommandAsync(database);
        Assert.True(first.ExitCode == 0, first.Output);
        Assert.Contains("Categories: 30 created, 0 skipped, 0 conflicts.", first.Output);
        Assert.Contains("Products: 72 created, 0 skipped, 0 conflicts.", first.Output);
        var categories = await db.Categories.AsNoTracking().ToListAsync(Ct);
        var products = await db.Products.AsNoTracking().ToListAsync(Ct);
        Assert.Equal(30, categories.Count);
        var expected = new Dictionary<string, string[]>
        {
            ["Computers & Laptops"] = ["Laptops", "Desktop PCs", "Monitors"],
            ["Smartphones & Tablets"] = ["Smartphones", "Tablets", "Smartwatches"],
            ["Computer Components"] = ["Processors", "Graphics Cards", "Motherboards", "RAM", "Storage", "Power Supplies"],
            ["Gaming"] = ["Gaming Consoles", "Controllers", "Gaming Accessories"],
            ["Peripherals & Accessories"] = ["Keyboards", "Mice", "Headphones", "Speakers", "Webcams", "Chargers"],
            ["TV & Home Entertainment"] = ["Televisions", "Soundbars", "Projectors"]
        };
        var parents = categories.Where(row => row.ParentId is null).ToArray();
        Assert.Equal(expected.Keys.Order(), parents.Select(row => row.Name).Order());
        foreach (var parent in parents)
        {
            var children = categories.Where(row => row.ParentId == parent.Id).ToArray();
            Assert.Equal(expected[parent.Name].Order(), children.Select(row => row.Name).Order());
            Assert.All(children, child => Assert.Equal(3, products.Count(product => product.CategoryId == child.Id)));
        }
        Assert.Equal(72, products.Count);
        Assert.Equal(66, products.Count(row => row.Status == ProductStatus.Active));
        Assert.Equal(6, products.Count(row => row.Status == ProductStatus.Inactive));
        Assert.All(products, row =>
        {
            Assert.Equal(0, row.Stock);
            Assert.True(row.MinimumStock > 0);
            Assert.True(row.Price > 0);
            Assert.False(string.IsNullOrWhiteSpace(row.Brand));
            Assert.False(string.IsNullOrWhiteSpace(row.Description));
        });

        var repeat = await RunCommandAsync(database);
        Assert.True(repeat.ExitCode == 0, repeat.Output);
        Assert.Contains("Categories: 0 created, 30 skipped, 0 conflicts.", repeat.Output);
        Assert.Contains("Products: 0 created, 72 skipped, 0 conflicts.", repeat.Output);
        Assert.Equal(categories.Select(row => row.Id).Order(), await db.Categories.Select(row => row.Id).OrderBy(id => id).ToListAsync(Ct));
        Assert.Equal(products.Select(row => row.Id).Order(), await db.Products.Select(row => row.Id).OrderBy(id => id).ToListAsync(Ct));
        Assert.False(await db.Users.AnyAsync(Ct));
        Assert.False(await db.Roles.AnyAsync(Ct));
        Assert.False(await db.OutboxMessages.AnyAsync(Ct));
        Assert.False(await db.StockMovements.AnyAsync(Ct));
        Assert.False(await db.ProductImages.AnyAsync(Ct));
        Assert.False(await db.ProductSpecifications.AnyAsync(Ct));
        Assert.False(await db.Discounts.AnyAsync(Ct));
    }

    [Fact]
    public async Task ExistingRecordsArePreservedAndAmbiguousOrWrongBranchMatchesAreReported()
    {
        await using var database = new LocalDbDatabase();
        await PrepareAsync(database);
        await using var db = Open(database);
        var computers = new Category { Name = "Computers & Laptops", Description = "Existing category description" };
        var laptops = new Category { Name = "  laptops  ", Parent = computers };
        var legacy = new Category { Name = "Existing catalog" };
        var monitor = new Category { Name = "Monitors", Parent = legacy };
        db.Categories.AddRange(laptops, monitor, new Category { Name = "Gaming" }, new Category { Name = " GAMING " });
        var edited = new Product
        {
            Name = "Apple MacBook Air 13-inch (M3)", Brand = "APPLE", Category = laptops,
            Description = "Edited before the run", Price = 2900m, MinimumStock = 9, Stock = 7, Status = ProductStatus.Inactive
        };
        var wrongBrand = new Product { Name = "Lenovo ThinkPad X1 Carbon Gen 12", Brand = "Other", Category = laptops, Price = 12m };
        db.Products.AddRange(edited, wrongBrand);
        await db.SaveChangesAsync(Ct);

        var seeded = await RunCommandAsync(database);
        Assert.True(seeded.ExitCode == 3, seeded.Output);
        Assert.Contains("Categories: 23 created, 2 skipped, 5 conflicts.", seeded.Output);
        Assert.Contains("Products: 58 created, 1 skipped, 13 conflicts.", seeded.Output);
        Assert.Contains("Computers & Laptops / Monitors: multiple matches or a match in another branch.", seeded.Output);
        Assert.Contains("Gaming: multiple matches or a match in another branch.", seeded.Output);
        Assert.Contains("Lenovo ThinkPad X1 Carbon Gen 12: multiple matches or a different category or brand.", seeded.Output);
        var existing = await db.Products.AsNoTracking().SingleAsync(row => row.Name == edited.Name, Ct);
        Assert.Equal((edited.Id, "Edited before the run", 2900m, 9, 7, ProductStatus.Inactive),
            (existing.Id, existing.Description, existing.Price, existing.MinimumStock, existing.Stock, existing.Status));
        Assert.Equal(wrongBrand.Id, (await db.Products.AsNoTracking().SingleAsync(row => row.Name == wrongBrand.Name, Ct)).Id);
        Assert.Equal(legacy.Id, (await db.Categories.AsNoTracking().SingleAsync(row => row.Name == "Monitors", Ct)).ParentId);
        Assert.Equal(computers.Description, (await db.Categories.AsNoTracking().SingleAsync(row => row.Id == computers.Id, Ct)).Description);
        Assert.False(await db.Categories.AnyAsync(row => row.Name == "Gaming Consoles", Ct));
    }

    [Fact]
    public async Task FailureAfterProductWritesRollsBackBothCategoriesAndProducts()
    {
        await using var database = new LocalDbDatabase();
        await PrepareAsync(database);
        var sawWrites = false;
        var probes = new DatabaseProbes
        {
            AfterSave = async (context, ct) =>
            {
                if (!context.ChangeTracker.Entries<Product>().Any())
                    return;
                Assert.NotNull(context.Database.CurrentTransaction);
                Assert.Equal(30, await context.Categories.CountAsync(ct));
                Assert.Equal(72, await context.Products.CountAsync(ct));
                sawWrites = true;
                throw new InvalidOperationException("Synthetic failure after writing the catalog.");
            }
        };
        await using (var failing = Open(database, probes))
        {
            var seeder = new DemoCatalogSeeder(failing, new UnitOfWork(failing, NullLogger<UnitOfWork>.Instance));
            await Assert.ThrowsAsync<InvalidOperationException>(() => seeder.SeedAsync());
        }

        Assert.True(sawWrites);
        await using var db = Open(database);
        Assert.False(await db.Products.AnyAsync(Ct));
        Assert.False(await db.Categories.AnyAsync(Ct));
        Assert.False(await db.OutboxMessages.AnyAsync(Ct));
        Assert.False(await db.StockMovements.AnyAsync(Ct));
    }

    private static ApplicationDbContext Open(LocalDbDatabase database, params IInterceptor[] interceptors) =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(database.ConnectionString)
            .AddInterceptors(interceptors).Options);

    private static async Task PrepareAsync(LocalDbDatabase database)
    {
        await database.InitializeAsync();
        await using var db = Open(database);
        await db.Database.MigrateAsync(Ct);
        var applied = await db.Database.GetAppliedMigrationsAsync(Ct);
        Assert.Equal(db.Database.GetMigrations(), applied);
        await database.VerifyOwnershipAsync();
    }

    private static async Task<(int ExitCode, string Output)> RunCommandAsync(LocalDbDatabase database,
        string environment = "Development", bool confirm = true, string command = "--seed-demo-catalog", string? workingDirectory = null)
    {
        await database.VerifyOwnershipAsync();
        var server = $@"(localdb)\{database.InstanceName}";
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = workingDirectory ?? Directory.GetCurrentDirectory()
        };
        start.Environment["DOTNET_ENVIRONMENT"] = environment;
        start.Environment["ASPNETCORE_ENVIRONMENT"] = environment;
        var confirmation = confirm ? $"{server}/{database.DatabaseName}" : "different-target";
        foreach (var arg in new[] { typeof(Program).Assembly.Location, command, "--environment", "Development",
            "--server", server, "--database", database.DatabaseName, "--confirm", confirmation })
        {
            start.ArgumentList.Add(arg);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start the seeding command.");
        var stdout = process.StandardOutput.ReadToEndAsync(Ct);
        var stderr = process.StandardError.ReadToEndAsync(Ct);
        await process.WaitForExitAsync(Ct);
        return (process.ExitCode, (await stdout) + (await stderr));
    }
}
