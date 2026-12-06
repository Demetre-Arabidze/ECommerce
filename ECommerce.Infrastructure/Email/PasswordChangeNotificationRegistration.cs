using ECommerce.Infrastructure.Email.Outbox;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ECommerce.Infrastructure.Email;

public static class PasswordChangeNotificationRegistration
{
    public static IServiceCollection AddPasswordChangeNotifications(this IServiceCollection services)
    {
        services.AddOptions<PasswordChangeNotificationSettings>()
            .BindConfiguration("PasswordChangeNotifications")
            .Validate<IOptions<EmailSettings>, IOptions<EmailOutboxSettings>, IOptions<EmailTemplateSettings>>(
                (settings, smtp, outbox, templates) => !settings.CanStage(smtp, outbox) || templates.Value.GetApplicationBaseUri() is not null,
                "Password change notifications require EmailTemplates:ApplicationBaseUrl when delivery and outbox processing are enabled.")
            .ValidateOnStart();

        services.AddScoped<PasswordChangeEmailNotification>();
        return services;
    }
}

public sealed class PasswordChangeNotificationSettings
{
    public bool Enabled { get; init; }

    internal bool CanStage(IOptions<EmailSettings> smtp, IOptions<EmailOutboxSettings> outbox) =>
        Enabled && EmailOutboxSettings.CanProcess(outbox.Value, smtp.Value);
}
