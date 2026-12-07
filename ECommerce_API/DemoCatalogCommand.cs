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
        if (args is not [var command, "--environment", "Development", "--server", var server, "--database", var database, "--confirm", var confirmation]
            || command is not (Name or EnrichmentName or ImageName)
            || !IsDevelopmentEnvironment("DOTNET_ENVIRONMENT") || !IsDevelopmentEnvironment("ASPNETCORE_ENVIRONMENT")
            || DemoCatalogTarget.Parse(server, database, confirmation) is not { } target)
        {
            Console.Error.WriteLine("Use --seed-demo-catalog, --enrich-demo-catalog or --seed-demo-images, followed by --environment Development --server <local server> --database <catalog> --confirm <local server>/<catalog>.");
            Console.Error.WriteLine(@"Both environment variables must be unset or Development. Use (localdb)\Instance or a local SQL Server Express host and instance such as .\SQLEXPRESS, a non-system catalog, and exact confirmation.");
            return 2;
        }

        var connection = new SqlConnectionStringBuilder
        {
            DataSource = target.DataSource,
            InitialCatalog = target.Database,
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
            var actual = await db.Database.SqlQuery<DemoCatalogDatabaseIdentity>($"""
                SELECT DB_NAME() AS DatabaseName,
                    CONVERT(int, SERVERPROPERTY('IsLocalDB')) AS IsLocalDb,
                    CONVERT(int, SERVERPROPERTY('EngineEdition')) AS EngineEdition,
                    CONVERT(nvarchar(128), SERVERPROPERTY('ComputerNamePhysicalNetBIOS')) AS MachineName,
                    CONVERT(nvarchar(128), SERVERPROPERTY('InstanceName')) AS InstanceName,
                    CONVERT(nvarchar(40), CONNECTIONPROPERTY('net_transport')) AS Transport,
                    (SELECT CONVERT(nvarchar(512), [value]) FROM sys.extended_properties
                     WHERE class = 0 AND major_id = 0 AND minor_id = 0 AND name = {DemoCatalogTarget.ApprovalPropertyName}) AS DevelopmentApproval
                """).SingleAsync();
            if (!target.Matches(actual))
            {
                Console.Error.WriteLine(target.IsLocalDb
                    ? "The connected database did not match the confirmed LocalDB target."
                    : "The connected database must match the confirmed local SQL Server Express instance and catalog over shared memory and have the matching Development approval. See docs/demo-catalog.md.");
                return 2;
            }

            var knownMigrations = db.Database.GetMigrations().ToArray();
            if (knownMigrations.Length == 0 || !knownMigrations.SequenceEqual(await db.Database.GetAppliedMigrationsAsync()))
            {
                Console.Error.WriteLine("The confirmed catalog must have the complete migration history before seeding.");
                return 2;
            }

            Console.WriteLine($"Verified target {server}/{actual.DatabaseName} ({knownMigrations.Length} migrations).");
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

    private static bool IsDevelopmentEnvironment(string key) =>
        Environment.GetEnvironmentVariable(key) is null or "Development";

    private static void Report(string label, DemoCatalogSeedCounts counts)
    {
        Console.WriteLine($"{label}: {counts.Created} created, {counts.Skipped} skipped, {counts.Conflicts.Count} conflicts.");
        foreach (var conflict in counts.Conflicts)
            Console.WriteLine($"  {conflict}");
    }
}
