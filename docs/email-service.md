# Email service and templates

For a single end-to-end run of all nine notifications with synthetic accounts and disposable LocalDB, use the [email integration acceptance walkthrough](email-integration-acceptance.md).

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

`IEmailOutbox.Enqueue` stages an `EmailMessageDto` in the same scoped `ApplicationDbContext` used by `IUnitOfWork`. Call it inside the business operation, before `SaveChangesAsync`. The caller saves and commits the business writes and outbox row together. Rolling back discards both. Use an opaque, stable, case-sensitive event key of up to 256 characters, such as `demo-notification:1`, and exclude recipient addresses and other personal data. The unique SQL index enforces deduplication even after successful delivery. A duplicate staged key fails the caller's save, so callers should guard retries at the business transaction boundary.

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

Confirm that the fixture reports eleven applied migrations and successful cleanup. The tests check committed and rolled-back enqueueing, duplicate keys, delivery and payload clearing, retry and failure, simultaneous claims, lease recovery, and disabled processing. Use the separate Mailpit procedure above to inspect the SMTP message and template.

## Customer order notifications

Nexora queues placement, confirmation, shipment, delivery, and cancellation emails for the order owner. Checkout uses the purchase snapshots for product names, quantities, discounts, payment method, and totals in GEL. Each email links to the authenticated storefront route `/orders/{id}`. A successful cancellation uses the same notification for staff or customer actions. Processing, repeated status requests, and checkout replays create no additional email.

`OrderNotifications__Enabled` defaults to `false`. New notifications are skipped unless this flag, `EmailOutbox__Enabled`, and `Email__Enabled` are all `true`. Enabling those flags requires the storefront base URL, valid SMTP settings, and the outbox encryption key. Events skipped while disabled are never backfilled. Turning off the order flag stops new enqueueing. Rows already queued can still deliver while the SMTP and outbox flags are enabled.

Recipients must have an active account with a valid, confirmed email address. The account owner is determined by the saved order. Shipping contact fields and the staff account are excluded from recipient selection. Customer registration does not yet verify mailbox ownership, so ordinary newly registered accounts are ineligible. Keep real order delivery disabled until verification is available. The address is captured at enqueue time, and the worker sends to that captured address.

The order and its email row share a transaction. If an enabled notification cannot be staged or persisted, the order mutation rolls back with it. The worker contacts SMTP only after commit. An unavailable relay delays delivery and does not undo the order.

### Manual order email acceptance with Mailpit

