using ECommerce_API;

namespace ECommerce.Api.IntegrationTests;

public sealed class DemoCatalogTargetTests
{
    private const string Database = "NexoraDev";

    [Theory]
    [InlineData(@".\SQLEXPRESS", "SQLEXPRESS")]
    [InlineData(@"LOCALHOST\CustomExpress", "CustomExpress")]
    [InlineData(".", null)]
    [InlineData("localhost", null)]
    public void LocalExpressTargetsForceSharedMemory(string server, string? instance)
    {
        var target = Parse(server);

        Assert.NotNull(target);
        Assert.False(target.IsLocalDb);
        Assert.Equal(Database, target.Database);
        Assert.Equal(instance, target.Instance);
        Assert.Equal($"lpc:{Environment.MachineName}" + (instance is null ? "" : $"\\{instance}"), target.DataSource);
    }

    [Fact]
    public void ExplicitComputerNameCanTargetAnInstanceOnThisComputer()
    {
        var target = Parse($"{Environment.MachineName}\\SQLEXPRESS");

        Assert.NotNull(target);
        Assert.Equal($"lpc:{Environment.MachineName}\\SQLEXPRESS", target.DataSource);
    }

    [Theory]
    [InlineData(@"remote\SQLEXPRESS", Database)]
    [InlineData("server.example.com", Database)]
    [InlineData("127.0.0.1", Database)]
    [InlineData("localhost,1433", Database)]
    [InlineData(@"tcp:localhost\SQLEXPRESS", Database)]
    [InlineData(@"np:\\.\pipe\sql\query", Database)]
    [InlineData(@"lpc:.\SQLEXPRESS", Database)]
    [InlineData(@".\SQLEXPRESS;Password=other", Database)]
    [InlineData(@"localhost\", Database)]
    [InlineData(@"localhost\\SQLEXPRESS", Database)]
    [InlineData(@"(localdb)\Instance,1433", Database)]
    [InlineData(@"(localdb)\Instance\Other", Database)]
    [InlineData(@".\SQLEXPRESS", "Master")]
    [InlineData(@".\SQLEXPRESS", "msdb")]
    [InlineData(@"(localdb)\NexoraIT", "model")]
    [InlineData(@"(localdb)\NexoraIT", "tempdb")]
    [InlineData(@".\SQLEXPRESS", "NexoraDev;Encrypt=false")]
    [InlineData(@".\SQLEXPRESS", "")]
    public void UnsafeTargetsAreRejectedBeforeConnecting(string server, string database) =>
        Assert.Null(DemoCatalogTarget.Parse(server, database, $"{server}/{database}"));

    [Theory]
    [InlineData(@".\SQLEXPRESS")]
    [InlineData(@"(localdb)\NexoraIT")]
    public void ConfirmationMustMatchTheExactRequestedTarget(string server)
    {
        Assert.Null(DemoCatalogTarget.Parse(server, Database, $"{server}/nexoradev"));
        Assert.Null(DemoCatalogTarget.Parse(server, Database, $"{server}/{Database} "));
    }

    [Fact]
    public void ExpressRequiresTheExpectedLocalEngineTransportInstanceCatalogAndApproval()
    {
        var target = Assert.IsType<DemoCatalogTarget>(Parse(@".\SQLEXPRESS"));
        var actual = ExpressIdentity("SQLEXPRESS");

        Assert.True(target.Matches(actual));
        Assert.False(target.Matches(actual with { IsLocalDb = 1 }));
        Assert.False(target.Matches(actual with { IsLocalDb = null }));
        Assert.False(target.Matches(actual with { EngineEdition = 3 }));
        Assert.False(target.Matches(actual with { Transport = "TCP" }));
        Assert.False(target.Matches(actual with { Transport = "Named pipe" }));
        Assert.False(target.Matches(actual with { MachineName = null }));
        Assert.False(target.Matches(actual with { InstanceName = "AnotherInstance" }));
        Assert.False(target.Matches(actual with { DatabaseName = "NexoraProduction" }));
        Assert.False(target.Matches(actual with { DevelopmentApproval = null }));
        Assert.False(target.Matches(actual with { DevelopmentApproval = $"Production:{Environment.MachineName}\\SQLEXPRESS/{Database}" }));
        Assert.False(target.Matches(actual with { DevelopmentApproval = $"Development:{Environment.MachineName}\\SQLEXPRESS/OtherCatalog" }));
        Assert.False(target.Matches(actual with { DevelopmentApproval = $"Development:{Environment.MachineName}\\OtherInstance/{Database}" }));
    }

    [Fact]
    public void DefaultExpressInstanceHasNoInstanceNameInServerMetadata()
    {
        var target = Assert.IsType<DemoCatalogTarget>(Parse("."));

        Assert.True(target.Matches(ExpressIdentity(null)));
        Assert.False(target.Matches(ExpressIdentity("SQLEXPRESS")));
    }

    [Fact]
    public void LocalDbStillAcceptsItsNamedAliasWithoutExpressApproval()
    {
        const string server = @"(LOCALDB)\NexoraIT";
        var target = Assert.IsType<DemoCatalogTarget>(Parse(server));
        var actual = new DemoCatalogDatabaseIdentity(Database, 1, null, null, null, null, null);

        Assert.Equal(server, target.DataSource);
        Assert.True(target.Matches(actual));
        Assert.False(target.Matches(actual with { IsLocalDb = 0 }));
        Assert.False(target.Matches(actual with { DatabaseName = "OtherCatalog" }));
    }

    private static DemoCatalogTarget? Parse(string server) => DemoCatalogTarget.Parse(server, Database, $"{server}/{Database}");

    private static DemoCatalogDatabaseIdentity ExpressIdentity(string? instance) => new(Database, 0, 4,
        Environment.MachineName, instance, "Shared memory", $"Development:{Environment.MachineName}\\{instance ?? "MSSQLSERVER"}/{Database}");
}
