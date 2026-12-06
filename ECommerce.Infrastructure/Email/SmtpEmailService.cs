using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Email;
using ECommerce.Application.Exceptions;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;

namespace ECommerce.Infrastructure.Email;

public sealed class SmtpEmailService(IOptions<EmailSettings> options, ILogger<SmtpEmailService> logger) : IEmailService
{
    internal const int DisconnectTimeoutSeconds = 2;
    private readonly EmailSettings _settings = options.Value;

    public async Task SendAsync(EmailMessageDto message, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_settings.Enabled)
            throw new EmailDeliveryException("Email delivery is disabled.");

        ArgumentNullException.ThrowIfNull(message);
        if (!EmailSettings.TryGetMailbox(message.RecipientAddress, out var recipient))
            throw new ArgumentException("A valid recipient email address is required.", nameof(message));
        if (string.IsNullOrWhiteSpace(message.Subject) || message.Subject.IndexOfAny(['\r', '\n']) >= 0)
            throw new ArgumentException("An email subject on one line is required.", nameof(message));
        if (message.Body is null)
            throw new ArgumentException("An email body is required.", nameof(message));
        if (message.PlainTextAlternative is not null && !message.IsHtml)
            throw new ArgumentException("A plain-text alternative requires an HTML body.", nameof(message));

        using var email = new MimeMessage { Subject = message.Subject };
        email.From.Add(new MailboxAddress(_settings.SenderName ?? string.Empty, _settings.SenderAddress.Trim()));
        email.To.Add(recipient);
        email.Body = message.PlainTextAlternative is { } plainText
            ? new MultipartAlternative
            {
                new TextPart("plain") { Text = plainText },
                new TextPart("html") { Text = message.Body }
            }
            : new TextPart(message.IsHtml ? "html" : "plain") { Text = message.Body };

        var security = _settings.TlsMode switch
        {
            EmailTlsMode.StartTls => SecureSocketOptions.StartTls,
            EmailTlsMode.SslOnConnect => SecureSocketOptions.SslOnConnect,
            EmailTlsMode.None => SecureSocketOptions.None,
            _ => throw new EmailDeliveryException("Email TLS mode is invalid.")
        };

        await using var client = new SmtpClient();
        await RunStageAsync("connection", _settings.ConnectionTimeoutSeconds,
            token => client.ConnectAsync(_settings.Host.Trim(), _settings.Port, security, token), cancellationToken);
        await RunStageAsync("delivery", _settings.OperationTimeoutSeconds, async token =>
        {
            if (_settings.UseAuthentication)
                await client.AuthenticateAsync(_settings.Username!, _settings.Password!, token);

            await client.SendAsync(new SmtpSendRequest(email), token);
        }, cancellationToken);

        // The server already accepted the message. A failed QUIT cannot undo that acceptance.
        using var close = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        close.CancelAfter(TimeSpan.FromSeconds(DisconnectTimeoutSeconds));
        try
        {
            await client.DisconnectAsync(quit: true, cancellationToken: close.Token);
        }
        catch (Exception error)
        {
            logger.LogDebug("SMTP disconnect did not complete ({FailureType}).", error.GetType().Name);
        }
    }

    private async Task RunStageAsync(string stage, int timeoutSeconds, Func<CancellationToken, Task> action,
        CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        try
        {
            await action(deadline.Token);
        }
        catch (Exception error)
        {
            cancellationToken.ThrowIfCancellationRequested();
            logger.LogWarning("SMTP {Stage} failed ({FailureType}).", stage, error.GetType().Name);

            // SMTP exceptions can contain envelope data or server-supplied text. Keep them out of logs and callers.
            if (deadline.IsCancellationRequested || error is TimeoutException)
                throw new TimeoutException($"The email {stage} timed out.");

            throw new EmailDeliveryException("The SMTP server did not confirm email delivery.");
        }
    }
}
