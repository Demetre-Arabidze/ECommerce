# Development database upgrade

Run these steps manually against the approved development catalog. Stop applications and other writers that use it until verification is complete. Use an account authorized for schema changes and backups. The disposable catalog in the [smoke-test guide](stable-mvp.md#start-with-a-disposable-database) is a separate target.

The migration command and checks on this page target the original ten-migration MVP checkpoint. Running the pinned command below against a catalog that already has `AddEmailOutbox` would downgrade it and drop `OutboxMessages`. Phase 10.1 email acceptance uses a separate disposable catalog with all eleven migrations. [Email integration acceptance walkthrough](email-integration-acceptance.md)

## Migration order

| Migration ID | Effect |
| --- | --- |
| `20261114125446_InitialCreate` | Baseline Identity and commerce tables, keys, checks, and indexes |
| `20261122203317_AddStockMovements` | Historical empty migration retained in the sequence |
| `20261122204751_DiagnosePendingChanges` | Creates the stock movement ledger and its index |
| `20261126183234_AddCartUpdatedAt` | Adds the cart update timestamp |
| `20261127171547_AddUniqueDefaultAddressIndex` | Adds filtered uniqueness for default addresses |
| `20261128110551_PrepareOrderCheckout` | Adds payment method, order browsing index, and order amount checks |
| `20261129232258_AddProductReviewModeration` | Adds review visibility and its index |
| `20261130150632_AddOrderDiscountSnapshots` | Adds discount snapshots and amount checks |
| `20261206005215_AddCheckoutIdempotency` | Adds nullable checkout identity fields, a filtered unique customer/key index, and the identity check |
| `20261206135515_AddUniquePrimaryProductImageIndex` | Rejects duplicate primaries with SQL error 51001 before adding the filtered unique index |

The checkout migration leaves older orders with null checkout identity fields and preserves their snapshots. The primary-image migration preserves all image rows. [Checkout identity details](checkout-reliability.md#schema-and-manual-migration) · [Primary-image integrity tests](../tests/README.md#phase-977d-primary-image-integrity)

## 1. Confirm the target and migration history

1. Connect in SSMS to the server and catalog approved for the upgrade. Select the catalog in the query window.
2. Run the following query. Compare the resolved SQL Server name and database with the approved pair. For LocalDB, the resolved server name can differ from the `(localdb)\InstanceName` connection alias. Use `SqlLocalDB.exe info <instance-name>` to confirm the instance you selected.

```sql
SELECT CONVERT(nvarchar(128), SERVERPROPERTY('ServerName')) AS ResolvedServer,
       DB_NAME() AS DatabaseName, ORIGINAL_LOGIN() AS LoginName;

SELECT MigrationId, ProductVersion
FROM dbo.__EFMigrationsHistory
ORDER BY MigrationId;
```

The applied IDs must be an ordered prefix of the table above. A populated catalog with missing EF history or unexpected migration IDs needs investigation before proceeding. If the latest ID is `20261130150632_AddOrderDiscountSnapshots`, the checkout and primary-image migrations are pending.

## 2. Back up the confirmed catalog

Replace the three placeholders with the resolved server name, catalog name, and a **new absolute backup path on the SQL Server machine**. Run this in the same query window. The SQL Server service account needs write access to the backup directory. Keep the backup outside the repository.

```sql
DECLARE @expectedServer nvarchar(128) = N'APPROVED_RESOLVED_SQL_SERVER';
DECLARE @expectedDatabase sysname = N'APPROVED_DEVELOPMENT_DATABASE';
DECLARE @backupPath nvarchar(4000) = N'C:\ApprovedBackups\Nexora-before-MVP-YYYYMMDD-HHMM.bak';

IF CONVERT(nvarchar(128), SERVERPROPERTY('ServerName')) <> @expectedServer
    OR DB_NAME() <> @expectedDatabase
    THROW 51010, 'Unexpected backup target.', 1;

BACKUP DATABASE @expectedDatabase TO DISK = @backupPath WITH COPY_ONLY, CHECKSUM, STATS = 10;
RESTORE VERIFYONLY FROM DISK = @backupPath WITH CHECKSUM;
```

Keep the verified backup through acceptance. [Full database backup and permissions](https://learn.microsoft.com/en-us/sql/relational-databases/backup-restore/create-a-full-database-backup-sql-server?view=sql-server-ver16)

## 3. Check data before upgrading

Run this against the confirmed catalog. The duplicate queries must return zero rows for the corresponding pending index migrations. Record the three row counts for comparison while writes are paused.

```sql
SELECT ProductId, COUNT_BIG(*) AS PrimaryCount
FROM dbo.ProductImages WHERE IsPrimary = 1
GROUP BY ProductId HAVING COUNT_BIG(*) > 1;

SELECT UserId, COUNT_BIG(*) AS DefaultCount
FROM dbo.Addresses WHERE IsDefault = 1
GROUP BY UserId HAVING COUNT_BIG(*) > 1;

SELECT N'Orders' AS DataSet, COUNT_BIG(*) AS RowCount FROM dbo.Orders
UNION ALL SELECT N'OrderItems', COUNT_BIG(*) FROM dbo.OrderItems
UNION ALL SELECT N'ProductImages', COUNT_BIG(*) FROM dbo.ProductImages;
```

If duplicate primaries exist, review the affected image IDs, pick the intended primary for each product, and clear the other flags in a separately reviewed transaction. Preserve the image rows and repeat the check. Apply the same review to duplicate defaults if the default-address migration is pending. If `PrepareOrderCheckout` is pending, review legacy rows for negative order amounts and order items whose unit price is negative or whose total differs from unit price multiplied by quantity.

## 4. Apply pending migrations

Use .NET 10 and EF CLI 10.0.15 from the repository root in a dedicated PowerShell session. Use the confirmed server alias and catalog. The example uses Windows integrated authentication and validates the SQL Server certificate. Set `TrustServerCertificate=True` only for an explicitly approved local LocalDB instance. For a target using another authentication method, inject the approved connection string through your secure configuration provider.

```powershell
$targetServer = 'APPROVED_SQL_SERVER_CONNECTION_NAME'
$targetCatalog = 'APPROVED_DEVELOPMENT_DATABASE'
$env:ConnectionStrings__DefaultConnection = "Server=$targetServer;Database=$targetCatalog;Integrated Security=True;Encrypt=True;TrustServerCertificate=False"
$env:DOTNET_ENVIRONMENT = 'NexoraUpgrade'
$env:ASPNETCORE_ENVIRONMENT = 'NexoraUpgrade'
$env:JwtSettings__Issuer = 'NexoraUpgrade'
$env:JwtSettings__Audience = 'NexoraUpgrade'
$env:JwtSettings__AccessTokenExpiryMinutes = '30'
$upgradeKey = New-Object byte[] 32
$upgradeRng = [Security.Cryptography.RandomNumberGenerator]::Create()
try { $upgradeRng.GetBytes($upgradeKey) } finally { $upgradeRng.Dispose() }
$env:JwtSettings__Secret = [Convert]::ToBase64String($upgradeKey)
[Array]::Clear($upgradeKey, 0, $upgradeKey.Length)
$upgradeRoot = Join-Path ([IO.Path]::GetTempPath()) ('NexoraUpgrade_' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $upgradeRoot | Out-Null

dotnet ef migrations list --project ECommerce.Infrastructure --startup-project ECommerce_API --context ApplicationDbContext -- --environment NexoraUpgrade --contentRoot "$upgradeRoot"
```

Compare the applied and pending IDs to your SSMS check before running the update in that same shell. The empty content root and separate environment keep the API's normal configuration out of the migration invocation. The synthetic signing key is only for design-time startup. [EF Core CLI options](https://learn.microsoft.com/en-us/ef/core/cli/dotnet)

```powershell
dotnet ef database update 20261206135515_AddUniquePrimaryProductImageIndex --project ECommerce.Infrastructure --startup-project ECommerce_API --context ApplicationDbContext -- --environment NexoraUpgrade --contentRoot "$upgradeRoot"
if ($LASTEXITCODE -ne 0) { throw 'Migration failed. Verify the target and migration history before restarting the API.' }
```

If a migration fails, capture the error and reread the migration history. Earlier successful migrations may already be committed. Correct the cause or restore the verified backup under the approved recovery procedure.

## 5. Verify before enabling writes

Reconnect to the same server and catalog. Rerun the target, history, duplicate, and row-count checks. Expect all ten IDs, zero duplicate primaries and defaults, and the same order, item, and image counts. Then confirm the following schema markers.

```sql
SELECT i.name, i.is_unique, i.is_disabled, i.filter_definition
FROM sys.indexes AS i
WHERE (i.object_id = OBJECT_ID(N'dbo.Orders') AND i.name = N'IX_Orders_UserId_CheckoutKey')
   OR (i.object_id = OBJECT_ID(N'dbo.ProductImages') AND i.name = N'UX_ProductImages_PrimaryPerProduct')
   OR (i.object_id = OBJECT_ID(N'dbo.Addresses') AND i.name = N'IX_Addresses_UserId_IsDefault');

SELECT name, is_disabled, is_not_trusted
FROM sys.check_constraints
WHERE parent_object_id = OBJECT_ID(N'dbo.Orders') AND name = N'CK_Orders_CheckoutIdentity';

SELECT name, TYPE_NAME(user_type_id) AS SqlType, max_length, is_nullable
FROM sys.columns
WHERE object_id = OBJECT_ID(N'dbo.Orders')
  AND name IN (N'CheckoutKey', N'CheckoutRequestFingerprint');
```

Expect three enabled, unique, filtered indexes, one enabled and trusted check constraint, and nullable checkout columns of types `uniqueidentifier` and `char(64)`.

For catalogs upgraded from before `PrepareOrderCheckout`, check for open legacy orders that inherited payment method `0` before resuming fulfillment. Confirm the intended payment method for each result before making a reviewed correction. The migration cannot infer it.

```sql
SELECT Id, Status, PaymentMethod
FROM dbo.Orders
WHERE Status IN (1, 2, 3, 4) AND PaymentMethod = 0;
```

Remove the temporary empty content root with `Remove-Item -LiteralPath $upgradeRoot` in the upgrade shell, then close the shell to discard its process settings. Start the API with the approved runtime configuration and run the [acceptance checks](stable-mvp.md#smoke-checklist) using a disposable or separately approved test catalog.
