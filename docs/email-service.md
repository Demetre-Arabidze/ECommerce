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

## Transactional email outbox

`IEmailOutbox.Enqueue` stages an `EmailMessageDto` in the same scoped `ApplicationDbContext` used by `IUnitOfWork`. Call it inside the business operation, before `SaveChangesAsync`. The caller saves and commits the business writes and outbox row together. Rolling back discards both. Use an opaque, stable, case-sensitive event key of up to 256 characters, such as `demo-notification:1`, and exclude recipient addresses and other personal data. The unique SQL index enforces deduplication even after successful delivery. A duplicate staged key fails the caller's save, so a future business integration must handle duplicates at its transaction boundary.

Migration `20261206181420_AddEmailOutbox` adds an independent `OutboxMessages` table and two indexes. Review it before enabling the worker on an approved target. The API leaves database upgrades to the operator. [Database target and backup procedure](database-upgrade.md)

```powershell
dotnet ef migrations script 20261206135515_AddUniquePrimaryProductImageIndex 20261206181420_AddEmailOutbox --project ECommerce.Infrastructure --startup-project ECommerce_API
```

### Configuration

Set `EmailOutbox__Enabled=true` and `Email__Enabled=true` to process queued messages. Both default to `false`. Supply `EmailOutbox__EncryptionKey` through the deployment secret store as a Base64-encoded, cryptographically random 32-byte key. An enqueueing process also requires this key when processing is disabled. The enqueueing and worker instances must use the same key and retry policy. Restart after changing settings.

| `EmailOutbox` setting | Default | Purpose |
| --- | --- | --- |
| `BatchSize` | `20` | Maximum rows handled per polling pass, one at a time per worker |
| `PollIntervalSeconds` | `5` | Delay between polling passes |
| `LeaseSeconds` | `240` | Time to acknowledge an attempt before another worker may recover it |
| `MaxAttempts` | `5` | Maximum claims for a message, including interrupted attempts |
| `InitialRetrySeconds` | `30` | Delay after the first retryable failure, doubled after each subsequent failure |
| `MaxRetrySeconds` | `900` | Upper bound on the retry delay |

The lease must cover the configured SMTP connection and delivery timeouts, the two-second SMTP disconnect bound, and ten seconds for database operations. Either disabled flag prevents claims and preserves the attempt count.

### Processing guarantees and limitations

- SQL Server atomically claims one eligible row using update locks and a new lease token in a short `READ COMMITTED` transaction. The worker sends after that transaction commits. Only the current, unexpired token can complete an attempt. An expired lease makes the row available to another worker. An expired final attempt goes to `Failed`. [SQL Server table hints](https://learn.microsoft.com/en-us/sql/t-sql/queries/hints-transact-sql-table)
- The outbox uses at-least-once processing with bounded attempts. If SMTP accepts a message and the worker cannot record success, another worker can send it again. SMTP acceptance also does not guarantee inbox placement. On shutdown the worker cancels in-flight delivery, leaves uncertain attempts recoverable after the lease expires, and makes a bounded effort to record an acknowledged send.
- The recipient, subject, and both bodies are encrypted together with AES-256-GCM and authenticated against the outbox row ID. A successful attempt clears the ciphertext. Failed rows retain encrypted data for diagnosis. Logs include row IDs, attempt counts, and sanitized failure codes. A corrupt or unreadable payload or invalid message is marked permanently failed without another delivery attempt. [Authenticated encryption in .NET](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.aesgcm.encrypt)
- Keep the key backed up in the secret store and separate from database backups. This phase supports one active key. Drain the queue and decide how to retain or dispose of failed ciphertext before rotating it. Failed-row replay and row retention are operational follow-ups. Deleting a row also removes its deduplication record.

### Manual verification without real email

Run the focused LocalDB tests from the repository root. They exercise the hosted worker and persistence with synthetic messages and a fake sender. The test fixture creates and deletes its own database and LocalDB instance.

```powershell
$env:NEXORA_TEST_SQL = 'LocalDB'
try {
    dotnet test tests/ECommerce.Api.IntegrationTests -c Release --filter 'FullyQualifiedName~EmailOutbox' -- xUnit.DiagnosticMessages=true
} finally {
    Remove-Item Env:NEXORA_TEST_SQL
}
```

Confirm that the fixture reports eleven applied migrations and successful cleanup. The tests check committed and rolled-back enqueueing, duplicate keys, delivery and payload clearing, retry and failure, simultaneous claims, lease recovery, and disabled processing. Use the separate Mailpit procedure above to inspect the SMTP message and template. No business operation currently creates outbox rows.
