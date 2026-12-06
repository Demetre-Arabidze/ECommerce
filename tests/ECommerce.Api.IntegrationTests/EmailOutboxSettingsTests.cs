using System.Security.Cryptography;
using ECommerce.Infrastructure.Email;
using ECommerce.Infrastructure.Email.Outbox;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ECommerce.Api.IntegrationTests;

public sealed class EmailOutboxSettingsTests
{
    [Fact]
    public void DefaultWorkerIsDisabledWithoutAnEncryptionKey()
    {
        using var provider = Bind(new Dictionary<string, string?>(), smtpEnabled: false);
        Assert.False(provider.GetRequiredService<IOptions<EmailOutboxSettings>>().Value.Enabled);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-base64")]
    [InlineData("YWJj")]
    public void EnabledWorkerRequiresAnEncryptionKeyWithoutEchoingItsValue(string? key)
    {
        using var provider = Bind(new Dictionary<string, string?>
        {
            ["EmailOutbox:Enabled"] = "true",
            ["EmailOutbox:EncryptionKey"] = key
        });
        var error = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<EmailOutboxSettings>>().Value);
        Assert.Contains("32-byte key", error.Message);
        if (key is not null)
            Assert.DoesNotContain(key, error.Message);
    }

    [Fact]
    public void LeaseMustCoverConfiguredSmtpTimeoutsAndFinalization()
    {
        using var provider = Bind(new Dictionary<string, string?>
        {
            ["EmailOutbox:Enabled"] = "true",
            ["EmailOutbox:EncryptionKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            ["EmailOutbox:LeaseSeconds"] = "50"
        });
        var error = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<EmailOutboxSettings>>().Value);
        Assert.Contains("lease must cover", error.Message);
    }

    private static ServiceProvider Bind(Dictionary<string, string?> values, bool smtpEnabled = true)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
        services.Configure<EmailSettings>(settings => settings.Enabled = smtpEnabled);
        services.AddEmailOutbox();
        return services.BuildServiceProvider();
    }
}
