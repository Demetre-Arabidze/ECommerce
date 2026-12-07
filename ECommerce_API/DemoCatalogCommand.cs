using System.Text.RegularExpressions;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using ECommerce.Infrastructure.Data;
using ECommerce.Infrastructure.Data.Seeder;
using ECommerce.Infrastructure.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ECommerce_API;

internal static class DemoCatalogCommand
{
    internal const string Name = "--seed-demo-catalog";
    internal const string EnrichmentName = "--enrich-demo-catalog";
    internal const string ImageName = "--seed-demo-images";

    internal static bool IsCommand(string argument) =>
        argument.Equals(Name, StringComparison.OrdinalIgnoreCase) ||
        argument.Equals(EnrichmentName, StringComparison.OrdinalIgnoreCase) ||
        argument.Equals(ImageName, StringComparison.OrdinalIgnoreCase);

    internal static async Task<int> RunAsync(string[] args)
    {
        if (args is not [var command, "--environment", "Development", "--server", var server, "--database", var database, "--confirm", var target]
            || command is not (Name or EnrichmentName or ImageName)
            || !server.StartsWith(@"(localdb)\", StringComparison.OrdinalIgnoreCase)
            || !IsSafeName(server[@"(localdb)\".Length..]) || !IsSafeName(database)
            || new[] { "master", "tempdb", "model", "msdb" }.Contains(database, StringComparer.OrdinalIgnoreCase)
            || !string.Equals(target, $"{server}/{database}", StringComparison.Ordinal)
            || !IsDevelopmentEnvironment("DOTNET_ENVIRONMENT") || !IsDevelopmentEnvironment("ASPNETCORE_ENVIRONMENT"))
        {
            Console.Error.WriteLine("Use --seed-demo-catalog, --enrich-demo-catalog or --seed-demo-images, followed by --environment Development --server <LocalDB alias> --database <catalog> --confirm <LocalDB alias>/<catalog>.");
            Console.Error.WriteLine("Both environment variables must be unset or Development. A non-system LocalDB catalog and exact confirmation are required.");
            return 2;
        }

        var connection = new SqlConnectionStringBuilder
        {
            DataSource = server,
            InitialCatalog = database,
            IntegratedSecurity = true,
            Encrypt = true,
            TrustServerCertificate = true,
            ConnectTimeout = 5
        };

        try
        {
            var images = command == ImageName
                ? await DemoImageManifest.ReadAsync(Path.Combine("docs", "demo-image-manifest.json"),
                    Path.Combine("ECommerce.Client", "public", "demo-images"))
                : null;

            await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlServer(connection.ConnectionString).Options);
            await db.Database.OpenConnectionAsync();
            var actualCatalog = await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync();
            var isLocalDb = await db.Database.SqlQueryRaw<int>(
                "SELECT COALESCE(CONVERT(int, SERVERPROPERTY('IsLocalDB')), 0) AS [Value]").SingleAsync();
            if (isLocalDb != 1 || !string.Equals(actualCatalog, database, StringComparison.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine("The connected database did not match the confirmed LocalDB target.");
                return 2;
            }

            var knownMigrations = db.Database.GetMigrations().ToArray();
            if (knownMigrations.Length == 0 || !knownMigrations.SequenceEqual(await db.Database.GetAppliedMigrationsAsync()))
            {
                Console.Error.WriteLine("The confirmed catalog must have the complete migration history before seeding.");
                return 2;
            }

            Console.WriteLine($"Verified target {server}/{actualCatalog} ({knownMigrations.Length} migrations).");
            var unitOfWork = new UnitOfWork(db, NullLogger<UnitOfWork>.Instance);
            if (images is not null)
            {
                Console.WriteLine($"Ready image mappings: {images.ReadyProducts}/{images.TotalProducts} products, {images.ReadyCategories}/{images.TotalCategories} categories.");
                foreach (var missing in images.MissingFiles)
                    Console.WriteLine($"  Missing asset: {missing}");
                var report = await new DemoImageSeeder(db, unitOfWork).SeedAsync(images);
                Console.WriteLine($"Images: {report.GalleriesCreated} product galleries, {report.ProductImagesCreated} product images, {report.CategoryImagesCreated} category images. {report.Preserved} preserved, {report.PreviouslyHandled} previously handled.");
                foreach (var unmatched in report.Unmatched)
                    Console.WriteLine($"  Unverified demo identity: {unmatched}");
                return report.Unmatched.Count == 0 ? 0 : 3;
            }
            if (command == EnrichmentName)
            {
                var report = await new DemoCatalogEnricher(db, unitOfWork, TimeProvider.System).EnrichAsync();
                if (report.AlreadyApplied)
                {
                    Console.WriteLine("Demo enrichment was already applied. Existing records were preserved.");
                    return 0;
                }
                Console.WriteLine($"Enrichment: {report.EligibleProducts} eligible products, {report.StockMovements} stock movements, {report.Specifications} specifications, {report.Discounts} discounts.");
                foreach (var skipped in report.Skipped)
                    Console.WriteLine($"  {skipped}");
                return report.Skipped.Count == 0 ? 0 : 3;
            }

            var seeder = new DemoCatalogSeeder(db, unitOfWork);
            var result = await seeder.SeedAsync();
            Report("Categories", result.Categories);
            Report("Products", result.Products);
            return result.Categories.Conflicts.Count + result.Products.Conflicts.Count == 0 ? 0 : 3;
        }
        catch (Exception error) when (error is InvalidDataException or JsonException or ValidationException)
        {
            Console.Error.WriteLine($"Demo seed input is invalid. {error.Message}");
            return 1;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"The seed did not report a successful commit ({error.GetType().Name}). Verify the target before retrying.");
            return 1;
        }
    }

    private static bool IsSafeName(string value) => Regex.IsMatch(value, @"\A[A-Za-z0-9][A-Za-z0-9_-]{0,127}\z");

    private static bool IsDevelopmentEnvironment(string key) =>
        Environment.GetEnvironmentVariable(key) is null or "Development";

    private static void Report(string label, DemoCatalogSeedCounts counts)
    {
        Console.WriteLine($"{label}: {counts.Created} created, {counts.Skipped} skipped, {counts.Conflicts.Count} conflicts.");
        foreach (var conflict in counts.Conflicts)
            Console.WriteLine($"  {conflict}");
    }
}
