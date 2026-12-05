using System.Data;
using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace ECommerce.Api.IntegrationTests.Infrastructure;

internal sealed class LocalDbDatabase : IAsyncDisposable
{
    internal const string OptInVariable = "NEXORA_TEST_SQL";
    private const string Marker = "NexoraIntegrationOwner";
    private readonly string _runId = Guid.NewGuid().ToString("N");
    private readonly string _owner = Guid.NewGuid().ToString("D");
    private bool _instanceCreated;
    private int? _databaseId;
    private string? _pipe;
    private string? _serverName;

    internal string InstanceName => $"NexoraIT_{_runId}";
    internal string DatabaseName => $"NexoraIntegration_{_runId}";
    internal string ConnectionString => BuildConnectionString(DatabaseName, pooling: true);

    internal async Task InitializeAsync()
    {
        if (!OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable(OptInVariable) != "LocalDB")
        {
            throw new InvalidOperationException(
                $"Integration tests require Windows LocalDB and {OptInVariable}=LocalDB. No database was opened.");
        }

        if (await InstanceExistsAsync())
        {
            throw new InvalidOperationException("The generated LocalDB instance already exists.");
        }

        await RunLocalDbAsync("create", InstanceName);
        _instanceCreated = true;
        await RunLocalDbAsync("start", InstanceName);
        _pipe = await ReadInstancePipeAsync();

        await using var master = new SqlConnection(BuildConnectionString("master"));
        await master.OpenAsync();
        _serverName = await VerifyConnectionAsync(master, "master");

        if (await ReadDatabaseIdAsync(master) is not null || !await HasNoUserDatabasesAsync(master))
        {
            throw new InvalidOperationException("The generated LocalDB instance was expected to have no user databases.");
        }

        using var identifiers = new SqlCommandBuilder();
        await using var create = new SqlCommand($"CREATE DATABASE {identifiers.QuoteIdentifier(DatabaseName)}", master);
        await create.ExecuteNonQueryAsync();
        var databaseId = await ReadDatabaseIdAsync(master)
            ?? throw new InvalidOperationException("The test database was not registered on the created instance.");

        await using var database = new SqlConnection(BuildConnectionString(DatabaseName));
        await database.OpenAsync();
        await VerifyConnectionAsync(database, DatabaseName, databaseId);
        await using var mark = new SqlCommand("EXEC sys.sp_addextendedproperty @name, @value", database);
        mark.Parameters.Add("@name", SqlDbType.NVarChar, 128).Value = Marker;
        mark.Parameters.Add("@value", SqlDbType.NVarChar, 36).Value = _owner;
        await mark.ExecuteNonQueryAsync();
        _databaseId = databaseId;
        await VerifyOwnershipAsync();
        TestContext.Current.SendDiagnosticMessage($"Created isolated LocalDB instance {InstanceName} and database {DatabaseName}.");
    }

