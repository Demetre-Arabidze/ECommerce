using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using ECommerce.Application.DTOs.Categories;
using ECommerce.Application.DTOs.Products;

namespace ECommerce.Infrastructure.Data.Seeder;

public sealed class DemoImageManifest
{
    private const string ImageBaseUrl = "http://localhost:4200/demo-images/";
    private static readonly Regex AllowedPath = new(
        @"\A(?:[a-z0-9][a-z0-9_-]*/)*[a-z0-9][a-z0-9._-]*\.(?:jpe?g|png|webp)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false
    };

    private readonly Dictionary<string, string[]> _products = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _categories = new(StringComparer.Ordinal);
    private readonly List<string> _missingFiles = [];

    private DemoImageManifest() { }

    internal IReadOnlyDictionary<string, string[]> Products => _products;
    internal IReadOnlyDictionary<string, string> Categories => _categories;
    public IReadOnlyList<string> MissingFiles => _missingFiles;
    public int ReadyProducts => _products.Count;
    public int ReadyCategories => _categories.Count;
    public int TotalProducts => ProductIdentities().Count();
    public int TotalCategories => CategoryIdentities().Count();

    internal static IEnumerable<(string Key, string Family, string Department, DemoCatalogData.Item Item)> ProductIdentities() =>
        DemoCatalogData.Families.SelectMany(family => family.Departments.SelectMany(department =>
            department.Items.Select(item => ($"{family.Name}/{department.Name}/{item.Name}", family.Name, department.Name, item))));

    private static IEnumerable<string> CategoryIdentities() => DemoCatalogData.Families.SelectMany(family =>
        new[] { family.Name }.Concat(family.Departments.Select(department => $"{family.Name}/{department.Name}")));

    public static async Task<DemoImageManifest> ReadAsync(string manifestPath, string assetRoot)
    {
        await using var file = File.OpenRead(manifestPath);
        var data = await JsonSerializer.DeserializeAsync<ImageEntries>(file, JsonOptions)
            ?? throw new InvalidDataException("Expected an image manifest object.");
        if (data.Products is null || data.Categories is null)
            throw new InvalidDataException("The manifest requires products and categories objects.");

        var manifest = new DemoImageManifest();
        var root = Path.GetFullPath(assetRoot);
        var validProducts = ProductIdentities().Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);
        var validCategories = CategoryIdentities().ToHashSet(StringComparer.Ordinal);
        foreach (var (key, paths) in data.Products)
        {
            if (!validProducts.Contains(key) || paths is null || paths.Any(path => path is null))
                throw new InvalidDataException($"Invalid demo product mapping: {key}.");
            if (paths.Length == 0)
                continue;
            if (paths.Distinct(StringComparer.OrdinalIgnoreCase).Count() != paths.Length)
                throw new InvalidDataException($"Duplicate image path for {key}.");

            var urls = paths.Select((path, index) => manifest.Resolve(root, key, path!, displayOrder: index)).ToArray();
            if (urls.All(url => url is not null))
                manifest._products.Add(key, urls.Select(url => url!).ToArray());
        }

        foreach (var (key, path) in data.Categories)
        {
            if (!validCategories.Contains(key))
                throw new InvalidDataException($"Unknown demo category mapping: {key}.");
            if (path is not null && manifest.Resolve(root, key, path, displayOrder: null) is { } url)
                manifest._categories.Add(key, url);
        }

        return manifest;
    }

    private string? Resolve(string root, string key, string asset, int? displayOrder)
    {
        if (!AllowedPath.IsMatch(asset))
            throw new InvalidDataException($"Use an asset-relative JPEG, PNG or WebP path for {key}.");

        var url = ImageBaseUrl + asset;
        if (displayOrder is int order)
        {
            var image = new AddProductImageDto { ImageUrl = url, DisplayOrder = order };
            Validator.ValidateObject(image, new ValidationContext(image), validateAllProperties: true);
        }
        else
        {
            var category = new CreateCategoryDto { ImageUrl = url };
            Validator.ValidateProperty(category.ImageUrl, new ValidationContext(category) { MemberName = nameof(CreateCategoryDto.ImageUrl) });
        }

        if (!HasLocalFile(root, asset))
        {
            _missingFiles.Add($"{key}: {asset}");
            return null;
        }
        return url;
    }

    private static bool HasLocalFile(string root, string asset)
    {
        try
        {
            var current = root;
            var attributes = GetLocalAttributes(current);
            foreach (var part in asset.Split('/'))
            {
                if ((attributes & FileAttributes.Directory) == 0)
                    return false;
                current = Path.Combine(current, part);
                attributes = GetLocalAttributes(current);
            }
            return (attributes & FileAttributes.Directory) == 0;
        }
        catch (IOException error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
    }

    private static FileAttributes GetLocalAttributes(string path)
    {
        var attributes = File.GetAttributes(path);
        if ((attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Demo image assets must not resolve through links.");
        return attributes;
    }

    private sealed record ImageEntries(Dictionary<string, string?[]?>? Products, Dictionary<string, string?>? Categories);
}
