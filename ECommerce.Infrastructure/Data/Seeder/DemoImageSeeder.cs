using ECommerce.Domain.Entities;
using ECommerce.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Infrastructure.Data.Seeder;

public sealed class DemoImageSeeder(ApplicationDbContext db, UnitOfWork unitOfWork)
{
    private const string StateProperty = "NexoraDemoImagesV1";

    public async Task<DemoImageSeedResult> SeedAsync(DemoImageManifest images)
    {
        var galleriesCreated = 0;
        var productImagesCreated = 0;
        var categoryImagesCreated = 0;
        var previouslyHandled = 0;
        var preserved = 0;
        var unmatched = new List<string>();
        if (images.ReadyProducts + images.ReadyCategories == 0)
            return new(0, 0, 0, 0, 0, unmatched);

        await unitOfWork.ExecuteCategoryMutationAsync(async () =>
        {
            var ownership = await DemoCatalogManifest.ReadAsync(db);
            if (ownership is null)
            {
                unmatched.Add("The target has no demo catalog ownership manifest.");
                return;
            }

            var storedState = await DemoCatalogMetadata.ReadAsync<ImageSeedState>(db, StateProperty);
            var state = storedState ?? new ImageSeedState([], []);
            var handledBefore = state.Products.Count + state.Categories.Count;
            if (images.ReadyCategories > 0)
            {
                var ownedIds = ownership.Categories.ToArray();
                var categories = (await db.Categories.Where(row => ownedIds.Contains(row.Id)).Include(row => row.Parent).ToListAsync())
                    .ToLookup(CategoryIdentity, StringComparer.Ordinal);
                foreach (var (key, url) in images.Categories)
                {
                    var matches = categories[key].ToArray();
                    if (matches.Length != 1)
                    {
                        unmatched.Add(key);
                        continue;
                    }

                    var category = matches[0];
                    if (!state.Categories.Add(category.Id))
                        previouslyHandled++;
                    else if (category.ImageUrl is not null)
                        preserved++;
                    else
                    {
                        category.ImageUrl = url;
                        categoryImagesCreated++;
                    }
                }
            }

            if (images.ReadyProducts > 0)
            {
                var ownedIds = ownership.Products.Keys.ToArray();
                var products = (await db.Products.AsNoTracking().Where(row => ownedIds.Contains(row.Id))
                    .Include(row => row.Category).ThenInclude(row => row.Parent).ToListAsync())
                    .ToLookup(row => row.Name, StringComparer.Ordinal);
                var galleries = new List<(int ProductId, string[] Urls)>();
                foreach (var (key, family, department, item) in DemoImageManifest.ProductIdentities())
                {
                    if (!images.Products.TryGetValue(key, out var urls))
                        continue;

                    var matches = products[item.Name].Where(row => ownership.Products[row.Id] == row.CreatedAt.Ticks &&
                        row.Brand == item.Brand && CategoryIdentity(row.Category) == $"{family}/{department}").ToArray();
                    if (matches.Length == 1)
                        galleries.Add((matches[0].Id, urls));
                    else
                        unmatched.Add(key);
                }

                foreach (var (productId, urls) in galleries.OrderBy(gallery => gallery.ProductId))
                {
                    if (!state.Products.Add(productId))
                    {
                        previouslyHandled++;
                        continue;
                    }

                    await unitOfWork.LockProductImagesForDemoAsync(productId);
                    if (await db.ProductImages.AnyAsync(row => row.ProductId == productId))
                    {
                        preserved++;
                        continue;
                    }

                    db.ProductImages.AddRange(urls.Select((url, index) => new ProductImage
                    {
                        ProductId = productId, ImageUrl = url, IsPrimary = index == 0, DisplayOrder = index
                    }));
                    galleriesCreated++;
                    productImagesCreated += urls.Length;
                }
            }

            if (productImagesCreated + categoryImagesCreated > 0)
                await unitOfWork.SaveChangesAsync();
            if (state.Products.Count + state.Categories.Count != handledBefore)
                await DemoCatalogMetadata.WriteAsync(db, StateProperty, state, update: storedState is not null);
        });

        return new(galleriesCreated, productImagesCreated, categoryImagesCreated, previouslyHandled, preserved, unmatched);
    }

    private static string? CategoryIdentity(Category category) => category.ParentId is null ? category.Name
        : category.Parent is { ParentId: null } parent ? $"{parent.Name}/{category.Name}" : null;

    private sealed record ImageSeedState(HashSet<int> Products, HashSet<int> Categories);
}

public sealed record DemoImageSeedResult(int GalleriesCreated, int ProductImagesCreated, int CategoryImagesCreated,
    int PreviouslyHandled, int Preserved, IReadOnlyList<string> Unmatched);
