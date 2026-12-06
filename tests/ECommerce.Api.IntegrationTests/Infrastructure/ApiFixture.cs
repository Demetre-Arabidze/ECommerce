using ECommerce.Application.Contracts.Services;
using ECommerce.Infrastructure.Data;
using ECommerce.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ECommerce.Api.IntegrationTests.Infrastructure;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>
{
    public const string Name = "Nexora SQL and API";
}

public sealed class ApiFixture : IAsyncLifetime
{
    private readonly LocalDbDatabase _database = new();
    private NexoraWebApplicationFactory? _factory;

    internal DatabaseProbes Probes { get; } = new();
    internal SqlDiagnostics Diagnostics { get; } = new();

    public async ValueTask InitializeAsync()
    {
        try
        {
            await StartAsync();
        }
        catch (Exception setupException)
        {
            try
            {
                await DisposeAsync();
            }
            catch (Exception cleanupException)
            {
                throw new AggregateException("Integration test setup and cleanup failed.", setupException, cleanupException);
            }

            throw;
        }
    }

    private async Task StartAsync()
    {
        await _database.InitializeAsync();
        await using (var db = OpenVerificationContext())
        {
            await db.Database.MigrateAsync();
            var migrations = db.Database.GetMigrations().ToArray();
            var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
            if (migrations.Length == 0 || !migrations.SequenceEqual(applied))
            {
                throw new InvalidOperationException("The integration database does not contain the full application migration history.");
            }

            TestContext.Current.SendDiagnosticMessage($"Applied and verified {applied.Length} application migrations.");
        }

        await _database.VerifyOwnershipAsync();
        _factory = new NexoraWebApplicationFactory(_database.ConnectionString, Probes, Diagnostics);
        if (!_factory.Services.GetRequiredService<IHostEnvironment>().IsEnvironment(NexoraWebApplicationFactory.TestEnvironment))
        {
            throw new InvalidOperationException("Unexpected API test host environment.");
        }

        await using var scope = CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
        foreach (var role in new[] { "Admin", "StoreManager", "Customer" })
        {
            if (!await roles.RoleExistsAsync(role))
            {
                throw new InvalidOperationException($"API startup did not seed the {role} role.");
            }
        }

        TestContext.Current.SendDiagnosticMessage("API TestServer started with the application's Identity roles.");
    }

    public async ValueTask DisposeAsync()
    {
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
            _factory = null;
        }

        await _database.DisposeAsync();
    }

    internal HttpClient CreateClient() => Factory.CreateApiClient();

    internal NexoraWebApplicationFactory CreateRateLimitHost(int loginLimit, int registrationLimit, int windowSeconds) =>
        new(_database.ConnectionString, Probes, Diagnostics, loginLimit, registrationLimit, windowSeconds);

    internal NexoraWebApplicationFactory CreateCheckoutHost(TimeProvider clock) =>
        new(_database.ConnectionString, Probes, Diagnostics, checkoutClock: clock);

    internal NexoraWebApplicationFactory CreateOrderEmailHost(NotificationEmailHostOptions options) =>
        new(_database.ConnectionString, Probes, Diagnostics, emailNotifications: options);

    internal NexoraWebApplicationFactory CreatePasswordChangeEmailHost(IEmailService sender, bool enabled = true,
        bool smtpEnabled = true, bool outboxEnabled = true) => new(_database.ConnectionString, Probes, Diagnostics,
        emailNotifications: new(sender, OrderNotificationsEnabled: false, smtpEnabled, outboxEnabled, PasswordChangeNotificationsEnabled: enabled));

    internal AsyncServiceScope CreateScope() => Factory.Services.CreateAsyncScope();

    internal ApplicationDbContext OpenVerificationContext() => new(
        new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(_database.ConnectionString).Options);

    private NexoraWebApplicationFactory Factory => _factory ?? throw new InvalidOperationException("The API fixture has not started.");
}
