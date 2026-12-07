using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Infrastructure.Data.Seeder;

internal sealed record DemoCatalogManifest(HashSet<int> Categories, Dictionary<int, long> Products, bool Enriched)
{
    private const int MaxCharacters = 3750;

    internal static async Task<DemoCatalogManifest?> ReadAsync(ApplicationDbContext db)
    {
        var json = await db.Database.SqlQueryRaw<string>("""
            SELECT CONVERT(nvarchar(3750), [value]) AS [Value] FROM sys.extended_properties
            WHERE class = 0 AND major_id = 0 AND minor_id = 0 AND name = N'NexoraDemoCatalogV1'
            """).SingleOrDefaultAsync();
        return json is null ? null : JsonSerializer.Deserialize<DemoCatalogManifest>(json)
            ?? throw new InvalidOperationException("The demo catalog ownership manifest is invalid.");
    }

    internal Task WriteAsync(ApplicationDbContext db, bool update)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Demo catalog metadata requires an active transaction.");

        var json = JsonSerializer.Serialize(this);
        if (json.Length > MaxCharacters)
            throw new InvalidOperationException("The demo catalog ownership manifest exceeds the SQL Server size limit.");

        var value = new SqlParameter("@manifest", SqlDbType.NVarChar, MaxCharacters) { Value = json };
        return update
            ? db.Database.ExecuteSqlInterpolatedAsync($"EXEC sys.sp_updateextendedproperty @name=N'NexoraDemoCatalogV1', @value={value}")
            : db.Database.ExecuteSqlInterpolatedAsync($"EXEC sys.sp_addextendedproperty @name=N'NexoraDemoCatalogV1', @value={value}");
    }
}
