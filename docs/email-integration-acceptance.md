# Email integration acceptance

Run this walkthrough on Windows with synthetic accounts, a private LocalDB instance, and a loopback Mailpit inbox. It covers the nine Phase 10.1 notifications and the behavior of the transactional outbox. Record the commit, order and product IDs, and observed inbox counts as you go. [Reported acceptance results](#reported-manual-acceptance)

## 1. Create the disposable environment

Use PowerShell, SQL Server Express LocalDB, ODBC `sqlcmd.exe`, .NET 10 with EF CLI 10.0.15, Node.js 24.22.3 with npm 11.19.1, and a local Docker engine version 28 or newer. The API uses the trusted local HTTPS development certificate. If the browser does not trust it, run `dotnet dev-certs https --trust` and restart the browser. Run the following from the repository root in a dedicated **API terminal**. Keep that terminal open through cleanup. Stop any existing service on the listed ports using its own controls. [Docker loopback port publishing](https://docs.docker.com/engine/network/port-publishing/)

```powershell
$acceptanceRepo = (Get-Location).Path
if (-not (Test-Path -LiteralPath (Join-Path $acceptanceRepo 'ECommerce.slnx'))) {
    throw 'Run this from the Nexora repository root.'
}
if (Get-NetTCPConnection -State Listen -LocalPort 1025,8025,4200,7069 -ErrorAction SilentlyContinue) {
    throw 'A required loopback port is already in use.'
}

$acceptanceId = [guid]::NewGuid().ToString('N')
$acceptanceCatalog = "NexoraEmail_$acceptanceId"
$acceptanceServer = "(localdb)\$acceptanceCatalog"
$acceptanceRoot = Join-Path ([IO.Path]::GetTempPath()) $acceptanceCatalog
$acceptanceMailpit = 'nexora-email-acceptance'
$acceptanceLocalDbBefore = @(SqlLocalDB.exe info | Sort-Object)
if ($LASTEXITCODE -ne 0 -or $acceptanceLocalDbBefore -contains $acceptanceCatalog) {
    throw 'Could not establish a clean LocalDB baseline.'
}

docker run --detach --name $acceptanceMailpit --label "nexora.email-acceptance=$acceptanceId" -p 127.0.0.1:1025:1025 -p 127.0.0.1:8025:8025 -e MP_DATABASE=/tmp/nexora-acceptance.db axllent/mailpit:v1.34.1
if ($LASTEXITCODE -ne 0) { throw 'Could not create the dedicated Mailpit container.' }
docker port $acceptanceMailpit

New-Item -ItemType Directory -Path $acceptanceRoot -ErrorAction Stop | Out-Null
SqlLocalDB.exe create $acceptanceCatalog
if ($LASTEXITCODE -ne 0) { throw 'Could not create the private LocalDB instance.' }
SqlLocalDB.exe start $acceptanceCatalog
if ($LASTEXITCODE -ne 0) { throw 'Could not start the private LocalDB instance.' }
SqlLocalDB.exe info $acceptanceCatalog

$createAcceptanceCatalog = @"
IF DB_NAME() <> N'master' OR EXISTS (SELECT 1 FROM sys.databases WHERE database_id > 4)
    THROW 51010, 'Expected a fresh private LocalDB instance.', 1;
EXEC(N'CREATE DATABASE [$acceptanceCatalog]');
"@
sqlcmd.exe -S $acceptanceServer -d master -E -C -b -X -Q $createAcceptanceCatalog
if ($LASTEXITCODE -ne 0) { throw 'Private catalog creation failed.' }

$markAcceptanceCatalog = @"
IF DB_NAME() <> N'$acceptanceCatalog' THROW 51011, 'Unexpected catalog.', 1;
EXEC sys.sp_addextendedproperty @name=N'NexoraEmailAcceptance', @value=N'$acceptanceId';
"@
sqlcmd.exe -S $acceptanceServer -d $acceptanceCatalog -E -C -b -X -Q $markAcceptanceCatalog
if ($LASTEXITCODE -ne 0) { throw 'Could not mark the private catalog.' }

$acceptanceGuard = @"
IF DB_NAME() <> N'$acceptanceCatalog' OR NOT EXISTS (
    SELECT 1 FROM sys.extended_properties
    WHERE class = 0 AND major_id = 0 AND minor_id = 0
      AND name = N'NexoraEmailAcceptance' AND CONVERT(nvarchar(32), value) = N'$acceptanceId'
)
    THROW 51012, 'Unexpected acceptance catalog or ownership marker.', 1;
"@
function Invoke-AcceptanceSql([string]$Query) {
    sqlcmd.exe -S $acceptanceServer -d $acceptanceCatalog -E -C -b -X -Q "$acceptanceGuard
$Query"
    if ($LASTEXITCODE -ne 0) { throw 'Acceptance SQL failed. Check the target before continuing.' }
}

Invoke-AcceptanceSql "SELECT SERVERPROPERTY('ServerName') AS ServerName, DB_NAME() AS Catalog;"
```

Expect ports 1025 and 8025 on `127.0.0.1`. The container uses its own SQLite file so the inbox survives a stop/start. It has no relay or forwarding configuration. The LocalDB commands use Windows authentication and trust only the certificate of the private LocalDB test target. [Mailpit Docker options](https://mailpit.axllent.org/docs/install/docker/) · [SQL Server command-line options](https://learn.microsoft.com/en-us/sql/tools/sqlcmd/sqlcmd-utility)

## 2. Configure email and start the apps

Run this block **once** in the API terminal. It clears inherited settings for this test process, uses an empty content root, and sets a non-Development environment so the usual appsettings, User Secrets, and development Admin seeder stay out of this run. The two random keys live in this PowerShell process and its API child. For API restarts, rerun only `Start-AcceptanceApi`. Regenerating the outbox key would make existing queued payloads unreadable. Keep the terminal open and leave the key values out of shell history, files, and screenshots.

```powershell
$acceptanceSettings = '^(ASPNETCORE_|DOTNET_(ENVIRONMENT|CONTENTROOT|URLS)$|(?:DOTNET_)?(?:ConnectionStrings|JwtSettings|AuthenticationSecurity|Email|EmailOutbox|EmailTemplates|OrderNotifications|PasswordChangeNotifications|StaffNotifications|Kestrel|Logging)(?:__|:)|(?:CUSTOM|SQL|SQLAZURE|MYSQL|POSTGRESQL)CONNSTR_)'
foreach ($settingName in [Environment]::GetEnvironmentVariables('Process').Keys) {
    if ($settingName -match $acceptanceSettings) {
        [Environment]::SetEnvironmentVariable($settingName, $null, 'Process')
    }
}

function New-AcceptanceKey {
    $bytes = New-Object byte[] 32
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    try {
        $rng.GetBytes($bytes)
        [Convert]::ToBase64String($bytes)
    } finally {
        [Array]::Clear($bytes, 0, $bytes.Length)
        $rng.Dispose()
    }
}

$env:DOTNET_ENVIRONMENT = 'NexoraEmailAcceptance'
$env:ASPNETCORE_ENVIRONMENT = 'NexoraEmailAcceptance'
$acceptanceConnection = "Server=$acceptanceServer;Database=$acceptanceCatalog;Integrated Security=True;Encrypt=True;TrustServerCertificate=True"
$env:ConnectionStrings__DefaultConnection = $acceptanceConnection
$env:JwtSettings__Issuer = 'NexoraEmailAcceptance'
$env:JwtSettings__Audience = 'NexoraEmailAcceptanceBrowser'
$env:JwtSettings__AccessTokenExpiryMinutes = '30'
$env:JwtSettings__Secret = New-AcceptanceKey
$env:Logging__LogLevel__Default = 'Warning'
[Environment]::SetEnvironmentVariable('Logging__LogLevel__Microsoft.Hosting.Lifetime', 'Information', 'Process')

$env:Email__Enabled = 'true'
$env:Email__Host = '127.0.0.1'
$env:Email__Port = '1025'
$env:Email__UseAuthentication = 'false'
$env:Email__TlsMode = 'None'
$env:Email__SenderName = 'Nexora Acceptance'
$env:Email__SenderAddress = 'notifications@example.test'
$env:Email__ConnectionTimeoutSeconds = '5'
$env:Email__OperationTimeoutSeconds = '10'
$env:EmailOutbox__Enabled = 'true'
$env:EmailOutbox__EncryptionKey = New-AcceptanceKey
$env:EmailOutbox__PollIntervalSeconds = '1'
$env:EmailOutbox__LeaseSeconds = '60'
$env:EmailOutbox__MaxAttempts = '5'
$env:EmailOutbox__InitialRetrySeconds = '30'
$env:EmailOutbox__MaxRetrySeconds = '120'
$env:EmailTemplates__ApplicationBaseUrl = 'http://localhost:4200/'

$env:OrderNotifications__Enabled = 'true'
$env:PasswordChangeNotifications__Enabled = 'true'
$env:StaffNotifications__Enabled = 'true'
$env:StaffNotifications__NewOrderEnabled = 'true'
$env:StaffNotifications__LowStockEnabled = 'true'
$env:StaffNotifications__OutOfStockEnabled = 'true'
$env:StaffNotifications__Recipients__0 = 'ops@example.test'
$env:StaffNotifications__Recipients__1 = 'dispatch@example.test'
$env:StaffNotifications__Recipients__2 = ' OPS@example.test '
```

Apply the migrations to the marked catalog. The explicit connection also limits EF CLI to that catalog. The latest expected migration is `20261206181420_AddEmailOutbox`. [EF Core CLI database update](https://learn.microsoft.com/en-us/ef/core/cli/dotnet#dotnet-ef-database-update)

```powershell
Invoke-AcceptanceSql "SELECT DB_NAME() AS Catalog;"
dotnet ef database update 20261206181420_AddEmailOutbox --project ECommerce.Infrastructure --startup-project ECommerce_API --context ApplicationDbContext --connection "$acceptanceConnection" -- --environment NexoraEmailAcceptance --contentRoot "$acceptanceRoot" --ConnectionStrings:DefaultConnection "$acceptanceConnection"
if ($LASTEXITCODE -ne 0) { throw 'Disposable migration failed.' }

Invoke-AcceptanceSql @'
IF (SELECT COUNT(*) FROM dbo.__EFMigrationsHistory) <> 11
   OR (SELECT MAX(MigrationId) FROM dbo.__EFMigrationsHistory) <> N'20261206181420_AddEmailOutbox'
   OR OBJECT_ID(N'dbo.OutboxMessages', N'U') IS NULL
    THROW 51013, 'Unexpected migration history or missing outbox table.', 1;
SELECT MigrationId FROM dbo.__EFMigrationsHistory ORDER BY MigrationId;
'@

function Start-AcceptanceApi {
    if ($env:Email__Host -cne '127.0.0.1' -or $env:Email__Port -cne '1025' -or $env:Email__UseAuthentication -cne 'false') {
        throw 'Expected the loopback Mailpit configuration.'
    }
    Invoke-AcceptanceSql "SELECT DB_NAME() AS Catalog;"
    dotnet run --project (Join-Path $acceptanceRepo 'ECommerce_API') -c Release --no-launch-profile -- --contentRoot "$acceptanceRoot" --urls https://localhost:7069 --ConnectionStrings:DefaultConnection "$acceptanceConnection"
}
Start-AcceptanceApi
```

Open [API categories](https://localhost:7069/api/categories) and check that the catalog is empty. From a second terminal at the repository root, start Angular.

```powershell
Set-Location ECommerce.Client
npm.cmd ci
npm.cmd start -- --host localhost --port 4200
```

Open [Nexora](http://localhost:4200) and [Mailpit](http://127.0.0.1:8025). Keep the storefront on `localhost:4200`, which matches the API's CORS origin.

## 3. Prepare the accounts

Use separate disposable browser profiles for staff and customer. Register these accounts at [Create an account](http://localhost:4200/register) with different synthetic passwords. Use an additional customer profile for the unconfirmed account or sign out between customers.

| Address | Acceptance role |
| --- | --- |
| `nexora.staff@example.test` | Staff, promoted below |
| `nexora.shopper@example.test` | Confirmed shopper |
| `nexora.unconfirmed@example.test` | Unconfirmed control shopper |

Stop the API with **Ctrl+C** in its own terminal. The existing role seeder has created the roles. Run the following only through the guarded helper in that terminal to simulate confirmation of the test shopper and promote the synthetic staff account. This is test setup for the marked catalog.

```powershell
Invoke-AcceptanceSql @'
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET NUMERIC_ROUNDABORT OFF;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @staff int = (SELECT Id FROM dbo.AspNetUsers WHERE NormalizedEmail = N'NEXORA.STAFF@EXAMPLE.TEST');
DECLARE @shopper int = (SELECT Id FROM dbo.AspNetUsers WHERE NormalizedEmail = N'NEXORA.SHOPPER@EXAMPLE.TEST');
DECLARE @unconfirmed int = (SELECT Id FROM dbo.AspNetUsers WHERE NormalizedEmail = N'NEXORA.UNCONFIRMED@EXAMPLE.TEST');
DECLARE @adminRole int = (SELECT Id FROM dbo.AspNetRoles WHERE NormalizedName = N'ADMIN');
DECLARE @customerRole int = (SELECT Id FROM dbo.AspNetRoles WHERE NormalizedName = N'CUSTOMER');
IF @staff IS NULL OR @shopper IS NULL OR @unconfirmed IS NULL OR @adminRole IS NULL OR @customerRole IS NULL
    THROW 51014, 'Expected the three synthetic accounts and seeded roles.', 1;
DELETE dbo.AspNetUserRoles WHERE UserId = @staff AND RoleId = @customerRole;
IF NOT EXISTS (SELECT 1 FROM dbo.AspNetUserRoles WHERE UserId = @staff AND RoleId = @adminRole)
    INSERT dbo.AspNetUserRoles (UserId, RoleId) VALUES (@staff, @adminRole);
UPDATE dbo.AspNetUsers SET SecurityStamp = CONVERT(nvarchar(36), NEWID()) WHERE Id = @staff;
UPDATE dbo.AspNetUsers SET EmailConfirmed = 1 WHERE Id = @shopper;
UPDATE dbo.AspNetUsers SET EmailConfirmed = 0 WHERE Id = @unconfirmed;
COMMIT;
'@
Start-AcceptanceApi
```

Sign out and sign in again in the staff profile, then open [Staff orders](http://localhost:4200/staff/orders). The customer profiles should only have storefront access. The two staff inbox addresses are delivery destinations from configuration. The duplicate with whitespace and different case should yield just one delivery to `ops@example.test` per staff event.

## 4. Observe all nine notification types

### Place and fulfill an order

1. As staff, create a category and an active product named **Acceptance order item** from the staff catalog. Price it at **25.00 GEL**, set minimum stock to **2**, and use **Stock in** on its inventory page to add **20** units. Create an active product-level discount of **5.00 GEL** per unit with a window that includes the current time. Keep this product separate from the stock-alert products below.
2. As the confirmed shopper, add two units, create a synthetic shipping address, and review [Checkout](http://localhost:4200/checkout). Open DevTools Network and enable **Preserve log** before placing the order. Verify **50.00 GEL** subtotal, **10.00 GEL** discount, and **40.00 GEL** total before clicking **Place order** with Cash on Delivery. Record the displayed order ID `N`. Check that the cart emptied and the staff inventory ledger shows one deduction of two units.
3. Before leaving the same customer browser profile, find its successful `POST /api/orders` in browser DevTools Network. Right-click and choose **Edit and resend as fetch**, then press Enter without editing the request. The request includes the synthetic bearer token, idempotency key, and confirmation token. Keep it in that disposable browser session and leave these values out of notes or screenshots. Expect HTTP 201 with the original order ID, no second stock deduction, and no more Mailpit messages for `N`. [Chrome DevTools request replay controls](https://developer.chrome.com/docs/devtools/network/reference/)
4. In the staff profile open `http://localhost:4200/staff/orders/N`. Use **Confirm order**, **Start processing**, **Mark as shipped**, and **Mark as delivered**, confirming each dialog. At delivery confirm payment was received. Wait for each expected message before the next action. **Start processing** should leave the inbox count unchanged.

### Cancel a separate order

Place another order from the confirmed shopper and record its ID `C`. It gets the normal placement emails. Leave it pending and use **Cancel order** then **Confirm cancellation** in the customer's order details. Check that the stock is restored exactly once and only the customer receives the cancellation email. To exercise the staff cancellation path as well, place another pending order and cancel that one from staff order details. The recipient remains the customer.

### Change a password

Sign in as the confirmed shopper in two separate browser tabs, with a successful sign-in in each. Open [Account security](http://localhost:4200/account/security) in one tab. Submit the form once with a wrong current password and a valid new password. Verify the error, continued access with the old session, and no alert. Change the password successfully and check the inbox. Reload the other tab's protected page to verify its old JWT is rejected. Sign in with the new password. A second successful change should produce a second alert. The message should contain the security guidance and account link, with no passwords, JWTs, or security stamps.

### Cross the stock thresholds

1. Create an active product named **Acceptance stock item** with minimum stock **3**. Record its product ID `P`. At `http://localhost:4200/staff/inventory/P`, stock in **7** units. Product creation and opening stock should leave the inbox unchanged.
2. Reduce stock **7 → 4 → 3 → 2**. Expect a low-stock alert only for **4 → 3**. Then reduce **2 → 0** and check for an out-of-stock alert.
3. Restock **0 → 7**, then adjust directly **7 → 0**. Expect only the out-of-stock alert on depletion. Restocking is silent. Stock in **4**, change the product minimum to **5**, and verify the threshold edit produces no email.
4. Set the minimum to **0**. Reduce **4 → 1 → 0** and expect only an out-of-stock alert at zero. Stock in one unit and remove it to confirm that a later depletion sends a new alert.

### Expected messages

Each row below is one notification type. Counts are per qualifying event. Match current order and product IDs in Mailpit rather than clearing the inbox between steps.

| Event | Mailpit subject | Expected recipient and count | Action path |
| --- | --- | --- | --- |
| Customer placement | `Order #N placed` | One to the confirmed shopper | `/orders/N` |
| Customer confirmation | `Order #N confirmed` | One to the confirmed shopper | `/orders/N` |
| Customer shipment | `Order #N shipped` | One to the confirmed shopper | `/orders/N` |
| Customer delivery | `Order #N delivered` | One to the confirmed shopper | `/orders/N` |
| Customer cancellation | `Order #C cancelled` | One to the confirmed shopper | `/orders/C` |
| Password change | `Your Nexora password changed` | One to the confirmed account owner | `/account/security` |
| Staff new order | `New order #N` | Two, one to each distinct configured staff address | `/staff/orders/N` |
| Staff low stock | `Low stock for product #P` | Two, one to each distinct configured staff address | `/staff/inventory/P` |
| Staff out of stock | `Out of stock for product #P` | Two, one to each distinct configured staff address | `/staff/inventory/P` |

Open at least one message of each type in Mailpit. Check the branded HTML view and the plain-text view. In the raw source, confirm one `multipart/alternative` with both `text/plain` and `text/html`. Confirm that every action URL uses `http://localhost:4200`. Open customer order links as the owner and try the same link as the other customer. Open staff links as staff and try them as a customer. The unauthorized profiles must be denied access. The password email's link should lead to account security after signing in if the previous session was revoked. [Mailpit message views](https://mailpit.axllent.org/docs/)

Check the snapshot values and the applied discount in the placement email. In the staff order email, verify the item count, GEL total, order status, and payment method and status at placement. It should omit the customer's contact and shipping data. Stock emails should show the product ID and name and the exact previous, current, and minimum quantities for that movement.

## 5. Check eligibility, switches, and SMTP recovery

### Independent eligibility and disabled delivery

1. As the unconfirmed customer, place one order using **Acceptance order item**, with enough stock to stay above the minimum. Expect the two staff placement emails and no customer placement email. This control shopper should still be able to use checkout.
2. Stop the API. In the same terminal set `$env:StaffNotifications__NewOrderEnabled = 'false'` and run `Start-AcceptanceApi`. Place a new order as the confirmed shopper. Expect the customer placement email only. Leave the low-stock and out-of-stock switches enabled.
3. After the existing queue has drained, stop the API again. In the original terminal run the first block below. Place a new order as the confirmed shopper with DevTools Network recording and note its ID. Checkout must succeed and Mailpit must receive no new message for that order. Stop the API, run the second block, then wait several polls and replay that same request. There should still be no email for its placement. A fresh checkout should resume normal delivery.

```powershell
$env:StaffNotifications__NewOrderEnabled = 'true'
$env:EmailOutbox__Enabled = 'false'
Start-AcceptanceApi
```

```powershell
$env:EmailOutbox__Enabled = 'true'
Start-AcceptanceApi
```

Disabling a notification type skips new events of that type. Previously queued mail can still deliver while the worker and SMTP are enabled. Disabling Outbox or SMTP stops claims and skips new notification enqueueing for these integrations. Restart the API after changing flags.

### Interrupt and restore Mailpit

1. As staff, create **Acceptance retry item** with minimum stock **1** and stock in **2** units. Verify the previous queue has drained. Keep the API and storefront running. In a third PowerShell terminal, stop the Mailpit container created in step 1. Verify the localhost SMTP port is closed before making the stock change.

   ```powershell
   docker stop nexora-email-acceptance
   if ($LASTEXITCODE -ne 0 -or (Test-NetConnection 127.0.0.1 -Port 1025 -InformationLevel Quiet -WarningAction SilentlyContinue)) {
       throw 'Expected the acceptance SMTP port to be closed.'
   }
   ```

2. Adjust the retry item **2 → 0**. Verify that the inventory view shows zero and records the movement. Wait for the API log to show two failed SMTP attempts, one for each staff recipient, as `smtp-delivery-failed` or `smtp-timeout`. Stop the API within the retry window to preserve the rows. In the **original API terminal**, use the guarded SQL helper to inspect row metadata only.

   ```powershell
   $acceptanceOutboxStatus = @'
   SELECT TOP (12) Id,
       CASE Status WHEN 0 THEN 'Pending' WHEN 1 THEN 'Processing' WHEN 2 THEN 'Sent' WHEN 3 THEN 'Failed' END AS DeliveryStatus,
       AttemptCount, LastFailure, AvailableAtUtc, FinishedAtUtc,
       CASE WHEN ProtectedPayload IS NULL THEN 0 ELSE 1 END AS HasProtectedPayload
   FROM dbo.OutboxMessages
   ORDER BY CreatedAtUtc DESC, Id;
   '@
   Invoke-AcceptanceSql $acceptanceOutboxStatus
   ```

   Record the two latest row IDs. Expect `Pending`, at least one attempt, a sanitized failure code, and `HasProtectedPayload = 1`. If shutdown interrupted an in-flight attempt, it may remain `Processing` until its 60-second lease expires. If either row reached `Failed`, restore Mailpit and repeat with a fresh restock and depletion. Terminal rows are not retried.

3. Restart Mailpit, then restart the API in the original terminal. Preserve the existing key and catalog. Wait until the scheduled retry or lease expiry. In Mailpit, expect one **Out of stock** message per staff recipient for the same product, with no second stock movement. Stop the API and rerun the same SQL helper to verify those two row IDs are `Sent` with more than one attempt and `HasProtectedPayload = 0`.

   ```powershell
   docker start $acceptanceMailpit
   if ($LASTEXITCODE -ne 0) { throw 'Could not restart the acceptance Mailpit container.' }
   Start-AcceptanceApi
   # Stop the API with Ctrl+C after the two messages arrive, then run this line.
   Invoke-AcceptanceSql $acceptanceOutboxStatus
   ```

The forced outage occurs before SMTP accepts the messages. The outbox is at least once. An interruption after SMTP accepts a message but before the worker records it can still produce a duplicate delivery.

## 6. Shut down and clean up

Stop Angular and the API with **Ctrl+C** in their respective terminals and close the disposable browser profiles. Run this block in the original API terminal. It checks the generated names and ownership markers before dropping the catalog or removing the container. The pre-run LocalDB inventory should match after cleanup.

```powershell
if ($acceptanceCatalog -cne "NexoraEmail_$acceptanceId" -or $acceptanceId -cnotmatch '^[0-9a-f]{32}$' -or
    $acceptanceServer -cne "(localdb)\$acceptanceCatalog" -or $acceptanceMailpit -cne 'nexora-email-acceptance') {
    throw 'Unexpected cleanup target.'
}
$container = docker inspect $acceptanceMailpit | ConvertFrom-Json | Select-Object -First 1
if ($LASTEXITCODE -ne 0 -or $container.Config.Labels.'nexora.email-acceptance' -cne $acceptanceId) {
    throw 'Unexpected Mailpit container ownership.'
}

Invoke-AcceptanceSql "USE [master]; ALTER DATABASE [$acceptanceCatalog] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$acceptanceCatalog];"
SqlLocalDB.exe stop $acceptanceCatalog
if ($LASTEXITCODE -ne 0) { throw 'Could not stop the acceptance LocalDB instance.' }
SqlLocalDB.exe delete $acceptanceCatalog
if ($LASTEXITCODE -ne 0) { throw 'Could not delete the acceptance LocalDB instance.' }
$acceptanceLocalDbAfter = @(SqlLocalDB.exe info | Sort-Object)
if ($LASTEXITCODE -ne 0 -or (($acceptanceLocalDbBefore -join [Environment]::NewLine) -ne ($acceptanceLocalDbAfter -join [Environment]::NewLine))) {
    throw 'The LocalDB instance inventory differs from the pre-run list.'
}

if ($container.State.Running) {
    docker stop $acceptanceMailpit
    if ($LASTEXITCODE -ne 0) { throw 'Could not stop acceptance Mailpit.' }
}
docker rm $acceptanceMailpit
if ($LASTEXITCODE -ne 0) { throw 'Could not remove acceptance Mailpit.' }

$expectedRoot = Join-Path ([IO.Path]::GetTempPath()) $acceptanceCatalog
if ($acceptanceRoot -cne $expectedRoot -or @(Get-ChildItem -LiteralPath $acceptanceRoot -Force).Count -ne 0) {
    throw 'Check the temporary content root before removing it.'
}
Remove-Item -LiteralPath $acceptanceRoot -ErrorAction Stop
Remove-Item Env:\JwtSettings__Secret, Env:\EmailOutbox__EncryptionKey
```

Close the API terminal to discard the remaining process settings. Mark the walkthrough complete only after the nine message types, replay and disabled controls, SMTP recovery, and disposable cleanup have been observed.

## Reported manual acceptance

The operator reported all nine types through Angular, the real API, disposable LocalDB, the Outbox worker, MailKit, and loopback Mailpit. This includes order cancellation through both customer and staff, as well as password change and the three staff notification types.

- A confirmed checkout produced one customer email and two distinct staff emails from three configured address entries. Processing produced no additional message. The unconfirmed shopper could check out and only the staff emails were sent. Checkout replay produced no duplicates.
- Low-stock alerts appeared on threshold crossings and did not repeat within the same range. Direct depletion produced out-of-stock alerts only. Restocking was silent and allowed subsequent alerts.
- Inventory operations succeeded while Mailpit was unavailable. Queued messages delivered automatically after Mailpit returned.
- During account setup, ODBC `sqlcmd` returned SQL Server error 1934 on an update with `QUOTED_IDENTIFIER` off. The session settings in step 3 resolved the filtered-index requirements, and the synthetic staff account then opened the staff dashboard.
- The operator reported applying all eleven migrations, running the API in `NexoraEmailAcceptance` and Angular on `localhost:4200`, and completing disposable cleanup. The run used synthetic addresses. Real delivery and the regular development database were outside the run.

The disabled-notification walkthrough was performed, but its individual outcomes were not separately recorded. Exhaustive HTML/plain-text fields, raw MIME, unauthorized link checks, JWT revocation checks, and encryption metadata are also not separately recorded.
