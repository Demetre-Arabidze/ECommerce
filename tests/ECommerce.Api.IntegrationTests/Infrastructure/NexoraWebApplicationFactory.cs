using System.Security.Cryptography;
using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.Contracts.Services;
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
    TimeProvider? checkoutClock = null, NotificationEmailHostOptions? emailNotifications = null) : WebApplicationFactory<Program>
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
        if (emailNotifications is { } email)
        {
            _configuration["OrderNotifications:Enabled"] = email.OrderNotificationsEnabled.ToString();
            _configuration["PasswordChangeNotifications:Enabled"] = email.PasswordChangeNotificationsEnabled.ToString();
            _configuration["StaffNotifications:Enabled"] = email.StaffNotificationsEnabled.ToString();
            _configuration["StaffNotifications:NewOrderEnabled"] = email.StaffNewOrderEnabled.ToString();
            _configuration["StaffNotifications:LowStockEnabled"] = email.StaffLowStockEnabled.ToString();
            _configuration["StaffNotifications:OutOfStockEnabled"] = email.StaffOutOfStockEnabled.ToString();
            if (email.StaffRecipients is { } recipients)
            {
                for (var index = 0; index < recipients.Count; index++)
                    _configuration[$"StaffNotifications:Recipients:{index}"] = recipients[index];
            }
            _configuration["Email:Enabled"] = email.SmtpEnabled.ToString();
            _configuration["Email:Host"] = "127.0.0.1";
            _configuration["Email:Port"] = "1025";
            _configuration["Email:TlsMode"] = "None";
            _configuration["Email:SenderAddress"] = "notifications@example.test";
            _configuration["EmailOutbox:Enabled"] = email.OutboxEnabled.ToString();
            _configuration["EmailTemplates:ApplicationBaseUrl"] = "https://store.example.test/";
            if (email.SmtpEnabled && email.OutboxEnabled)
                _configuration["EmailOutbox:EncryptionKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        }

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
            if (emailNotifications is { } email)
            {
                // The tests drive outbox processing explicitly so assertions can inspect committed rows before delivery.
                services.RemoveAll<IHostedService>();
                services.Replace(ServiceDescriptor.Singleton<IEmailService>(email.Sender));
            }
        });
    }

    internal HttpClient CreateApiClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false,
        HandleCookies = false
    });
}

internal sealed record NotificationEmailHostOptions(IEmailService Sender, bool OrderNotificationsEnabled = true,
    bool SmtpEnabled = true, bool OutboxEnabled = true, bool PasswordChangeNotificationsEnabled = false,
    bool StaffNotificationsEnabled = false, bool StaffNewOrderEnabled = false, IReadOnlyList<string>? StaffRecipients = null,
    bool StaffLowStockEnabled = false, bool StaffOutOfStockEnabled = false);
