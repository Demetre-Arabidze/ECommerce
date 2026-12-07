using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Infrastructure.Data.Seeder;

internal sealed record DemoCatalogManifest(HashSet<int> Categories, Dictionary<int, long> Products, bool Enriched)
{
    private const string PropertyName = "NexoraDemoCatalogV1";

    internal static Task<DemoCatalogManifest?> ReadAsync(ApplicationDbContext db) =>
        DemoCatalogMetadata.ReadAsync<DemoCatalogManifest>(db, PropertyName);

    internal Task WriteAsync(ApplicationDbContext db, bool update) =>
        DemoCatalogMetadata.WriteAsync(db, PropertyName, this, update);
}

internal static class DemoCatalogMetadata
{
    private const int MaxCharacters = 3750;

    internal static async Task<T?> ReadAsync<T>(ApplicationDbContext db, string propertyName) where T : class
    {
        var json = await db.Database.SqlQuery<string>($"""
            SELECT CONVERT(nvarchar(3750), [value]) AS [Value] FROM sys.extended_properties
            WHERE class = 0 AND major_id = 0 AND minor_id = 0 AND name = {propertyName}
            """).SingleOrDefaultAsync();
        return json is null ? null : JsonSerializer.Deserialize<T>(json)
            ?? throw new InvalidOperationException("Demo catalog metadata is invalid.");
    }

    internal static Task WriteAsync<T>(ApplicationDbContext db, string propertyName, T metadata, bool update) where T : class
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Demo catalog metadata requires an active transaction.");

        var json = JsonSerializer.Serialize(metadata);
        if (json.Length > MaxCharacters)
            throw new InvalidOperationException("The demo catalog ownership manifest exceeds the SQL Server size limit.");

        var value = new SqlParameter("@manifest", SqlDbType.NVarChar, MaxCharacters) { Value = json };
        return update
            ? db.Database.ExecuteSqlInterpolatedAsync($"EXEC sys.sp_updateextendedproperty @name={propertyName}, @value={value}")
            : db.Database.ExecuteSqlInterpolatedAsync($"EXEC sys.sp_addextendedproperty @name={propertyName}, @value={value}");
    }
}
