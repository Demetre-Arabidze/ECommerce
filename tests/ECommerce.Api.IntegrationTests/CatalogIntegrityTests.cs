using System.Net;
using System.Net.Http.Json;
using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Application.DTOs.Categories;
using ECommerce.Application.DTOs.Discounts;
using ECommerce.Application.DTOs.Products;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class CatalogIntegrityTests(ApiFixture fixture)
{
    [Fact]
    public async Task Cor05_DiscountReferencedCategoryDeletionReturnsConflictAndKeepsBothRecords()
    {
        var ct = TestContext.Current.CancellationToken;
        using var admin = await fixture.SignInAsync("Admin");
        var category = await CreateCategoryAsync(admin);
        var starts = DateTimeOffset.UtcNow.AddDays(2);
        var discount = await admin.PostAsync<DiscountDto>("/api/discounts", new SaveDiscountDto
        {
            Name = "Synthetic category discount",
            Type = DiscountType.Percentage,
            Value = 10m,
            CategoryId = category.Id,
            StartDate = starts,
            EndDate = starts.AddDays(1)
        }, HttpStatusCode.Created);

        fixture.Diagnostics.Drain();
        using var response = await admin.DeleteAsync($"/api/categories/{category.Id}", ct);
        await response.ExpectErrorAsync(HttpStatusCode.Conflict, "Cannot delete a category that is referenced by discounts.");
        ReportSqlErrors();

        await using var db = fixture.OpenVerificationContext();
        Assert.True(await db.Categories.AnyAsync(row => row.Id == category.Id, ct));
        Assert.Equal(category.Id, await db.Discounts.Where(row => row.Id == discount.Id).Select(row => row.CategoryId).SingleAsync(ct));
    }

    [Fact]
    public async Task Cor05_CategoryDeletionAndDiscountCreationCannotBothCommit()
    {
        var ct = TestContext.Current.CancellationToken;
        using var admin = await fixture.SignInAsync("Admin");
        using var manager = await fixture.SignInAsync("StoreManager");
        var category = await CreateCategoryAsync(admin);
        var starts = DateTimeOffset.UtcNow.AddDays(1);
        var request = new SaveDiscountDto
        {
            Name = $"Synthetic discount {category.Id}",
            CategoryId = category.Id,
            Type = DiscountType.Percentage,
            Value = 10m,
            StartDate = starts,
            EndDate = starts.AddDays(1)
        };

        var outcome = await fixture.AtShoppingLockAsync(async token =>
        {
            var response = await admin.DeleteAsync($"/api/categories/{category.Id}", token);
            if (response.StatusCode == HttpStatusCode.Conflict)
                await response.ExpectErrorAsync(HttpStatusCode.Conflict, "Cannot delete a category that is referenced by discounts.");
            return response;
        }, async token =>
        {
            var response = await manager.PostAsJsonAsync("/api/discounts", request, token);
            if (response.StatusCode == HttpStatusCode.NotFound)
                await response.ExpectErrorAsync(HttpStatusCode.NotFound, "Category not found.");
            return response;
        });

        await using var db = fixture.OpenVerificationContext();
        var exists = await db.Categories.AnyAsync(row => row.Id == category.Id, ct);
        var discounts = await db.Discounts.AsNoTracking().Where(row => row.Name == request.Name).ToListAsync(ct);
        if (outcome.First == HttpStatusCode.NoContent)
        {
            Assert.Equal(HttpStatusCode.NotFound, outcome.Second);
            Assert.False(exists);
            Assert.Empty(discounts);
        }
        else
        {
            Assert.Equal(HttpStatusCode.Conflict, outcome.First);
            Assert.Equal(HttpStatusCode.Created, outcome.Second);
            Assert.True(exists);
            Assert.Equal(category.Id, Assert.Single(discounts).CategoryId);
        }
    }

    [Fact]
    public async Task Cor05_CategoryDeletionTranslatesDiscountForeignKeyViolationAndRollsBack()
    {
        var ct = TestContext.Current.CancellationToken;
        using var admin = await fixture.SignInAsync("Admin");
        var category = await CreateCategoryAsync(admin);
        var injected = false;
        fixture.Probes.BeforeSave = async (db, token) =>
        {
            if (!db.ChangeTracker.Entries<Category>().Any(entry =>
                    entry.Entity.Id == category.Id && entry.State == EntityState.Deleted))
                return;

            Assert.NotNull(db.Database.CurrentTransaction);
            // Insert after the application check in the same transaction to force the real SQL FK violation.
            var starts = DateTime.UtcNow.AddDays(1);
            Assert.Equal(1, await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [Discounts] ([Name], [Type], [Value], [CategoryId], [StartDate], [EndDate], [IsActive], [CreatedAt])
                VALUES ({"Synthetic FK probe"}, {(int)DiscountType.Percentage}, {10m}, {category.Id},
                    {starts}, {starts.AddDays(1)}, {true}, {starts})
                """, token));
            injected = true;
        };
        try
        {
            using var response = await admin.DeleteAsync($"/api/categories/{category.Id}", ct);
            await response.ExpectErrorAsync(HttpStatusCode.Conflict, "Cannot delete a category that is referenced by discounts.");
        }
        finally
        {
            fixture.Probes.BeforeSave = null;
        }

        Assert.True(injected);
        await using var verification = fixture.OpenVerificationContext();
        Assert.True(await verification.Categories.AnyAsync(row => row.Id == category.Id, ct));
        Assert.False(await verification.Discounts.AnyAsync(row => row.CategoryId == category.Id, ct));
    }

    [Fact]
    public async Task Cor06_SimultaneousReparentingCannotCreateACategoryCycle()
    {
        var ct = TestContext.Current.CancellationToken;
        using var admin = await fixture.SignInAsync("Admin");
        using var manager = await fixture.SignInAsync("StoreManager");
        var left = await CreateCategoryAsync(admin);
        var right = await CreateCategoryAsync(admin);

        static async Task<HttpResponseMessage> ReparentAsync(HttpClient client, CategoryDto source, int parentId,
            CancellationToken token)
        {
            var response = await client.PutAsJsonAsync($"/api/categories/{source.Id}",
                new UpdateCategoryDto { Name = source.Name, ParentId = parentId }, token);
            if (response.StatusCode == HttpStatusCode.Conflict)
                await response.ExpectErrorAsync(HttpStatusCode.Conflict, "Circular category relationships are not allowed.");
            return response;
        }

        // This probe waits for both requests before either acquires the application lock.
        var outcome = await fixture.AtShoppingLockAsync(
            token => ReparentAsync(admin, left, right.Id, token),
            token => ReparentAsync(manager, right, left.Id, token));

        // Query only these rows. A recursive API traversal would be unsafe if the cycle exists.
        await using var db = fixture.OpenVerificationContext();
        var parents = await db.Categories.AsNoTracking().Where(row => row.Id == left.Id || row.Id == right.Id)
            .ToDictionaryAsync(row => row.Id, row => row.ParentId, ct);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"Each category points to the other: {parents[left.Id] == right.Id && parents[right.Id] == left.Id}.");
        Assert.False(parents[left.Id] == right.Id && parents[right.Id] == left.Id, "The two categories formed a cycle.");
        outcome.ExpectOneAccepted(HttpStatusCode.OK, HttpStatusCode.Conflict);
        Assert.Equal(outcome.First == HttpStatusCode.OK ? (right.Id, (int?)null) : ((int?)null, left.Id),
            (parents[left.Id], parents[right.Id]));
    }

    [Fact]
    public async Task CategoryHierarchyRejectsIndirectCyclesAndAllowsValidMoves()
    {
        var ct = TestContext.Current.CancellationToken;
        using var admin = await fixture.SignInAsync("Admin");
        var root = await CreateCategoryAsync(admin);
        var branch = await CreateCategoryAsync(admin, root.Id);
        var leaf = await CreateCategoryAsync(admin, branch.Id);

        foreach (var proposedParent in new[] { root.Id, leaf.Id })
        {
            using var rejected = await admin.PutAsJsonAsync($"/api/categories/{root.Id}",
                new UpdateCategoryDto { Name = root.Name, ParentId = proposedParent }, ct);
            await rejected.ExpectErrorAsync(HttpStatusCode.Conflict, "Circular category relationships are not allowed.");
        }

        using var moved = await admin.PutAsJsonAsync($"/api/categories/{leaf.Id}",
            new UpdateCategoryDto { Name = leaf.Name, ParentId = root.Id }, ct);
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        using var detached = await admin.PutAsJsonAsync($"/api/categories/{branch.Id}",
            new UpdateCategoryDto { Name = branch.Name, ParentId = null }, ct);
        Assert.Equal(HttpStatusCode.OK, detached.StatusCode);

        await using var db = fixture.OpenVerificationContext();
        var ids = new[] { root.Id, branch.Id, leaf.Id };
        var parents = await db.Categories.AsNoTracking().Where(row => ids.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.ParentId, ct);
        Assert.Null(parents[root.Id]);
        Assert.Null(parents[branch.Id]);
        Assert.Equal(root.Id, parents[leaf.Id]);
    }

    [Fact]
    public async Task CategoryHierarchyRejectsExistingCyclesWithoutChangingRecords()
    {
        var ct = TestContext.Current.CancellationToken;
        using var admin = await fixture.SignInAsync("Admin");
        var first = await CreateCategoryAsync(admin);
        var second = await CreateCategoryAsync(admin, first.Id);
        var separate = await CreateCategoryAsync(admin);
        var proposed = $"Integration {Guid.NewGuid():N}";

        await using var db = fixture.OpenVerificationContext();
        Assert.Equal(1, await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE [Categories] SET [ParentId] = {second.Id} WHERE [Id] = {first.Id}", ct));

        const string conflict = "The selected parent is already part of a circular category hierarchy.";
        using var create = await admin.PostAsJsonAsync("/api/categories",
            new CreateCategoryDto { Name = proposed, ParentId = first.Id }, ct);
        await create.ExpectErrorAsync(HttpStatusCode.Conflict, conflict);
        using var reparent = await admin.PutAsJsonAsync($"/api/categories/{separate.Id}",
            new UpdateCategoryDto { Name = proposed, ParentId = second.Id }, ct);
        await reparent.ExpectErrorAsync(HttpStatusCode.Conflict, conflict);

        var ids = new[] { first.Id, second.Id, separate.Id };
        var saved = await db.Categories.AsNoTracking().Where(row => ids.Contains(row.Id)).ToDictionaryAsync(row => row.Id, ct);
        Assert.Equal(second.Id, saved[first.Id].ParentId);
        Assert.Equal(first.Id, saved[second.Id].ParentId);
        Assert.Equal((separate.Name, (int?)null), (saved[separate.Id].Name, saved[separate.Id].ParentId));
        Assert.False(await db.Categories.AnyAsync(row => row.Name == proposed, ct));
    }

    [Fact]
    public async Task CategoryCreationAndParentDeletionCannotBothCommit()
    {
        var ct = TestContext.Current.CancellationToken;
        using var admin = await fixture.SignInAsync("Admin");
        using var manager = await fixture.SignInAsync("StoreManager");
        var parent = await CreateCategoryAsync(admin);
        var childName = $"Integration {Guid.NewGuid():N}";

        var outcome = await fixture.AtShoppingLockAsync(async token =>
        {
            var response = await manager.PostAsJsonAsync("/api/categories",
                new CreateCategoryDto { Name = childName, ParentId = parent.Id }, token);
            if (response.StatusCode == HttpStatusCode.NotFound)
                await response.ExpectErrorAsync(HttpStatusCode.NotFound, "Parent category not found.");
            return response;
        }, async token =>
        {
            var response = await admin.DeleteAsync($"/api/categories/{parent.Id}", token);
            if (response.StatusCode == HttpStatusCode.Conflict)
                await response.ExpectErrorAsync(HttpStatusCode.Conflict, "Cannot delete a category that has subcategories.");
            return response;
        });

        await using var db = fixture.OpenVerificationContext();
        var children = await db.Categories.AsNoTracking().Where(row => row.Name == childName).ToListAsync(ct);
        var parentExists = await db.Categories.AnyAsync(row => row.Id == parent.Id, ct);
        if (outcome.First == HttpStatusCode.Created)
        {
            Assert.Equal(HttpStatusCode.Conflict, outcome.Second);
            Assert.True(parentExists);
            Assert.Equal(parent.Id, Assert.Single(children).ParentId);
        }
        else
        {
            Assert.Equal(HttpStatusCode.NotFound, outcome.First);
            Assert.Equal(HttpStatusCode.NoContent, outcome.Second);
            Assert.False(parentExists);
            Assert.Empty(children);
        }
    }

    [Fact]
    public async Task Cor06_SimultaneousPrimarySelectionLeavesExactlyOnePrimaryImage()
    {
        var ct = TestContext.Current.CancellationToken;
        using var admin = await fixture.SignInAsync("Admin");
        using var manager = await fixture.SignInAsync("StoreManager");
        var product = await admin.CreateProductAsync("Concurrent primary");
        var path = $"/api/products/{product.Id}/images";
        var original = await AddImageAsync(admin, path, "original");
        var left = await AddImageAsync(admin, path, "left");
        var right = await AddImageAsync(admin, path, "right");
        Assert.True(original.IsPrimary);
        Assert.False(left.IsPrimary);
        Assert.False(right.IsPrimary);

        var outcome = await fixture.AtShoppingLockAsync(
            token => admin.PutAsync($"{path}/{left.Id}/primary", null, token),
            token => manager.PutAsync($"{path}/{right.Id}/primary", null, token));

        await using var db = fixture.OpenVerificationContext();
        var images = await db.ProductImages.AsNoTracking().Where(row => row.ProductId == product.Id).ToListAsync(ct);
        Assert.Equal(3, images.Count);
        var primaries = images.Where(row => row.IsPrimary).ToArray();
        TestContext.Current.TestOutputHelper?.WriteLine($"Committed primary images: {primaries.Length}.");
        Assert.Contains(Assert.Single(primaries).Id, new[] { left.Id, right.Id });
        Assert.All(outcome.Codes, code => Assert.Equal(HttpStatusCode.NoContent, code));
    }

    internal static Task<CategoryDto> CreateCategoryAsync(HttpClient client, int? parentId = null) =>
        client.PostAsync<CategoryDto>("/api/categories",
            new CreateCategoryDto { Name = $"Integration {Guid.NewGuid():N}", ParentId = parentId }, HttpStatusCode.Created);

    private static Task<ProductImageDto> AddImageAsync(HttpClient client, string path, string name) =>
        client.PostAsync<ProductImageDto>(path, new AddProductImageDto { ImageUrl = $"https://example.test/{name}.png" },
            HttpStatusCode.Created);

    private void ReportSqlErrors() => TestContext.Current.TestOutputHelper?.WriteLine(
        $"Server exceptions: {string.Join("; ", fixture.Diagnostics.Drain())}");
}
