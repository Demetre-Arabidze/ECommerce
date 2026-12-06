# Email service foundation

Application code can send an `EmailMessageDto` through `IEmailService.SendAsync`, with a recipient address, subject, plain-text or HTML body, and a cancellation token. Infrastructure builds the MIME message and sends it with MailKit. Delivery is disabled by default in both API configurations. This phase provides the service and a local verifier. Existing business operations have no email integration.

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

## Local Mailpit smoke test

From the repository root, start Mailpit with both ports bound to loopback. Use a local sink with relay and forwarding left disabled. The development API defaults already match this SMTP host and port, with delivery disabled. The standalone verifier supplies its own settings. It requires no API host, database, User Secrets, or email account. [Mailpit installation](https://mailpit.axllent.org/docs/install/docker/)

```powershell
docker run --rm -d --name nexora-mailpit -p 127.0.0.1:1025:1025 -p 127.0.0.1:8025:8025 axllent/mailpit:v1.34.1
dotnet run --project tests/ECommerce.Email.Verification -c Release -- --send-to-mailpit
```

Open [the local inbox](http://127.0.0.1:8025). Expect one message with the subject **Nexora plain-text smoke test** and one with **Nexora HTML smoke test**. Both should go from `nexora@example.test` to `recipient@example.test`. Inspect the MIME source to verify `text/plain` and `text/html`. Stop the disposable container when finished.

```powershell
docker stop nexora-mailpit
```

Only the explicit flag sends messages. The verifier always uses `127.0.0.1:1025` and the synthetic addresses above. [Automated email checks](../tests/README.md#phase-101a-email-service)
