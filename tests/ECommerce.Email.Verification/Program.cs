using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Email;
using ECommerce.Application.Exceptions;
using ECommerce.Infrastructure.Email;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

if (args is not ["--send-to-mailpit"])
{
    Console.Error.WriteLine("Use --send-to-mailpit to send two synthetic emails to 127.0.0.1:1025.");
    return 2;
}

// Fixed loopback settings keep this executable separate from the API configuration and credentials.
IEmailService email = new SmtpEmailService(Options.Create(new EmailSettings
{
    Enabled = true,
    Host = "127.0.0.1",
    Port = 1025,
    SenderAddress = "nexora@example.test",
    TlsMode = EmailTlsMode.None,
    ConnectionTimeoutSeconds = 5,
    OperationTimeoutSeconds = 5
}), NullLogger<SmtpEmailService>.Instance);

using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
try
{
    const string recipient = "recipient@example.test";
    await email.SendAsync(new EmailMessageDto(recipient, "Nexora plain-text smoke test", "Plain-text SMTP test."), deadline.Token);
    await email.SendAsync(new EmailMessageDto(recipient, "Nexora HTML smoke test", "<p>HTML SMTP test.</p>", IsHtml: true), deadline.Token);
    Console.WriteLine("The local SMTP server accepted both messages. Open http://127.0.0.1:8025 to inspect Mailpit.");
    return 0;
}
catch (Exception error) when (error is EmailDeliveryException or TimeoutException)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("The local SMTP smoke test exceeded its deadline.");
    return 1;
}
