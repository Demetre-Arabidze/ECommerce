using ECommerce.Application.Contracts.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ECommerce.Infrastructure.Email.Outbox;

internal sealed class EmailOutboxWorker(IServiceScopeFactory scopes, IOptions<EmailOutboxSettings> options,
    IOptions<EmailSettings> smtp, ILogger<EmailOutboxWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!EmailOutboxSettings.CanProcess(settings, smtp.Value))
            return;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var processor = scope.ServiceProvider.GetRequiredService<IEmailOutboxProcessor>();
                for (var count = 0; count < settings.BatchSize && !stoppingToken.IsCancellationRequested; count++)
                {
                    if (!await processor.ProcessNextAsync(stoppingToken))
                        break;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogWarning("Email outbox polling failed ({FailureType}).", exception.GetType().Name);
            }

            await Task.Delay(TimeSpan.FromSeconds(settings.PollIntervalSeconds), stoppingToken);
        }
    }
}
