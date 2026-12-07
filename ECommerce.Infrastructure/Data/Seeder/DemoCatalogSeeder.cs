using System.ComponentModel.DataAnnotations;
using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.DTOs.Categories;
using ECommerce.Application.DTOs.Products;
using ECommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Infrastructure.Data.Seeder;

public sealed class DemoCatalogSeeder(ApplicationDbContext db, IUnitOfWork unitOfWork)
{
    public async Task<DemoCatalogSeedResult> SeedAsync()
    {
        var categoriesCreated = 0;
        var categoriesSkipped = 0;
        var productsCreated = 0;
        var productsSkipped = 0;
        var categoryConflicts = new List<string>();
        var productConflicts = new List<string>();
        var roots = new Dictionary<string, Category?>();
        var leaves = new Dictionary<string, Category?>();
        var newCategories = new List<Category>();
        var newProducts = new List<Product>();

        await unitOfWork.ExecuteCategoryMutationAsync(async () =>
        {
            var categories = (await db.Categories.AsNoTracking().ToListAsync())
                .ToLookup(row => row.Name.Trim(), StringComparer.OrdinalIgnoreCase);
            var products = (await db.Products.AsNoTracking().Select(row => new { row.Name, row.Brand, row.CategoryId }).ToListAsync())
                .ToLookup(row => row.Name.Trim(), StringComparer.OrdinalIgnoreCase);

            Category? MatchOrAddCategory(string name, int? parentId, string path)
            {
                var matches = categories[name].ToArray();
                if (matches.Length == 1 && matches[0].ParentId == parentId)
                {
                    categoriesSkipped++;
                    return matches[0];
                }
                if (matches.Length > 0)
                {
                    categoryConflicts.Add($"{path}: multiple matches or a match in another branch.");
                    return null;
                }

                var request = new CreateCategoryDto { Name = name.Trim(), ParentId = parentId };
                Validate(request);
                var category = new Category { Name = request.Name, ParentId = request.ParentId };
                db.Categories.Add(category);
                newCategories.Add(category);
                categoriesCreated++;
                return category;
            }

            foreach (var family in DemoCatalogData.Families)
                roots.Add(family.Name, MatchOrAddCategory(family.Name, null, family.Name));
            if (categoriesCreated > 0)
                await unitOfWork.SaveChangesAsync();

            var rootsCreated = categoriesCreated;
            foreach (var family in DemoCatalogData.Families)
            {
                foreach (var department in family.Departments)
                {
                    var path = $"{family.Name} / {department.Name}";
                    var parent = roots[family.Name];
                    if (parent is null)
                        categoryConflicts.Add($"{path}: parent category is unresolved.");
                    leaves.Add(department.Name, parent is null ? null : MatchOrAddCategory(department.Name, parent.Id, path));
                }
            }
            if (categoriesCreated > rootsCreated)
                await unitOfWork.SaveChangesAsync();

            foreach (var department in DemoCatalogData.Families.SelectMany(family => family.Departments))
            {
                var category = leaves[department.Name];
                foreach (var item in department.Items)
                {
                    if (category is null)
                    {
                        productConflicts.Add($"{item.Name}: category is unresolved.");
                        continue;
                    }

                    var matches = products[item.Name].ToArray();
                    if (matches.Length == 1 && matches[0].CategoryId == category.Id &&
                        string.Equals(matches[0].Brand?.Trim(), item.Brand, StringComparison.OrdinalIgnoreCase))
                    {
                        productsSkipped++;
                        continue;
                    }
                    if (matches.Length > 0)
                    {
                        productConflicts.Add($"{item.Name}: multiple matches or a different category or brand.");
                        continue;
                    }

                    var request = new UpdateProductDto
                    {
                        Name = item.Name, Brand = item.Brand, Description = item.Description, Price = item.Price,
                        CategoryId = category.Id, MinimumStock = item.MinimumStock, Status = item.Status
                    };
                    Validate(request);
                    var product = new Product
                    {
                        Name = request.Name, Brand = request.Brand, Description = request.Description!, Price = request.Price,
                        CategoryId = request.CategoryId, MinimumStock = request.MinimumStock, Status = request.Status, Stock = 0
                    };
                    db.Products.Add(product);
                    newProducts.Add(product);
                    productsCreated++;
                }
            }
            if (productsCreated > 0)
                await unitOfWork.SaveChangesAsync();

            if (categoriesCreated > 0 || productsCreated > 0)
            {
                var stored = await DemoCatalogManifest.ReadAsync(db);
                var manifest = stored ?? new DemoCatalogManifest([], [], false);
                manifest.Categories.UnionWith(newCategories.Select(row => row.Id));
                foreach (var product in newProducts)
                    manifest.Products[product.Id] = product.CreatedAt.Ticks;
                await manifest.WriteAsync(db, update: stored is not null);
            }
        });

        return new DemoCatalogSeedResult(
            new DemoCatalogSeedCounts(categoriesCreated, categoriesSkipped, categoryConflicts),
            new DemoCatalogSeedCounts(productsCreated, productsSkipped, productConflicts));
    }

    private static void Validate(object request) =>
        Validator.ValidateObject(request, new ValidationContext(request), validateAllProperties: true);
}

public sealed record DemoCatalogSeedResult(DemoCatalogSeedCounts Categories, DemoCatalogSeedCounts Products);

public sealed record DemoCatalogSeedCounts(int Created, int Skipped, IReadOnlyList<string> Conflicts);
