using System.ComponentModel.DataAnnotations;
using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Discounts;
using ECommerce.Application.DTOs.Products;
using ECommerce.Application.Services;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using ECommerce.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Infrastructure.Data.Seeder;

public sealed class DemoCatalogEnricher(ApplicationDbContext db, IUnitOfWork unitOfWork, TimeProvider clock)
{
    public async Task<DemoCatalogEnrichmentResult> EnrichAsync()
    {
        var result = new DemoCatalogEnrichmentResult(false, 0, 0, 0, 0, []);
        await unitOfWork.ExecuteCategoryMutationAsync(async () =>
        {
            var manifest = await DemoCatalogManifest.ReadAsync(db);
            if (manifest?.Enriched == true)
            {
                result = result with { AlreadyApplied = true };
                return;
            }
            if (manifest is null || manifest.Products.Count == 0)
            {
                result = result with { Skipped = ["No demo ownership was recorded. Seed a fresh disposable catalog with the current command."] };
                return;
            }

            result = await EnrichOwnedCatalogAsync(manifest);
            if (result.EligibleProducts > 0)
                await (manifest with { Enriched = true }).WriteAsync(db, update: true);
        });
        return result;
    }

    private async Task<DemoCatalogEnrichmentResult> EnrichOwnedCatalogAsync(DemoCatalogManifest manifest)
    {
        var ownedIds = manifest.Products.Keys.ToArray();
        var stored = await db.Products.AsNoTracking()
            .Where(row => ownedIds.Contains(row.Id)).Include(row => row.Category).ThenInclude(row => row.Parent)
            .Include(row => row.Specifications).ToListAsync();
        var byName = stored.ToLookup(row => row.Name, StringComparer.Ordinal);
        var definitions = DemoCatalogData.Families.SelectMany(family => family.Departments.SelectMany(department =>
            department.Items.Select(item => (Family: family.Name, Department: department.Name, Item: item))));
        var skipped = new List<string>();
        var selected = new List<(Product Product, DemoCatalogData.Item Item, string Department, int Ordinal)>();
        foreach (var (definition, ordinal) in definitions.Select((definition, ordinal) => (definition, ordinal)))
        {
            var matches = byName[definition.Item.Name].Where(row => manifest.Products[row.Id] == row.CreatedAt.Ticks &&
                row.Brand == definition.Item.Brand && row.Category.Name == definition.Department &&
                row.Category.Parent is { ParentId: null } parent && parent.Name == definition.Family).ToArray();
            if (matches.Length != 1)
            {
                skipped.Add($"{definition.Item.Name}: a single unchanged demo identity could not be verified.");
                continue;
            }
            selected.Add((matches[0], definition.Item, definition.Department, ordinal));
        }
        if (selected.Count == 0)
            return new(false, 0, 0, 0, 0, skipped);

        var productIds = selected.Select(entry => entry.Product.Id).ToArray();
        var movementProducts = (await db.StockMovements.Where(row => productIds.Contains(row.ProductId))
            .Select(row => row.ProductId).Distinct().ToListAsync()).ToHashSet();
        var inventory = new InventoryRepository(db, new SuppressedStockNotifications());
        var movements = 0;
        foreach (var entry in selected.OrderBy(entry => entry.Product.Id))
        {
            var product = entry.Product;
            if (product.Stock != 0 || movementProducts.Contains(product.Id) ||
                product.MinimumStock != entry.Item.MinimumStock || product.Status != entry.Item.Status)
            {
                skipped.Add($"{product.Name}: existing stock, stock history, or edited inventory settings preserved.");
                continue;
            }
            var quantity = DemoEnrichmentData.OpeningStock(entry.Ordinal, product.MinimumStock, product.Status);
            if (quantity > 0)
            {
                await inventory.ApplyStockChangeAsync(product.Id, 0, quantity, StockMovementType.StockIn, "Nexora demo opening stock.", null);
                movements++;
            }
        }

        var specs = 0;
        foreach (var entry in selected)
        {
            var names = entry.Product.Specifications.Select(row => row.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, value) in DemoEnrichmentData.Specifications(entry.Item, entry.Department))
            {
                if (!names.Add(name))
                    continue;
                var request = new AddProductSpecificationDto { Name = name.Trim(), Value = value.Trim() };
                Validator.ValidateObject(request, new ValidationContext(request), validateAllProperties: true);
                db.ProductSpecifications.Add(new ProductSpecification { ProductId = entry.Product.Id, Name = request.Name, Value = request.Value });
                specs++;
            }
        }

        var discounts = await StageDiscountsAsync(selected.Select(entry => entry.Product).ToArray(), manifest, skipped);
        if (specs + discounts > 0)
            await unitOfWork.SaveChangesAsync();
        return new(false, selected.Count, movements, specs, discounts, skipped);
    }

    private async Task<int> StageDiscountsAsync(Product[] ownedProducts, DemoCatalogManifest manifest, List<string> skipped)
    {
        var products = new ProductRepository(db);
        var categories = new CategoryRepository(db);
        var names = (await db.Discounts.AsNoTracking().Select(row => row.Name).ToListAsync())
            .Select(name => name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var ownedIds = ownedProducts.Select(row => row.Id).ToArray();
        var count = 0;
        var now = clock.GetUtcNow();
        foreach (var definition in DemoEnrichmentData.Promotions)
        {
            if (!names.Add(definition.Name))
            {
                skipped.Add($"{definition.Name}: an existing discount name was preserved.");
                continue;
            }
            var product = ownedProducts.SingleOrDefault(row => row.Name == definition.Product);
            var category = ownedProducts.Select(row => row.Category).DistinctBy(row => row.Id)
                .SingleOrDefault(row => row.Name == definition.Category && manifest.Categories.Contains(row.Id));
            if ((definition.Product is not null && product is null) ||
                (definition.Category is not null && (category is null ||
                    await db.Products.AnyAsync(row => row.CategoryId == category.Id && !ownedIds.Contains(row.Id)))))
            {
                skipped.Add($"{definition.Name}: the target is unowned or contains unverified products.");
                continue;
            }
            var request = new SaveDiscountDto
            {
                Name = definition.Name, Description = "Illustrative Nexora demo promotion.",
                Type = definition.Type, Value = definition.Value, ProductId = product?.Id, CategoryId = category?.Id,
                StartDate = now.AddDays(definition.StartDays), EndDate = now.AddDays(definition.EndDays), IsActive = definition.Active
            };
            var discount = new Discount { CreatedAt = now.UtcDateTime };
            await DiscountService.ApplyValidatedRequestAsync(discount, request, products, categories);
            db.Discounts.Add(discount);
            count++;
        }
        return count;
    }

    private sealed class SuppressedStockNotifications : IStaffStockNotificationService
    {
        public Task<bool> TryStageAsync(StockMovement movement) => Task.FromResult(false);
    }
}

public sealed record DemoCatalogEnrichmentResult(bool AlreadyApplied, int EligibleProducts, int StockMovements,
    int Specifications, int Discounts, IReadOnlyList<string> Skipped);