    internal async Task VerifyOwnershipAsync()
    {
        var databaseId = _databaseId ?? throw new InvalidOperationException("No owned integration database was registered.");
        await using var database = new SqlConnection(BuildConnectionString(DatabaseName));
        await database.OpenAsync();
        await VerifyConnectionAsync(database, DatabaseName, databaseId);
        await using var query = new SqlCommand("""
            SELECT CONVERT(nvarchar(36), value)
            FROM sys.extended_properties
            WHERE class = 0 AND major_id = 0 AND minor_id = 0 AND name = @marker
            """, database);
        query.Parameters.Add("@marker", SqlDbType.NVarChar, 128).Value = Marker;
        if (!string.Equals(await query.ExecuteScalarAsync() as string, _owner, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The integration database has an unexpected ownership marker.");
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (!_instanceCreated)
        {
            return;
        }

        try
        {
            if (_serverName is null || !string.Equals(await ReadInstancePipeAsync(), _pipe, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("The integration instance identity could not be verified for cleanup.");
            }

            await using (var master = new SqlConnection(BuildConnectionString("master")))
            {
                await master.OpenAsync();
                await VerifyConnectionAsync(master, "master");
                if (_databaseId is not null)
                {
                    if (await ReadDatabaseIdAsync(master) != _databaseId)
                    {
                        throw new InvalidOperationException("The registered database ID changed before cleanup.");
                    }

                    await VerifyOwnershipAsync();
                    await using var pooledConnection = new SqlConnection(ConnectionString);
                    SqlConnection.ClearPool(pooledConnection);
                    using var identifiers = new SqlCommandBuilder();
                    var catalog = identifiers.QuoteIdentifier(DatabaseName);
                    // The same batch closes lingering sessions and drops only the verified catalog.
                    await using var drop = new SqlCommand($"""
                        ALTER DATABASE {catalog} SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                        DROP DATABASE {catalog};
                        """, master);
                    await drop.ExecuteNonQueryAsync();
                }

                // A private instance is removed only after SQL confirms that it holds no user databases.
                if (await ReadDatabaseIdAsync(master) is not null || !await HasNoUserDatabasesAsync(master))
                {
                    throw new InvalidOperationException("The integration instance still contains a user database.");
                }
            }

            await RunLocalDbAsync("stop", InstanceName);
            await RunLocalDbAsync("delete", InstanceName);
            if (await InstanceExistsAsync())
            {
                throw new InvalidOperationException("The integration instance still exists after cleanup.");
            }

            _instanceCreated = false;
            TestContext.Current.SendDiagnosticMessage($"Verified cleanup of integration database {DatabaseName} and instance {InstanceName}.");
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException($"Could not confirm cleanup of test instance {InstanceName}. See tests/README.md.", exception);
        }
    }

    private string BuildConnectionString(string database, bool pooling = false) => new SqlConnectionStringBuilder
    {
        DataSource = _pipe ?? throw new InvalidOperationException("A private LocalDB pipe has not been verified."),
        InitialCatalog = database,
        IntegratedSecurity = true,
        TrustServerCertificate = true,
        Pooling = pooling,
        ConnectTimeout = 20
    }.ConnectionString;

    private async Task<string> VerifyConnectionAsync(SqlConnection connection, string database, int? databaseId = null)
    {
        await using var command = new SqlCommand("""
            SELECT CONVERT(int, SERVERPROPERTY('IsLocalDB')),
                CONVERT(nvarchar(128), SERVERPROPERTY('MachineName')),
                CONVERT(nvarchar(128), SERVERPROPERTY('ServerName')), DB_NAME(), CONVERT(int, DB_ID())
            """, connection);
        await using var result = await command.ExecuteReaderAsync();
        if (!await result.ReadAsync() || result.IsDBNull(0) || result.GetInt32(0) != 1 ||
            result.IsDBNull(1) || !string.Equals(result.GetString(1), Environment.MachineName, StringComparison.OrdinalIgnoreCase) ||
            result.IsDBNull(2) || (_serverName is not null && !string.Equals(result.GetString(2), _serverName, StringComparison.Ordinal)) ||
            !string.Equals(result.GetString(3), database, StringComparison.Ordinal) ||
            (databaseId.HasValue && result.GetInt32(4) != databaseId.Value))
        {
            throw new InvalidOperationException("SQL did not resolve to the expected local instance and catalog.");
        }

        return result.GetString(2);
    }

    private async Task<int?> ReadDatabaseIdAsync(SqlConnection master)
    {
        await using var command = new SqlCommand("SELECT CONVERT(int, DB_ID(@database))", master);
        command.Parameters.Add("@database", SqlDbType.NVarChar, 128).Value = DatabaseName;
        return await command.ExecuteScalarAsync() is int id ? id : null;
    }

    private static async Task<bool> HasNoUserDatabasesAsync(SqlConnection master)
    {
        await using var command = new SqlCommand("SELECT COUNT(*) FROM sys.databases WHERE database_id > 4", master);
        return await command.ExecuteScalarAsync() is 0;
    }

    private async Task<bool> InstanceExistsAsync() => (await RunLocalDbAsync("info"))
        .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Contains(InstanceName, StringComparer.OrdinalIgnoreCase);

    private async Task<string> ReadInstancePipeAsync()
    {
        var output = await RunLocalDbAsync("info", InstanceName);
        // The CLI's labels are localized. The private named-pipe format is invariant.
        var pipe = Regex.Match(output, @"np:\\\\\.\\pipe\\LOCALDB#[a-f0-9]+\\tsql\\query", RegexOptions.IgnoreCase);
        return pipe.Success ? pipe.Value : throw new InvalidOperationException("LocalDB did not report a private instance pipe.");
    }

    private static async Task<string> RunLocalDbAsync(params string[] arguments)
    {
        var options = new ProcessStartInfo("SqlLocalDB.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in arguments)
        {
            options.ArgumentList.Add(argument);
        }

        using var process = Process.Start(options)
            ?? throw new InvalidOperationException("Could not start SqlLocalDB.exe.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var error = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
            await Task.WhenAll(output, error);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                process.Kill();
            }

            throw new TimeoutException($"SqlLocalDB {arguments[0]} did not complete within 60 seconds.");
        }

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"SqlLocalDB {arguments[0]} failed with exit code {process.ExitCode}. See tests/README.md.");
        }

        return await output;
    }
}
