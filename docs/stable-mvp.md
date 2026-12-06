# Stable MVP checkpoint

Use this checklist with synthetic accounts and an approved disposable database. The [project README](../README.md) describes the system and links to the detailed feature and testing documentation.

The startup block below targets the original ten-migration MVP checkpoint. For the current disposable email setup, including migration eleven and loopback Mailpit, use the [email integration acceptance walkthrough](email-integration-acceptance.md).

## Start with a disposable database

Use Windows PowerShell, SQL Server Express LocalDB, `sqlcmd`, .NET 10 with EF CLI 10.0.15, Node.js 24.22.3, and npm 11.19.1. Run the following from the repository root in a dedicated API terminal. Use a trusted local HTTPS development certificate. If needed, trust it with `dotnet dev-certs https --trust` before starting.

```powershell
$smokeInstance = 'NexoraSmoke_' + [guid]::NewGuid().ToString('N').Substring(0, 12)
$smokeCatalog = $smokeInstance
$smokeServer = "(localdb)\$smokeInstance"
$smokeRoot = Join-Path ([IO.Path]::GetTempPath()) $smokeInstance
New-Item -ItemType Directory -Path $smokeRoot | Out-Null
SqlLocalDB.exe create $smokeInstance
if ($LASTEXITCODE -ne 0) { throw 'Could not create the disposable LocalDB instance.' }
SqlLocalDB.exe start $smokeInstance
if ($LASTEXITCODE -ne 0) { throw 'Could not start the disposable LocalDB instance.' }

$env:DOTNET_ENVIRONMENT = 'NexoraSmoke'
$env:ASPNETCORE_ENVIRONMENT = 'NexoraSmoke'
$env:ConnectionStrings__DefaultConnection = "Server=$smokeServer;Database=$smokeCatalog;Integrated Security=True;Encrypt=True;TrustServerCertificate=True"
$env:JwtSettings__Issuer = 'NexoraSmoke'
$env:JwtSettings__Audience = 'NexoraSmokeClient'
$env:JwtSettings__AccessTokenExpiryMinutes = '30'
$smokeKey = New-Object byte[] 32
$smokeRng = [Security.Cryptography.RandomNumberGenerator]::Create()
try { $smokeRng.GetBytes($smokeKey) } finally { $smokeRng.Dispose() }
$env:JwtSettings__Secret = [Convert]::ToBase64String($smokeKey)
[Array]::Clear($smokeKey, 0, $smokeKey.Length)

dotnet ef database update 20261206135515_AddUniquePrimaryProductImageIndex --project ECommerce.Infrastructure --startup-project ECommerce_API --context ApplicationDbContext -- --environment NexoraSmoke --contentRoot "$smokeRoot"
if ($LASTEXITCODE -ne 0) { throw 'Disposable migration failed.' }
Write-Output "Disposable instance and catalog: $smokeInstance"
dotnet run --project ECommerce_API --no-launch-profile -- --contentRoot "$smokeRoot" --urls https://localhost:7069
```

