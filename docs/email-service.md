# Email service and templates

Application code can send an `EmailMessageDto` through `IEmailService.SendAsync`, with a recipient address, subject, body, and a cancellation token. A message can carry plain text, HTML, or both. Infrastructure builds the MIME message and sends it with MailKit. Delivery is disabled by default in both API configurations. Existing business operations have no email integration.

Successful completion means the SMTP server accepted the message for delivery. An inbox receipt is a separate event. A disabled sender or failed delivery throws `EmailDeliveryException`. A connection or delivery deadline throws `TimeoutException`, and caller cancellation propagates as cancellation. Logs keep the stage and exception type. Provider replies, addresses, subjects, bodies, and credentials stay out of those logs and error messages. A timeout before SMTP acknowledgement leaves delivery uncertain.

## API configuration

Set options in the `Email` configuration section. For environment variables, prefix the key with `Email__`. Startup validates the settings when delivery is enabled. Disabled delivery requires no SMTP credentials. [Options validation](https://learn.microsoft.com/en-us/dotnet/core/extensions/options)

| Key | Default and purpose |
| --- | --- |
| `Enabled` | `false`. Set to `true` to enable delivery |
| `Host`, `Port` | Supply the relay host and port. The base port is 587 |
| `SenderName`, `SenderAddress` | Display name defaults to Nexora. Supply an allowed sender mailbox |
| `TlsMode` | `StartTls` requires STARTTLS, typically on 587. `SslOnConnect` requires TLS at connection, typically on 465. `None` is limited to unauthenticated loopback SMTP |
| `UseAuthentication` | `false`. Set to `true` for a relay that requires login |
| `Username`, `Password` | Both are required when authentication is enabled. Supply them through your local User Secrets or deployed secret provider |
| `ConnectionTimeoutSeconds` | Defaults to 10 seconds. Allowed range is 1–60 |
| `OperationTimeoutSeconds` | Defaults to 30 seconds for authentication and message submission together. Allowed range is 1–120 |

Use the port and TLS mode specified by the SMTP provider. TLS uses standard certificate and hostname validation. For deployment, inject `Email__Username` and `Email__Password` from the hosting secret store. For local API development, the equivalent User Secrets keys are `Email:Username` and `Email:Password`. [MailKit TLS modes](https://mimekit.net/docs/html/T_MailKit_Security_SecureSocketOptions.htm)

## Rendering a notification

`IEmailTemplateRenderer.RenderNotification` accepts `NotificationEmailTemplateData` with a title, greeting, message, optional label/value details, and an optional action. The Infrastructure renderer encodes all dynamic text in the HTML version and preserves the same content in plain text. The layout uses Nexora's light storefront palette, a responsive table, and inline styles. The layout is compiled into the Infrastructure assembly and ships with the published API.

The title becomes the email subject and must be on one line. Supply a plain-text message and use line breaks where needed. To send both forms in one `multipart/alternative` message, set `IsHtml: true`, use the rendered HTML as `Body`, and set `PlainTextAlternative` to the rendered text. Existing callers can continue sending either format on its own. [MimeKit message structure](https://mimekit.net/docs/html/Frequently-Asked-Questions.htm)

```csharp
var rendered = templates.RenderNotification(new NotificationEmailTemplateData(
    "Nexora notification preview",
    "Hello, demo shopper!",
    "This sample is available in HTML and plain text.",
    [new EmailTemplateDetail("Reference", "DEMO-001")],
    new EmailTemplateAction("Browse products", "/products")));

var message = new EmailMessageDto("recipient@example.test", rendered.Subject, rendered.HtmlBody, IsHtml: true)
{
    PlainTextAlternative = rendered.PlainTextBody
};
```

Set `EmailTemplates__ApplicationBaseUrl` to the deployed storefront HTTPS URL when rendering action links. The base configuration leaves this setting empty and Development uses `http://localhost:4200/`. An empty value allows rendering notifications without actions. A configured URL is validated at startup. HTTP is allowed for loopback development only, and the base URL accepts a path prefix but excludes credentials, query strings, and fragments.

An action takes an application route beginning with one `/`, such as `/products?sort=name`. A route resolves under the configured base, so `/products` resolves to `https://shop.example.test/nexora/products` when the storefront is hosted at `https://shop.example.test/nexora/`. Absolute links, external URLs, and routes that escape the base path are rejected.

## Local Mailpit smoke test

From the repository root, start Mailpit with both ports bound to loopback. Use a local sink with relay and forwarding left disabled. The development API defaults already match this SMTP host and port, with delivery disabled. The standalone verifier supplies its own settings. It requires no API host, database, User Secrets, or email account. [Mailpit installation](https://mailpit.axllent.org/docs/install/docker/)

```powershell
docker run --rm -d --name nexora-mailpit -p 127.0.0.1:1025:1025 -p 127.0.0.1:8025:8025 axllent/mailpit:v1.34.1
dotnet run --project tests/ECommerce.Email.Verification -c Release -- --send-to-mailpit
```

Open the local inbox and look for one message with the subject **Nexora notification preview**, from `nexora@example.test` to `recipient@example.test`. Check the HTML view for Nexora branding, the sample details, and the **Browse products** action. Its destination is `http://localhost:4200/products`. The storefront only needs to run if you want to follow the link. Check the plain-text view for the same details and the full URL, and the MIME source for `multipart/alternative` containing `text/plain` and `text/html`. Stop the disposable container when finished. [Local Mailpit inbox](http://127.0.0.1:8025)

```powershell
docker stop nexora-mailpit
```

Only the explicit flag sends a message. The verifier always uses `127.0.0.1:1025` and the synthetic addresses above. [Automated email checks](../tests/README.md#phases-101a-and-101b-email-service-and-templates)
