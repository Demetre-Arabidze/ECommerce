using System.Text.RegularExpressions;

namespace ECommerce_API;

internal sealed record DemoCatalogTarget(string DataSource, string Database, bool IsLocalDb, string? Instance)
{
    internal const string ApprovalPropertyName = "NexoraDemoSeedTargetV1";
    private const string LocalDbPrefix = @"(localdb)\";

    internal static DemoCatalogTarget? Parse(string server, string database, string confirmation)
    {
        if (!IsSafeName(database) || new[] { "master", "tempdb", "model", "msdb" }.Contains(database, StringComparer.OrdinalIgnoreCase)
            || !string.Equals(confirmation, $"{server}/{database}", StringComparison.Ordinal))
            return null;

        if (server.StartsWith(LocalDbPrefix, StringComparison.OrdinalIgnoreCase))
            return IsSafeName(server[LocalDbPrefix.Length..]) ? new(server, database, IsLocalDb: true, Instance: null) : null;

        var parts = server.Split('\\', 2);
        var host = parts[0];
        var instance = parts.Length == 2 ? parts[1] : null;
        if (host != "." && !Equal(host, "localhost") && !Equal(host, Environment.MachineName)
            || instance is not null && !IsSafeName(instance))
            return null;

        // An explicit shared-memory protocol prevents network fallback and SQL Browser discovery.
        var dataSource = instance is null ? $"lpc:{Environment.MachineName}" : $"lpc:{Environment.MachineName}\\{instance}";
        return new(dataSource, database, IsLocalDb: false, instance);
    }

    internal bool Matches(DemoCatalogDatabaseIdentity actual)
    {
        if (!Equal(Database, actual.DatabaseName))
            return false;
        if (IsLocalDb)
            return actual.IsLocalDb == 1;

        var approval = $"Development:{Environment.MachineName}\\{Instance ?? "MSSQLSERVER"}/{Database}";
        return actual.IsLocalDb == 0 && actual.EngineEdition == 4 && Equal(actual.Transport, "Shared memory")
            && Equal(actual.MachineName, Environment.MachineName) && Equal(actual.InstanceName, Instance)
            && Equal(actual.DevelopmentApproval, approval);
    }

    private static bool IsSafeName(string value) => Regex.IsMatch(value, @"\A[A-Za-z0-9][A-Za-z0-9_-]{0,127}\z");

    private static bool Equal(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}

internal sealed record DemoCatalogDatabaseIdentity(string DatabaseName, int? IsLocalDb, int? EngineEdition,
    string? MachineName, string? InstanceName, string? Transport, string? DevelopmentApproval);
