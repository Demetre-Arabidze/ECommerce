using ECommerce.Application.Contracts.Services;
using ECommerce.Infrastructure.Email.Outbox;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ECommerce.Infrastructure.Email;

public static class StaffNotificationRegistration
{
    public static IServiceCollection AddStaffNotifications(this IServiceCollection services)
    {
        services.AddOptions<StaffNotificationSettings>()
            .BindConfiguration("StaffNotifications")
            .Validate(settings => (settings.Recipients ?? []).All(StaffNotificationSettings.IsValidRecipient),
                "Staff notification recipients must be valid email addresses without display names.")
            .Validate(settings => !settings.NewOrdersRequested || settings.Recipients is { Length: > 0 },
                "New-order staff notifications require at least one recipient.")
            .Validate<IOptions<EmailSettings>, IOptions<EmailOutboxSettings>, IOptions<EmailTemplateSettings>>(
                (settings, smtp, outbox, templates) => !settings.CanStageNewOrders(smtp, outbox) || templates.Value.GetApplicationBaseUri() is not null,
                "New-order staff notifications require EmailTemplates:ApplicationBaseUrl when delivery and outbox processing are enabled.")
            .ValidateOnStart();

        services.AddScoped<IStaffOrderNotificationService, StaffOrderNotificationService>();
        return services;
    }
}

internal sealed class StaffNotificationSettings
{
    public bool Enabled { get; init; }
    public bool NewOrderEnabled { get; init; }
    public string?[]? Recipients { get; init; }

    internal bool NewOrdersRequested => Enabled && NewOrderEnabled;

    internal bool CanStageNewOrders(IOptions<EmailSettings> smtp, IOptions<EmailOutboxSettings> outbox) =>
        NewOrdersRequested && EmailOutboxSettings.CanProcess(outbox.Value, smtp.Value);

    internal IEnumerable<string> GetDistinctRecipients() =>
        (Recipients ?? []).Select(address => address!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase);

    internal static bool IsValidRecipient(string? address) =>
        address is not null && address.IndexOfAny(['\r', '\n']) < 0 && EmailSettings.TryGetMailbox(address, out _);
}
