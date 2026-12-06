using ECommerce.Application.Contracts.Services;
using ECommerce.Application.Services;
using ECommerce.Infrastructure.Email.Outbox;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ECommerce.Infrastructure.Email;

public static class OrderNotificationRegistration
{
    public static IServiceCollection AddOrderEmailNotifications(this IServiceCollection services)
    {
        services.AddOptions<OrderNotificationSettings>()
            .BindConfiguration("OrderNotifications")
            .Validate<IOptions<EmailSettings>, IOptions<EmailOutboxSettings>, IOptions<EmailTemplateSettings>>(
                (settings, smtp, outbox, templates) => !settings.CanStage(smtp, outbox) || templates.Value.GetApplicationBaseUri() is not null,
                "Order email notifications require EmailTemplates:ApplicationBaseUrl when delivery and outbox processing are enabled.")
            .ValidateOnStart();

        services.AddScoped<IOrderEmailRecipientLookup, OrderEmailRecipientLookup>();
        services.AddScoped<IOrderNotificationService, OrderNotificationService>();
        return services;
    }
}

internal sealed class OrderNotificationSettings
{
    public bool Enabled { get; init; }

    internal bool CanStage(IOptions<EmailSettings> smtp, IOptions<EmailOutboxSettings> outbox) =>
        Enabled && EmailOutboxSettings.CanProcess(outbox.Value, smtp.Value);
}
