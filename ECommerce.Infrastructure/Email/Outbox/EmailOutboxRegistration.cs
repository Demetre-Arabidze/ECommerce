using ECommerce.Application.Contracts.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ECommerce.Infrastructure.Email.Outbox;

public static class EmailOutboxRegistration
{
    public static IServiceCollection AddEmailOutbox(this IServiceCollection services)
    {
        services.AddOptions<EmailOutboxSettings>()
            .BindConfiguration(EmailOutboxSettings.SectionName)
            .ValidateDataAnnotations()
            .Validate(settings => settings.MaxRetrySeconds >= settings.InitialRetrySeconds,
                "The maximum email outbox retry delay must cover the initial delay.")
            .Validate<IOptions<EmailSettings>>((settings, smtp) => settings.CoversDeliveryTimeouts(smtp),
                "The email outbox lease must cover SMTP connection, delivery, disconnect, and database completion timeouts.")
            .Validate<IOptions<EmailSettings>>((settings, smtp) =>
                (settings.EncryptionKey is null && !EmailOutboxSettings.CanProcess(settings, smtp.Value)) || settings.HasValidEncryptionKey(),
                "The email outbox encryption key must be a Base64-encoded 32-byte key when processing is enabled or a key is supplied.")
            .ValidateOnStart();

        services.AddSingleton<OutboxPayloadProtector>();
        services.AddScoped<IEmailOutbox, EmailOutbox>();
        services.AddScoped<SqlEmailOutbox>();
        services.AddScoped<IEmailOutboxProcessor, EmailOutboxProcessor>();
        services.AddHostedService<EmailOutboxWorker>();
        return services;
    }
}
