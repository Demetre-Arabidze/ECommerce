using ECommerce.Infrastructure.Email;
using ECommerce.Infrastructure.Email.Outbox;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ECommerce.Api.IntegrationTests;

public sealed class StaffNotificationSettingsTests
{
    [Fact]
    public async Task DefaultsStartWithoutRecipientsOrDeliveryConfiguration()
    {
        using var host = BuildHost([]);
        await host.StartAsync(TestContext.Current.CancellationToken);
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("not-a-mailbox")]
    [InlineData("Display Name <ops@example.test>")]
    [InlineData("ops@example.test, dispatch@example.test")]
    [InlineData("ops@example.test\r\n")]
    public async Task InvalidRecipientsAreRejectedWithoutEchoingTheirValue(string invalidAddress)
    {
        using var host = BuildHost(new Dictionary<string, string?> { ["StaffNotifications:Recipients:0"] = invalidAddress });

        var error = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));

        Assert.Contains("recipients must be valid email addresses", error.Message);
        Assert.DoesNotContain(invalidAddress.Trim(), error.Message);
    }

    [Theory]
    [InlineData("NewOrderEnabled")]
    [InlineData("LowStockEnabled")]
    [InlineData("OutOfStockEnabled")]
    public async Task EnabledNotificationTypesRequireAtLeastOneAddress(string switchName)
    {
        using var host = BuildHost(new Dictionary<string, string?>
        {
            ["StaffNotifications:Enabled"] = "true",
            [$"StaffNotifications:{switchName}"] = "true"
        });

        var error = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));

        Assert.Contains("require at least one recipient", error.Message);
    }

    [Fact]
    public async Task ActiveDeliveryRequiresAStorefrontUrl()
    {
        using var host = BuildHost(new Dictionary<string, string?>
        {
            ["StaffNotifications:Enabled"] = "true",
            ["StaffNotifications:NewOrderEnabled"] = "true",
            ["StaffNotifications:Recipients:0"] = "ops@example.test"
        }, deliveryEnabled: true);

        var error = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));

        Assert.Contains("EmailTemplates:ApplicationBaseUrl", error.Message);
    }

    private static IHost BuildHost(Dictionary<string, string?> overrides, bool deliveryEnabled = false)
    {
        var builder = new HostApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Configuration.AddInMemoryCollection(overrides);
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton(Options.Create(new EmailSettings { Enabled = deliveryEnabled }));
        builder.Services.AddSingleton(Options.Create(new EmailOutboxSettings { Enabled = deliveryEnabled }));
        builder.Services.AddSingleton(Options.Create(new EmailTemplateSettings()));
        builder.Services.AddStaffNotifications();
        return builder.Build();
    }
}
