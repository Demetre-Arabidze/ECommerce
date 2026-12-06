using System.Net;
using System.Net.Http.Json;
using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Application.DTOs.Products;
using ECommerce.Domain.Entities;
using ECommerce.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class ProductImageIntegrityTests(ApiFixture fixture)
{
    [Fact]
    public async Task ConcurrentFirstImagesBothPersistWithOnlyOnePrimary()
    {
        var ct = TestContext.Current.CancellationToken;
        using var admin = await fixture.SignInAsync("Admin");
        using var manager = await fixture.SignInAsync("StoreManager");
        var product = await admin.CreateProductAsync("Concurrent first images");
        var path = $"/api/products/{product.Id}/images";
        var left = Image("first-left", 4);
        var right = Image("first-right", 1);

        var outcome = await fixture.AtShoppingLockAsync(
            token => admin.PostAsJsonAsync(path, left, token),
            token => manager.PostAsJsonAsync(path, right, token));

        Assert.All(outcome.Codes, code => Assert.Equal(HttpStatusCode.Created, code));
        await using var db = fixture.OpenVerificationContext();
        var images = await db.ProductImages.AsNoTracking().Where(row => row.ProductId == product.Id)
            .OrderBy(row => row.DisplayOrder).ToListAsync(ct);
        Assert.Equal(new[] { (right.ImageUrl, 1), (left.ImageUrl, 4) },
            images.Select(row => (row.ImageUrl, row.DisplayOrder)));
        Assert.Single(images, row => row.IsPrimary);
    }

    [Fact]
    public async Task DeletingPrimaryWhileSelectingAnotherPrimaryPreservesBothChanges()
    {
        var ct = TestContext.Current.CancellationToken;
        using var admin = await fixture.SignInAsync("Admin");
        using var manager = await fixture.SignInAsync("StoreManager");
        var product = await admin.CreateProductAsync("Delete and select primary");
        var path = $"/api/products/{product.Id}/images";
        var original = await AddAsync(admin, path, "original", 8);
        var fallback = await AddAsync(admin, path, "fallback", 0);
        var selected = await AddAsync(admin, path, "selected", 2);

        var outcome = await fixture.AtShoppingLockAsync(
            token => manager.DeleteAsync($"{path}/{original.Id}", token),
            token => admin.PutAsync($"{path}/{selected.Id}/primary", null, token));

        Assert.All(outcome.Codes, code => Assert.Equal(HttpStatusCode.NoContent, code));
        await using var db = fixture.OpenVerificationContext();
        var images = db.ProductImages.AsNoTracking().Where(row => row.ProductId == product.Id);
        var saved = await images.OrderBy(row => row.DisplayOrder).ToListAsync(ct);
        Assert.Equal(new[] { fallback.Id, selected.Id }, saved.Select(row => row.Id));
        Assert.Equal(selected.Id, Assert.Single(saved, row => row.IsPrimary).Id);

        using var deleted = await admin.DeleteAsync($"{path}/{selected.Id}", ct);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        var replacement = Assert.Single(await images.ToListAsync(ct));
        Assert.Equal(fallback.Id, replacement.Id);
        Assert.True(replacement.IsPrimary);

        using var last = await admin.DeleteAsync($"{path}/{fallback.Id}", ct);
        Assert.Equal(HttpStatusCode.NoContent, last.StatusCode);
        Assert.False(await images.AnyAsync(ct));
    }

    [Fact]
    public async Task SqlServerRejectsAnotherPrimaryAndAllowsMultipleNonPrimaryImages()
    {
        var ct = TestContext.Current.CancellationToken;
        using var admin = await fixture.SignInAsync("Admin");
        var product = await admin.CreateProductAsync("Primary uniqueness index");
        var path = $"/api/products/{product.Id}/images";
        var original = await AddAsync(admin, path, "original", 0);
        var candidate = await AddAsync(admin, path, "candidate", 1);
        await AddAsync(admin, path, "another", 2);

        await using var db = fixture.OpenVerificationContext();
        var error = await Assert.ThrowsAsync<SqlException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE [ProductImages] SET [IsPrimary] = 1 WHERE [Id] = {candidate.Id}", ct));
        Assert.Equal(2601, error.Number);
        Assert.Contains("UX_ProductImages_PrimaryPerProduct", error.Message);
        var images = await db.ProductImages.AsNoTracking().Where(row => row.ProductId == product.Id).ToListAsync(ct);
        Assert.Equal(3, images.Count);
        Assert.Equal(original.Id, Assert.Single(images, row => row.IsPrimary).Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailingToPromoteReplacementRollsBackPrimaryTransition(bool deletePrimary)
    {
        var ct = TestContext.Current.CancellationToken;
        using var admin = await fixture.SignInAsync("Admin");
        var product = await admin.CreateProductAsync("Primary rollback");
        var path = $"/api/products/{product.Id}/images";
        var original = await AddAsync(admin, path, "original", 0);
        var replacement = await AddAsync(admin, path, "replacement", 1);

        var observedIntermediateWrite = false;
        fixture.Probes.BeforeSave = async (db, token) =>
        {
            if (!db.ChangeTracker.Entries<ProductImage>().Any(entry =>
                    entry.Entity.Id == replacement.Id && entry.Property(row => row.IsPrimary).IsModified
                    && entry.Entity.IsPrimary))
                return;

            Assert.NotNull(db.Database.CurrentTransaction);
            var saved = await db.ProductImages.AsNoTracking().Where(row => row.ProductId == product.Id).ToListAsync(token);
            Assert.DoesNotContain(saved, row => row.IsPrimary);
            Assert.Equal(!deletePrimary, saved.Any(row => row.Id == original.Id));
            Assert.Contains(saved, row => row.Id == replacement.Id);
            observedIntermediateWrite = true;
            throw new InvalidOperationException("Controlled failure before primary promotion.");
        };
        try
        {
            using var response = deletePrimary
                ? await admin.DeleteAsync($"{path}/{original.Id}", ct)
                : await admin.PutAsync($"{path}/{replacement.Id}/primary", null, ct);
            await response.ExpectErrorAsync(HttpStatusCode.InternalServerError, "An unexpected error occurred.");
        }
        finally
        {
            fixture.Probes.BeforeSave = null;
        }

        Assert.True(observedIntermediateWrite);
        await using var verification = fixture.OpenVerificationContext();
        var images = await verification.ProductImages.AsNoTracking().Where(row => row.ProductId == product.Id)
            .OrderBy(row => row.Id).ToListAsync(ct);
        Assert.Equal(new[] { original.Id, replacement.Id }, images.Select(row => row.Id));
        Assert.Equal(original.Id, Assert.Single(images, row => row.IsPrimary).Id);
    }

    [Fact]
    public async Task MigrationRejectsLegacyDuplicatePrimariesWithoutChangingImageRecords()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = new LocalDbDatabase();
        await database.InitializeAsync();
        await using var db = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(database.ConnectionString).Options);
        await db.Database.MigrateAsync("20261206005215_AddCheckoutIdempotency", ct);

        var product = new Product
        {
            Name = "Legacy duplicate primaries",
            Category = new Category { Name = "Synthetic category" },
            Images =
            [
                new ProductImage { ImageUrl = Image("legacy-first", 0).ImageUrl, IsPrimary = true },
                new ProductImage { ImageUrl = Image("legacy-second", 1).ImageUrl, DisplayOrder = 1, IsPrimary = true }
            ]
        };
        db.Products.Add(product);
        await db.SaveChangesAsync(ct);

        var appliedBefore = (await db.Database.GetAppliedMigrationsAsync(ct)).ToArray();
        var pendingBefore = (await db.Database.GetPendingMigrationsAsync(ct)).ToArray();
        Assert.Equal(9, appliedBefore.Length);
        Assert.NotEmpty(pendingBefore);
        Assert.Equal("20261206135515_AddUniquePrimaryProductImageIndex", pendingBefore[0]);

        var error = await Assert.ThrowsAsync<SqlException>(() => db.Database.MigrateAsync(ct));
        Assert.Equal(51001, error.Number);
        Assert.Equal(appliedBefore, (await db.Database.GetAppliedMigrationsAsync(ct)).ToArray());
        Assert.Equal(pendingBefore, (await db.Database.GetPendingMigrationsAsync(ct)).ToArray());

        var images = await db.ProductImages.AsNoTracking().Where(row => row.ProductId == product.Id)
            .OrderBy(row => row.Id).ToListAsync(ct);
        Assert.Equal(product.Images.OrderBy(row => row.Id).Select(row => (row.Id, row.ImageUrl, row.DisplayOrder, row.IsPrimary)),
            images.Select(row => (row.Id, row.ImageUrl, row.DisplayOrder, row.IsPrimary)));
    }

    private static AddProductImageDto Image(string name, int order) =>
        new() { ImageUrl = $"https://example.test/{name}.png", DisplayOrder = order };

    private static Task<ProductImageDto> AddAsync(HttpClient client, string path, string name, int order) =>
        client.PostAsync<ProductImageDto>(path, Image(name, order), HttpStatusCode.Created);
}
