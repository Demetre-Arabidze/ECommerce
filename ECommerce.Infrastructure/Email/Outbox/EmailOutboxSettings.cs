using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace ECommerce.Infrastructure.Email.Outbox;

public sealed class EmailOutboxSettings
{
    public const string SectionName = "EmailOutbox";
    internal const int CompletionTimeoutSeconds = 5;

    public bool Enabled { get; init; }
    public string? EncryptionKey { get; init; }

    [Range(1, 100)] public int BatchSize { get; init; } = 20;
    [Range(1, 300)] public int PollIntervalSeconds { get; init; } = 5;
    [Range(15, 3600)] public int LeaseSeconds { get; init; } = 240;
    [Range(1, 10)] public int MaxAttempts { get; init; } = 5;
    [Range(1, 3600)] public int InitialRetrySeconds { get; init; } = 30;
    [Range(1, 86400)] public int MaxRetrySeconds { get; init; } = 900;

    internal static bool CanProcess(EmailOutboxSettings outbox, EmailSettings smtp) => outbox.Enabled && smtp.Enabled;

    internal bool CoversDeliveryTimeouts(IOptions<EmailSettings> email) => !CanProcess(this, email.Value) ||
        LeaseSeconds >= email.Value.ConnectionTimeoutSeconds + email.Value.OperationTimeoutSeconds +
            SmtpEmailService.DisconnectTimeoutSeconds + CompletionTimeoutSeconds + 5;

    internal int RetryDelaySeconds(int attempt) => Math.Min(MaxRetrySeconds, InitialRetrySeconds * (1 << (attempt - 1)));

    internal bool HasValidEncryptionKey()
    {
        Span<byte> bytes = stackalloc byte[32];
        try
        {
            return TryReadKey(bytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    internal bool TryReadKey(Span<byte> bytes) => EncryptionKey is not null &&
        Convert.TryFromBase64String(EncryptionKey, bytes, out var written) && written == bytes.Length;
}
