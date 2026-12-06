using System.Security.Cryptography;
using System.Text.Json;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.Exceptions;
using ECommerce.Domain.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ECommerce.Infrastructure.Email.Outbox;

internal sealed class EmailOutboxProcessor(SqlEmailOutbox store, OutboxPayloadProtector protector, IEmailService sender,
    IOptions<EmailOutboxSettings> options, IOptions<EmailSettings> smtp, ILogger<EmailOutboxProcessor> logger)
    : IEmailOutboxProcessor
{
    public async Task<bool> ProcessNextAsync(CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        if (!EmailOutboxSettings.CanProcess(settings, smtp.Value))
            return false;

        var leaseId = Guid.NewGuid();
        var message = await store.ClaimAsync(leaseId, settings, cancellationToken);
        if (message is null)
            return false;

        if (message.Status == OutboxMessageStatus.Failed)
        {
            logger.LogWarning("Email outbox message {OutboxId} reached its attempt limit.", message.Id);
            return true;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var (failure, retryable) = await SendAsync(message, cancellationToken);
        var status = failure is null ? OutboxMessageStatus.Sent
            : retryable && message.AttemptCount < settings.MaxAttempts ? OutboxMessageStatus.Pending
            : OutboxMessageStatus.Failed;

        // Try to record an acknowledged send even if the host has just been asked to stop.
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(EmailOutboxSettings.CompletionTimeoutSeconds));
        var delay = status == OutboxMessageStatus.Pending ? settings.RetryDelaySeconds(message.AttemptCount) : 0;
        var updated = await store.CompleteAsync(message.Id, leaseId, status, failure, delay, deadline.Token);
        if (updated == 0)
            logger.LogWarning("Email outbox completion lost its lease for message {OutboxId}.", message.Id);
        else if (failure is not null)
            logger.LogWarning("Email outbox message {OutboxId}, attempt {Attempt}, ended as {Status} ({FailureCode}).",
                message.Id, message.AttemptCount, status, failure);

        return true;
    }

    private async Task<(string? Failure, bool Retryable)> SendAsync(SqlEmailOutbox.ClaimedEmail message, CancellationToken cancellationToken)
    {
        try
        {
            await sender.SendAsync(protector.Unprotect(message.Id, message.ProtectedPayload), cancellationToken);
            return (null, false);
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException)
        {
            return ("payload-unreadable", false);
        }
        catch (ArgumentException)
        {
            return ("invalid-message", false);
        }
        catch (TimeoutException)
        {
            return ("smtp-timeout", true);
        }
        catch (EmailDeliveryException)
        {
            return ("smtp-delivery-failed", true);
        }
    }
}