The empty content root and `NexoraSmoke` environment keep the test process off the normal development configuration and Admin seeder. The API seeds Identity roles on startup. The LocalDB certificate setting applies only to this disposable SQL connection. Open [API categories](https://localhost:7069/api/categories) to confirm HTTPS and the initial empty catalog. [LocalDB setup](https://learn.microsoft.com/en-us/sql/database-engine/configure-windows/sql-server-express-localdb?view=sql-server-ver16)

In a second terminal at the repository root, start the Angular development build.

```powershell
Set-Location ECommerce.Client
npm.cmd ci
npm.cmd start
```

Open [Nexora](http://localhost:4200). Use that exact origin for the API CORS policy. The browser can use [the development connectivity page](http://localhost:4200/dev/api-check) to check the public endpoint.

### Prepare synthetic staff and customer sessions

Register `nexora.admin@example.test` and `nexora.customer@example.test` through the storefront with different throwaway passwords. Both initially receive the Customer role. In SSMS, connect with Windows Authentication to the printed disposable `(localdb)\NexoraSmoke_...` instance, select the catalog with the same name, and confirm `SELECT DB_NAME()` returns that exact name. Run the following block **only in that disposable catalog** to make the first account staff-only. The stamp update invalidates its pre-promotion token.

```sql
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
IF DB_NAME() NOT LIKE N'NexoraSmoke[_]%'
BEGIN
    THROW 51011, 'Unexpected smoke catalog.', 1;
END;
DECLARE @userId int = (SELECT Id FROM dbo.AspNetUsers WHERE NormalizedEmail = N'NEXORA.ADMIN@EXAMPLE.TEST');
DECLARE @adminRole int = (SELECT Id FROM dbo.AspNetRoles WHERE NormalizedName = N'ADMIN');
DECLARE @customerRole int = (SELECT Id FROM dbo.AspNetRoles WHERE NormalizedName = N'CUSTOMER');
IF @userId IS NULL OR @adminRole IS NULL OR @customerRole IS NULL
BEGIN
    THROW 51012, 'Synthetic account or role missing.', 1;
END;

BEGIN TRANSACTION;
DELETE dbo.AspNetUserRoles WHERE UserId = @userId AND RoleId = @customerRole;
IF NOT EXISTS (SELECT 1 FROM dbo.AspNetUserRoles WHERE UserId = @userId AND RoleId = @adminRole)
    INSERT dbo.AspNetUserRoles (UserId, RoleId) VALUES (@userId, @adminRole);
UPDATE dbo.AspNetUsers SET SecurityStamp = CONVERT(nvarchar(36), NEWID()) WHERE Id = @userId;
COMMIT;
```

Sign in again in separate browser tabs or profiles for the two roles. After acceptance, stop Angular and the API. In the original API PowerShell session, drop only the named smoke catalog and remove its private instance. Closing that shell discards its process settings.

```powershell
if ($smokeInstance -notmatch '^NexoraSmoke_[a-f0-9]{12}$' -or $smokeCatalog -ne $smokeInstance) {
    throw 'Unexpected cleanup target.'
}
sqlcmd.exe -S $smokeServer -E -b -d master -Q "ALTER DATABASE [$smokeCatalog] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$smokeCatalog];"
if ($LASTEXITCODE -ne 0) { throw 'Disposable catalog cleanup failed.' }
SqlLocalDB.exe stop $smokeInstance
if ($LASTEXITCODE -ne 0) { throw 'Could not stop disposable instance.' }
SqlLocalDB.exe delete $smokeInstance
if ($LASTEXITCODE -ne 0) { throw 'Could not delete disposable instance.' }
Remove-Item -LiteralPath $smokeRoot
```

## Smoke checklist

| Area | Accept when |
| --- | --- |
| Registration and login | A new Customer opens the storefront and account page. Customer access to staff pages and staff-only access to the cart are denied. Duplicate registration is rejected. |
| Password change and JWT invalidation | Sign in as the same Customer in two tabs. Change the password under Account → Security. The old session in the second tab is rejected on its next protected request, and the new password works. [Authentication checks](authentication-security.md#manual-acceptance) |
| Staff products and categories | Create a root and child category. Reparent a category and verify the cycle guard. Create a product, edit it, and verify deactivation hides it from the public catalog. |
| Product images and inventory | Add two image URLs. Set the second as primary and remove it to verify replacement. Receive stock, make an adjustment, and verify the displayed quantity and movement history. |
| Automatic discounts | Activate a product or category discount inside its scheduled window. Verify the catalog, cart, and checkout show the same server-priced savings. |
| Cart and wishlist | Add and remove a saved item, change a cart quantity, and verify the badge and totals. Verify a product with sufficient stock still cannot exceed 100 units in the cart. |
| Shipping addresses | Create two addresses, select a default, then delete that default and verify replacement. Confirm the selected address in checkout. |
| Checkout and order placement | Open preview, confirm the displayed GEL total, and place a cash-on-delivery order. Verify one order, one stock deduction per line, an emptied cart, and the saved order snapshot. |
| Idempotent recovery | Use **Recover order** after an uncertain response or replay the original successful POST from the browser's network inspector with the same synthetic session and request. Compare the order ID, stock movements, and cart. [Recovery checks](checkout-reliability.md#angular-recovery-and-acceptance) |
| Fulfillment and cancellation | With separate orders, fulfill one through Delivered and confirm payment. Cancel another eligible unpaid order and verify one stock restoration. |
| Customer reviews and staff moderation | Confirm that an unfulfilled purchase is ineligible. Review the delivered product, then hide and restore the review from staff moderation. Verify the public review and rating summary update. |
| Dashboard | Verify paid sales, order status counts, and low-stock alerts reflect the synthetic orders and inventory actions. |
| Light and dark themes | Toggle themes and navigate across storefront and staff pages. Reload and verify the selected theme persists. |

## Production hosting

- Serve the Angular production build over HTTPS, with SPA fallback for frontend routes and same-origin `/api` routed to the ASP.NET Core API. The API currently allows `http://localhost:4200` for cross-origin development. A separate production frontend origin needs an explicit CORS policy.
- Supply `ConnectionStrings:DefaultConnection` and `JwtSettings:Issuer`, `Audience`, `AccessTokenExpiryMinutes`, and `Secret` from approved configuration. The signing secret must decode from Base64 to at least 32 bytes. Share a stable key and issuer/audience settings across API instances. Key rotation invalidates outstanding JWTs and unused checkout previews. Matching committed checkout requests remain replayable after signing in again. [Authentication security](authentication-security.md) · [Checkout recovery](checkout-reliability.md)
- Use a non-Development environment. Apply the schema before startup and provision the first staff account through an approved Identity administration procedure. The production startup seeds roles. Swagger and the Admin seeder are available in Development.
- For TLS termination or multiple instances, verify forwarding and rate-limit behavior before promotion. The API uses its connection IP and process-local counters. A deployment that relies on forwarded scheme or client IP needs trusted proxy configuration before HTTPS redirection and rate limiting. [Trusted proxy configuration](https://learn.microsoft.com/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0)

## Acceptance and open issues

Accept the checkpoint when the selected commit has green backend, Angular, and LocalDB CI jobs, the target has passed the [database upgrade checks](database-upgrade.md), and the smoke checklist has been signed off. All previously explicit audit regressions are now standard tests. [Audit evidence and test commands](../tests/README.md#audit-resolutions)

Phase 9.7.9A closed the category image URL release blocker. Create and update accept URLs up to 500 characters after trimming. Longer URLs return field-level HTTP 400 before persistence. Null and omitted images remain valid. The staff form already enforces the same limit. [Category image URL verification](../tests/README.md#phase-979a-category-image-url-validation)

For databases upgrading from before `PrepareOrderCheckout`, check for open legacy orders with payment method `0`. The migration uses that default and fulfillment requires a recognized payment method. Confirm the intended method before any reviewed data correction. [Database verification](database-upgrade.md#5-verify-before-enabling-writes)

Operational limits include per-tab JWT storage, process-local request limits, inventory writes without idempotency keys, and full inventory movement lists. This checkpoint predates Phase 10.1 email notifications. [Current email acceptance walkthrough](email-integration-acceptance.md)
