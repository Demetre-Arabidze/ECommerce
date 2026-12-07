using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Domain.Entities;
using ECommerce.Infrastructure.Data.Seeder;
using ECommerce.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ECommerce.Api.IntegrationTests;

public sealed partial class DemoCatalogSeederTests
{
    private const string ImageCommand = "--seed-demo-images";
    private const string Apple = "Computers & Laptops/Laptops/Apple MacBook Air 13-inch (M3)";
    private const string Lenovo = "Computers & Laptops/Laptops/Lenovo ThinkPad X1 Carbon Gen 12";
    private const string Dell = "Computers & Laptops/Monitors/Dell UltraSharp U2723QE";
    private const string Laptops = "Computers & Laptops/Laptops";
    private const string Monitors = "Computers & Laptops/Monitors";
    private const string ImageRoot = "http://localhost:4200/demo-images/";

    [Fact]
    public async Task CheckedInManifestHasAnEntryForEveryCatalogIdentity()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "ECommerce.slnx")))
            directory = directory.Parent ?? throw new InvalidOperationException("Could not locate the repository.");
        var path = Path.Combine(directory.FullName, "docs", "demo-image-manifest.json");
        var manifest = await DemoImageManifest.ReadAsync(path, Path.Combine(directory.FullName, "ECommerce.Client", "public", "demo-images"));
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(path, Ct));
        Assert.Equal(72, manifest.TotalProducts);
        Assert.Equal(30, manifest.TotalCategories);
        Assert.Equal(manifest.TotalProducts, json.RootElement.GetProperty("products").EnumerateObject().Count());
        Assert.Equal(manifest.TotalCategories, json.RootElement.GetProperty("categories").EnumerateObject().Count());
    }

    [Theory]
    [InlineData("https://example.test/product.png")]
    [InlineData("../product.png")]
    [InlineData("folder/../product.png")]
    [InlineData("folder\\product.png")]
    [InlineData("product.svg")]
    [InlineData("product.png?v=1")]
    public async Task ImageManifestRejectsExternalTraversalAndUnsupportedPaths(string path)
    {
        using var files = new DemoImageFiles();
        files.Write(new() { [Apple] = [path] }, []);
        await Assert.ThrowsAsync<InvalidDataException>(files.ReadAsync);
    }

    [Fact]
    public async Task ImageManifestRejectsUnknownKeysDuplicatePathsAndLongUrls()
    {
        using var files = new DemoImageFiles();
        files.Write(new() { ["Unrecognized demo product"] = [] }, []);
        await Assert.ThrowsAsync<InvalidDataException>(files.ReadAsync);
        files.Write(new() { [Apple] = ["front.png", "FRONT.PNG"] }, []);
        await Assert.ThrowsAsync<InvalidDataException>(files.ReadAsync);
        var tooLong = new string('a', 501) + ".png";
        files.Write(new() { [Apple] = [tooLong] }, []);
        await Assert.ThrowsAsync<ValidationException>(files.ReadAsync);
        files.Write([], new() { [Laptops] = tooLong });
        await Assert.ThrowsAsync<ValidationException>(files.ReadAsync);
    }

    [Fact]
    public async Task ImageCommandSeedsOrderedGalleryAndCategoryThenRespectsDeletionsAndNewMappings()
    {
        await using var database = new LocalDbDatabase();
        await PrepareAsync(database);
        Assert.Equal(0, (await RunCommandAsync(database)).ExitCode);
        using var files = new DemoImageFiles();
        files.Add("front.png", "side.png", "rear.png", "laptops.png", "early.png");
        files.Write(new() { [Apple] = ["front.png", "side.png", "rear.png"], [Lenovo] = ["early.png", "late.png"] },
            new() { [Laptops] = "laptops.png" });

        var first = await RunCommandAsync(database, command: ImageCommand, workingDirectory: files.Root);
        Assert.True(first.ExitCode == 0, first.Output);
        Assert.Contains("Ready image mappings: 1/72 products, 1/30 categories.", first.Output);
        Assert.Contains("Missing asset:", first.Output);
        Assert.Contains("late.png", first.Output);
        Assert.Contains("1 product galleries, 3 product images, 1 category images", first.Output);

        await using var db = Open(database);
        var apple = await db.Products.AsNoTracking().Include(row => row.Images).SingleAsync(row => row.Name.StartsWith("Apple MacBook Air"), Ct);
        var lenovo = await db.Products.AsNoTracking().SingleAsync(row => row.Name.StartsWith("Lenovo ThinkPad X1"), Ct);
        Assert.Equal(new[] { (0, true, ImageRoot + "front.png"), (1, false, ImageRoot + "side.png"), (2, false, ImageRoot + "rear.png") },
            apple.Images.OrderBy(row => row.DisplayOrder).Select(row => (row.DisplayOrder, row.IsPrimary, row.ImageUrl)));
        Assert.Equal(ImageRoot + "laptops.png", await db.Categories.Where(row => row.Name == "Laptops").Select(row => row.ImageUrl).SingleAsync(Ct));
        Assert.False(await db.ProductImages.AnyAsync(row => row.ProductId == lenovo.Id, Ct));

        var repeat = await RunCommandAsync(database, command: ImageCommand, workingDirectory: files.Root);
        Assert.Equal(0, repeat.ExitCode);
        Assert.Contains("2 previously handled", repeat.Output);
        Assert.Equal(apple.Images.Select(row => row.Id).Order(),
            await db.ProductImages.Where(row => row.ProductId == apple.Id).OrderBy(row => row.Id).Select(row => row.Id).ToListAsync(Ct));

        await db.ProductImages.Where(row => row.ProductId == apple.Id).ExecuteDeleteAsync(Ct);
        await db.Categories.Where(row => row.Name == "Laptops").ExecuteUpdateAsync(update => update.SetProperty(row => row.ImageUrl, (string?)null), Ct);
        files.Add("late.png");
        var afterDelete = await RunCommandAsync(database, command: ImageCommand, workingDirectory: files.Root);
        Assert.True(afterDelete.ExitCode == 0, afterDelete.Output);
        Assert.Contains("1 product galleries, 2 product images, 0 category images", afterDelete.Output);
        Assert.False(await db.ProductImages.AnyAsync(row => row.ProductId == apple.Id, Ct));
        Assert.Equal(2, await db.ProductImages.CountAsync(row => row.ProductId == lenovo.Id, Ct));
        Assert.Equal(1, await db.ProductImages.CountAsync(row => row.ProductId == lenovo.Id && row.IsPrimary, Ct));
        Assert.Null(await db.Categories.Where(row => row.Name == "Laptops").Select(row => row.ImageUrl).SingleAsync(Ct));
    }

    [Fact]
    public async Task MatchingUnownedRowsAndExistingManualImagesArePreserved()
    {
        await using var database = new LocalDbDatabase();
        await PrepareAsync(database);
        await using var db = Open(database);
        var laptops = new Category { Name = "Laptops", Parent = new Category { Name = "Computers & Laptops" } };
        var unowned = new Product { Name = "Apple MacBook Air 13-inch (M3)", Brand = "Apple", Price = 100m, Category = laptops };
        db.Products.Add(unowned);
        await db.SaveChangesAsync(Ct);
        Assert.Equal(0, (await RunCommandAsync(database)).ExitCode);

        var dell = await db.Products.SingleAsync(row => row.Name == "Dell UltraSharp U2723QE", Ct);
        var monitors = await db.Categories.SingleAsync(row => row.Name == "Monitors", Ct);
        monitors.ImageUrl = "https://example.test/manual-category.png";
        var manual = new ProductImage { ProductId = dell.Id, ImageUrl = "https://example.test/manual-product.png", IsPrimary = true, DisplayOrder = 9 };
        db.ProductImages.Add(manual);
        await db.SaveChangesAsync(Ct);

        using var files = new DemoImageFiles();
        files.Add("asset.png");
        files.Write(new() { [Apple] = ["asset.png"], [Dell] = ["asset.png"] }, new() { [Laptops] = "asset.png", [Monitors] = "asset.png" });
        await using (var seeding = Open(database))
        {
            var result = await new DemoImageSeeder(seeding, new UnitOfWork(seeding, NullLogger<UnitOfWork>.Instance)).SeedAsync(await files.ReadAsync());
            Assert.Equal(2, result.Preserved);
            Assert.Equal(new[] { Apple, Laptops }.Order(), result.Unmatched.Order());
            Assert.Equal(0, result.ProductImagesCreated + result.CategoryImagesCreated);
        }

        var retained = await db.ProductImages.AsNoTracking().SingleAsync(Ct);
        Assert.Equal((manual.Id, manual.ImageUrl, true, 9), (retained.Id, retained.ImageUrl, retained.IsPrimary, retained.DisplayOrder));
        Assert.Equal(monitors.ImageUrl, await db.Categories.Where(row => row.Id == monitors.Id).Select(row => row.ImageUrl).SingleAsync(Ct));
        Assert.Null(await db.Categories.Where(row => row.Id == laptops.Id).Select(row => row.ImageUrl).SingleAsync(Ct));

        await db.ProductImages.Where(row => row.Id == manual.Id).ExecuteDeleteAsync(Ct);
        await db.Categories.Where(row => row.Id == monitors.Id).ExecuteUpdateAsync(update => update.SetProperty(row => row.ImageUrl, (string?)null), Ct);
        await using var repeat = Open(database);
        var repeated = await new DemoImageSeeder(repeat, new UnitOfWork(repeat, NullLogger<UnitOfWork>.Instance)).SeedAsync(await files.ReadAsync());
        Assert.Equal(2, repeated.PreviouslyHandled);
        Assert.False(await repeat.ProductImages.AnyAsync(Ct));
        Assert.Null(await repeat.Categories.Where(row => row.Id == monitors.Id).Select(row => row.ImageUrl).SingleAsync(Ct));
    }

    [Fact]
    public async Task FailedImageSeedRollsBackGalleryAndCategoryAndAllowsRetry()
    {
        await using var database = new LocalDbDatabase();
        await PrepareAsync(database);
        Assert.Equal(0, (await RunCommandAsync(database)).ExitCode);
        using var files = new DemoImageFiles();
        files.Add("first.png", "second.png", "category.png");
        files.Write(new() { [Apple] = ["first.png", "second.png"] }, new() { [Laptops] = "category.png" });
        var manifest = await files.ReadAsync();
        var wroteImages = false;
        var probes = new DatabaseProbes
        {
            AfterSave = async (context, ct) =>
            {
                Assert.NotNull(context.Database.CurrentTransaction);
                Assert.Equal(2, await context.ProductImages.CountAsync(ct));
                Assert.Equal(ImageRoot + "category.png", await context.Categories.Where(row => row.Name == "Laptops").Select(row => row.ImageUrl).SingleAsync(ct));
                wroteImages = true;
                throw new InvalidOperationException("Synthetic image seed failure after writes.");
            }
        };
        await using (var failing = Open(database, probes))
        {
            var seeder = new DemoImageSeeder(failing, new UnitOfWork(failing, NullLogger<UnitOfWork>.Instance));
            await Assert.ThrowsAsync<InvalidOperationException>(() => seeder.SeedAsync(manifest));
        }

        Assert.True(wroteImages);
        await using var db = Open(database);
        Assert.False(await db.ProductImages.AnyAsync(Ct));
        Assert.False(await db.Categories.AnyAsync(row => row.ImageUrl != null, Ct));
        var retried = await new DemoImageSeeder(db, new UnitOfWork(db, NullLogger<UnitOfWork>.Instance)).SeedAsync(manifest);
        Assert.Equal((2, 1), (retried.ProductImagesCreated, retried.CategoryImagesCreated));
    }

    private sealed class DemoImageFiles : IDisposable
    {
        private const string PixelPng = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMB/axWwO8AAAAASUVORK5CYII=";
        private readonly string _root = Directory.CreateTempSubdirectory("NexoraDemoImages_").FullName;
        private string Assets => Path.Combine(_root, "ECommerce.Client", "public", "demo-images");
        private string Manifest => Path.Combine(_root, "docs", "demo-image-manifest.json");
        public string Root => _root;

        public DemoImageFiles()
        {
            Directory.CreateDirectory(Assets);
            Directory.CreateDirectory(Path.GetDirectoryName(Manifest)!);
        }

        public void Add(params string[] names)
        {
            foreach (var name in names)
                File.WriteAllBytes(Path.Combine(Assets, name), Convert.FromBase64String(PixelPng));
        }

        public void Write(Dictionary<string, string[]> products, Dictionary<string, string?> categories) =>
            File.WriteAllText(Manifest, JsonSerializer.Serialize(new { products, categories }));

        public Task<DemoImageManifest> ReadAsync() => DemoImageManifest.ReadAsync(Manifest, Assets);

        public void Dispose()
        {
            File.Delete(Manifest);
            Directory.Delete(Path.GetDirectoryName(Manifest)!);
            foreach (var asset in Directory.EnumerateFiles(Assets))
                File.Delete(asset);
            Directory.Delete(Assets);
            Directory.Delete(Path.Combine(_root, "ECommerce.Client", "public"));
            Directory.Delete(Path.Combine(_root, "ECommerce.Client"));
            Directory.Delete(_root);
        }
    }
}
