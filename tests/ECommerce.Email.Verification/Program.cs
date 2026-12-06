using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Email;
using ECommerce.Application.Exceptions;
using ECommerce.Infrastructure.Email;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

if (args is not ["--send-to-mailpit"])
{
    Console.Error.WriteLine("Use --send-to-mailpit to send one branded preview to 127.0.0.1:1025.");
    return 2;
}

// Fixed loopback settings keep this executable separate from the API configuration and credentials.
IEmailService email = new SmtpEmailService(Options.Create(new EmailSettings
{
    Enabled = true,
    Host = "127.0.0.1",
    Port = 1025,
    SenderName = "Nexora",
    SenderAddress = "nexora@example.test",
    TlsMode = EmailTlsMode.None,
    ConnectionTimeoutSeconds = 5,
    OperationTimeoutSeconds = 5
}), NullLogger<SmtpEmailService>.Instance);

IEmailTemplateRenderer templates = new NexoraEmailTemplateRenderer(Options.Create(new EmailTemplateSettings
{
    ApplicationBaseUrl = "http://localhost:4200/"
}));
var preview = templates.RenderNotification(new NotificationEmailTemplateData(
    "Nexora notification preview",
    "Hello, demo shopper!",
    "This sample shows how a Nexora notification looks in HTML and plain text.",
    [new EmailTemplateDetail("Environment", "Local preview"), new EmailTemplateDetail("Reference", "DEMO-001")],
    new EmailTemplateAction("Browse products", "/products")));

using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
try
{
    await email.SendAsync(new EmailMessageDto("recipient@example.test", preview.Subject, preview.HtmlBody, IsHtml: true)
    {
        PlainTextAlternative = preview.PlainTextBody
    }, deadline.Token);
    Console.WriteLine("The local SMTP server accepted the preview. Open http://127.0.0.1:8025 to inspect it in Mailpit.");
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