1. Start the loopback Mailpit container from the [Mailpit smoke test](#local-mailpit-smoke-test). Use the disposable LocalDB setup from the [stable MVP guide](stable-mvp.md#start-with-a-disposable-database), including its synthetic accounts, isolated content root, and staff role setup. Replace its migration and API launch commands with the following block in the same dedicated API terminal. These settings are for the disposable instance and local Mailpit only.

   ```powershell
   $env:OrderNotifications__Enabled = 'true'
   $env:EmailOutbox__Enabled = 'true'
   $env:EmailOutbox__PollIntervalSeconds = '1'
   $env:EmailTemplates__ApplicationBaseUrl = 'http://localhost:4200/'
   $env:Email__Enabled = 'true'
   $env:Email__Host = '127.0.0.1'
   $env:Email__Port = '1025'
   $env:Email__TlsMode = 'None'
   $env:Email__UseAuthentication = 'false'
   $env:Email__SenderAddress = 'orders@example.test'
   $outboxKey = New-Object byte[] 32
   $outboxRng = [Security.Cryptography.RandomNumberGenerator]::Create()
   try {
       $outboxRng.GetBytes($outboxKey)
       $env:EmailOutbox__EncryptionKey = [Convert]::ToBase64String($outboxKey)
   } finally {
       $outboxRng.Dispose()
       [Array]::Clear($outboxKey, 0, $outboxKey.Length)
   }

   dotnet ef database update 20261206181420_AddEmailOutbox --project ECommerce.Infrastructure --startup-project ECommerce_API --context ApplicationDbContext -- --environment NexoraSmoke --contentRoot "$smokeRoot"
   if ($LASTEXITCODE -ne 0) { throw 'Disposable migration failed.' }
   Write-Output "Disposable instance and catalog: $smokeInstance"
   dotnet run --project ECommerce_API --no-launch-profile -- --contentRoot "$smokeRoot" --urls https://localhost:7069
   ```

2. Start the storefront and register `nexora.customer@example.test` as described in the stable MVP guide. In SSMS, connect to the printed private instance, select its matching catalog, and confirm this one synthetic account. This SQL only prepares the acceptance test.

   ```sql
   IF DB_NAME() NOT LIKE N'NexoraSmoke[_]%'
       THROW 51011, 'Unexpected smoke catalog.', 1;
   UPDATE dbo.AspNetUsers SET EmailConfirmed = 1
   WHERE NormalizedEmail = N'NEXORA.CUSTOMER@EXAMPLE.TEST';
   IF @@ROWCOUNT <> 1
       THROW 51012, 'Synthetic customer account missing.', 1;
   ```

3. As staff, create an active product with stock and a discount. As the synthetic customer, add two units, create a shipping address, and place a Cash on Delivery order. Open the Mailpit inbox and expect one **Order #N placed** message to `nexora.customer@example.test`. Check the purchase values against the confirmation page in both HTML and plain text. **View your order** should open `http://localhost:4200/orders/N` for that customer. [Local inbox](http://127.0.0.1:8025)
4. To check replay, use browser DevTools Network to copy the successful `POST /api/orders` request as fetch. Run it once in the same synthetic storefront session without editing the body. Expect HTTP 201 for the same order number and no second placement message. Keep the copied request in the disposable session because it contains its bearer token.
5. In the staff order view, advance the order through **Confirmed**, **Processing**, **Shipped**, and **Delivered**. Confirm payment at delivery when the total is positive. Mailpit should show one email for each of Confirmed, Shipped, and Delivered. Processing should leave the inbox count unchanged.
6. Place two more orders, cancel one as the customer and one as staff, and check for a single **Order #N cancelled** message per order sent to the customer. Stop the API and storefront, follow the disposable database cleanup in the stable MVP guide, then run `docker stop nexora-mailpit` and close the API terminal to discard its synthetic environment variables.

## Password change security notification

Set `PasswordChangeNotifications__Enabled=true` to enable this notification independently of order email. It defaults to `false`. Enqueueing also requires `Email__Enabled=true`, `EmailOutbox__Enabled=true`, a valid `EmailTemplates__ApplicationBaseUrl`, and the outbox encryption key. The authenticated account must have a valid, confirmed email address. Disabled or ineligible changes skip enqueueing and create no history to backfill. Rows already queued can still deliver while SMTP and the worker are enabled.

ASP.NET Core Identity still verifies and changes the password and renews the account security stamp. For an eligible notification, the Identity save and encrypted outbox insert use the same database transaction. If the insert fails, the original password and account-version tokens remain valid. The worker delivers after commit, so SMTP failures use the outbox retry policy and the new password remains valid. Each committed change uses a fresh random event key unrelated to account data or credentials. A later legitimate change queues its own message. [EF Core transactions](https://learn.microsoft.com/en-us/ef/core/saving/transactions)

The email links to `/account/security` and explains what to do about an unexpected change. Its HTML and plain text contain no passwords, sign-in tokens, or security stamps. Normal customer registration still lacks mailbox verification, so newly registered customers remain ineligible. Welcome emails are deferred to Phase 10.2 with mailbox verification.

### Manual password email check

1. Follow steps 1 and 2 of the [disposable Mailpit setup](#manual-order-email-acceptance-with-mailpit). Before launching the API, set `$env:PasswordChangeNotifications__Enabled = 'true'` and `$env:OrderNotifications__Enabled = 'false'`. The synthetic customer is sufficient. Keep Mailpit bound to loopback.
2. Sign in as the confirmed `nexora.customer@example.test` account and open `http://localhost:4200/account/security`. Try an incorrect current password. The page should show a validation error, keep the session active, and leave the Mailpit inbox unchanged.
3. Submit a valid password change. Sign in again with the new password. In Mailpit, check for one **Your Nexora password changed** message addressed to the synthetic account. Confirm both views show the security guidance, neither includes credentials, and **Manage account security** opens the account page. [Local inbox](http://127.0.0.1:8025)
4. Change the password again after signing in. Expect one more notification. Use the disposable database and Mailpit cleanup from the order walkthrough.

## Staff new-order notifications

`StaffNotifications__Enabled` is the master switch. `StaffNotifications__NewOrderEnabled` enables this notification type independently. Both default to `false`. Provide explicit mailbox addresses using indexed keys such as `StaffNotifications__Recipients__0` and `StaffNotifications__Recipients__1`, or a `Recipients` array in the `StaffNotifications` configuration section.

Startup validates configured addresses even when staff delivery is disabled. Use bare email addresses without display names. Whitespace at the edges is trimmed, and duplicate addresses are matched case-insensitively. The first trimmed spelling is used for delivery. Enabling both staff switches requires at least one recipient. Staging also requires `Email__Enabled=true`, `EmailOutbox__Enabled=true`, the outbox key, and a valid `EmailTemplates__ApplicationBaseUrl`.

A newly placed order queues a separate branded HTML/plain-text email for each distinct recipient in the checkout transaction. Each message contains the order number, total quantity across order lines, GEL total, order status, payment method, and payment status. The `/staff/orders/{id}` link requires an authorized staff session. Customer contact and shipping details are omitted. A stable key combines the order event with a digest of the recipient address. Checkout replay skips enqueueing, and events skipped while disabled are never backfilled. Customer email settings and mailbox confirmation do not affect staff eligibility. The worker handles SMTP delivery and retries after checkout commits.

### Manual staff new-order check

1. Use the loopback Mailpit and disposable LocalDB setup from [order email acceptance](#manual-order-email-acceptance-with-mailpit), including the synthetic staff and customer accounts. Before launching the API, set these additional environment variables in the same dedicated terminal. Leave the first customer's email unconfirmed by skipping the customer confirmation SQL in that walkthrough.

   ```powershell
   $env:StaffNotifications__Enabled = 'true'
   $env:StaffNotifications__NewOrderEnabled = 'true'
   $env:StaffNotifications__Recipients__0 = 'ops@example.test'
   $env:StaffNotifications__Recipients__1 = 'dispatch@example.test'
   $env:StaffNotifications__Recipients__2 = ' OPS@example.test '
   ```

2. Place a Cash on Delivery order from the synthetic customer account. In Mailpit, expect exactly two **New order #N** messages, one to `ops@example.test` and one to `dispatch@example.test`. The unconfirmed customer receives no placement email. In both staff message formats, compare the item count, GEL total, and order and payment statuses against the staff order view. The staff messages omit the shipping address and customer email. [Local inbox](http://127.0.0.1:8025)
3. Open **View order in staff dashboard** in the synthetic staff session. Verify that the link opens `http://localhost:4200/staff/orders/N` and that a customer-only session is denied access. Replay the successful checkout request in the same synthetic session using the Network procedure in the order walkthrough. Expect the same order number and no extra staff messages.
4. Stop the API and set `$env:StaffNotifications__NewOrderEnabled = 'false'`, then restart it with the same disposable database. Place a second order and confirm it succeeds with no staff email. Use the disposable database and Mailpit cleanup from the order walkthrough.

## Staff stock alerts

`StaffNotifications__LowStockEnabled` and `StaffNotifications__OutOfStockEnabled` independently enable each alert type. Both default to `false`. They share `StaffNotifications__Enabled`, the validated staff recipient list, and the SMTP, outbox, and storefront settings used for new-order mail. A disabled switch skips that event at the time of the movement. Enabling it later starts with future movements. Messages already queued can still deliver through the worker.

| Alert | Successful stock movement for an active product |
| --- | --- |
| Low stock | Stock decreases from above `MinimumStock` to a positive quantity at or below it |
| Out of stock | Stock decreases from any positive quantity to zero |

A direct drop to zero is an out-of-stock event, including when that type is disabled. A minimum of zero therefore allows only out-of-stock alerts. Reductions that remain in the same range and increases during stock recovery produce no alerts. Restocking above the minimum permits a future low-stock crossing. Any positive restock permits another out-of-stock crossing. Product creation and edits to the threshold produce no alerts.

Manual stock changes, checkout, and cancellation share the movement workflow. The movement, stock update, and alert rows commit together. The saved movement ID, alert type, and recipient digest form the deduplication key. Checkout replay creates no new movement or alert. For each distinct recipient, the branded HTML and plain-text message includes the product ID and name, previous and current stock, the minimum, and a link to the staff-only `/staff/inventory/{productId}` page. The existing outbox worker handles delivery after commit, including SMTP retries.

### Manual staff stock alert check

1. Use the synthetic staff account and loopback Mailpit from the [staff new-order walkthrough](#manual-staff-new-order-check). In the same disposable API terminal, set the following before startup. Keep the master staff switch, recipient list, SMTP, and outbox settings from that walkthrough.

   ```powershell
   $env:StaffNotifications__NewOrderEnabled = 'false'
   $env:StaffNotifications__LowStockEnabled = 'true'
   $env:StaffNotifications__OutOfStockEnabled = 'true'
   ```

2. Create an active product with minimum stock **3**. Open its inventory page as staff and stock in **7** units. Reduce the stock to **4**, then **3**, then **2**. Expect one **Low stock** message per distinct configured recipient for **4 → 3**. Open **Manage inventory** in the staff session and check the product and quantities in both email views. [Local Mailpit inbox](http://127.0.0.1:8025)
3. Reduce **2 → 0**. Expect one **Out of stock** message per recipient. Restock to **7**, then adjust straight to **0**. Expect another out-of-stock alert for each recipient. Changing the minimum to **0** at zero stock produces no email. Stock in **1**, then remove it to verify the next out-of-stock alert at minimum zero.
4. To check checkout, set the product minimum to **3**, restock to **4**, and buy one unit as the synthetic customer. Expect one low-stock alert per recipient. Replay the same successful checkout request using the disposable Network procedure in the [order walkthrough](#manual-order-email-acceptance-with-mailpit). Verify the same order number and no additional alert. Cancel the order and confirm stock returns to **4** without another alert. Then clean up the disposable database and Mailpit as described in the order walkthrough.
