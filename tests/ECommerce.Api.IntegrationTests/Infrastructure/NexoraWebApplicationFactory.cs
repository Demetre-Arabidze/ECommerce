using System.Security.Cryptography;
using ECommerce.Application.Contracts.Repositories;
using ECommerce.Infrastructure.Data;
using ECommerce.Infrastructure.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ECommerce.Api.IntegrationTests.Infrastructure;

internal sealed class NexoraWebApplicationFactory(
    string connectionString, DatabaseProbes probes, SqlDiagnostics diagnostics,
    int loginLimit = 5000, int registrationLimit = 5000, int windowSeconds = 60,
    TimeProvider? checkoutClock = null) : WebApplicationFactory<Program>
{
    internal const string TestEnvironment = "IntegrationTesting";

    private readonly Dictionary<string, string?> _configuration = new()
    {
        ["ConnectionStrings:DefaultConnection"] = connectionString,
        ["JwtSettings:Secret"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        ["JwtSettings:Issuer"] = "NexoraIntegrationTests",
        ["JwtSettings:Audience"] = "NexoraIntegrationClient",
        ["JwtSettings:AccessTokenExpiryMinutes"] = "15",
        ["AuthenticationSecurity:LoginPermitLimit"] = loginLimit.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ["AuthenticationSecurity:RegistrationPermitLimit"] = registrationLimit.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ["AuthenticationSecurity:LoginWindowSeconds"] = windowSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ["AuthenticationSecurity:RegistrationWindowSeconds"] = windowSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)
    };

    protected override IHost CreateHost(IHostBuilder builder)
    {
        // The minimal entry point binds JWT settings before Build. The deferred factory
        // supplies these values to the entry point as in-process arguments.
        builder.UseEnvironment(TestEnvironment);
        builder.ConfigureHostConfiguration(configuration => configuration.AddInMemoryCollection(_configuration));
        builder.ConfigureAppConfiguration((context, configuration) =>
        {
            if (!context.HostingEnvironment.IsEnvironment(TestEnvironment))
            {
                throw new InvalidOperationException("The API must start in the integration test environment.");
            }

            configuration.Sources.Clear();
            configuration.AddInMemoryCollection(_configuration);
        });
        return base.CreateHost(builder);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureLogging(logging => logging.ClearProviders().AddProvider(diagnostics));
        builder.ConfigureServices(services =>
        {
            services.AddDataProtection().UseEphemeralDataProtectionProvider();
            services.AddSingleton(probes);
            services.AddDbContext<ApplicationDbContext>(options =>
                options.AddInterceptors(probes, new ApplicationLockProbe(probes)));
            if (checkoutClock is not null)
                services.Replace(ServiceDescriptor.Singleton<TimeProvider>(checkoutClock));
            services.Replace(ServiceDescriptor.Scoped<IInventoryRepository, ObservedInventoryRepository>());
            services.Replace(ServiceDescriptor.Scoped<UserManager<ApplicationUser>, ObservedUserManager>());
        });
    }

    internal HttpClient CreateApiClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false,
        HandleCookies = false
    });
}
