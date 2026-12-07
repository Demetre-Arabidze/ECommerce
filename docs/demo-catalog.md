# Nexora demo catalog

The demo catalog adds six parent categories, 24 subcategories, and 72 electronics products, with three products per subcategory. It includes 66 active products and six inactive ones. Prices are illustrative GEL amounts, and descriptions are demo copy. The model names include discontinued products. [Lenovo ThinkCentre M70q Gen 4](https://psref.lenovo.com/Product/ThinkCentre/ThinkCentre_M70q_Gen_4) · [HyperX ChargePlay Duo for PS5](https://uk.hyperx.com/products/hyperx-chargeplay-duo-ps5-controller-charging-station?variant=42076299919516)

The base command creates products with stock zero. Separate commands add opening inventory, specifications, example discounts, and any approved local demo images.

## Persistent presentation database

Run these steps manually on Windows from the repository root. Use SQL Server Express LocalDB, ODBC `sqlcmd.exe`, .NET 10 with EF CLI 10.0.15, and the project's Node.js and npm versions. The setup puts the `NexoraDemo` database in a private LocalDB instance also named `NexoraDemo`. It leaves the original development database and project User Secrets in place. [LocalDB command reference](https://learn.microsoft.com/en-us/sql/tools/sqllocaldb-utility)

### 1. Select and verify the presentation target

Start a dedicated PowerShell terminal. Run this block on first setup and again in a new terminal when returning to the presentation. The instance and catalog together identify the target. The read-only verification function also checks a database marker created in step 2.

```powershell
if (-not (Test-Path -LiteralPath 'ECommerce.slnx' -PathType Leaf)) {
    throw 'Run this from the Nexora repository root.'
}
$demoInstance = 'NexoraDemo'
$demoCatalog = 'NexoraDemo'
$demoServer = "(localdb)\$demoInstance"
$demoRoot = Join-Path $env:LOCALAPPDATA 'Nexora\Presentation'
$demoConfigRoot = Join-Path $demoRoot 'config'
$demoConnection = "Server=$demoServer;Database=$demoCatalog;Integrated Security=True;Encrypt=True;TrustServerCertificate=True"
$demoLatestMigration = '20261206181420_AddEmailOutbox'
$demoEmailOff = @(
    'Email:Enabled', 'EmailOutbox:Enabled', 'OrderNotifications:Enabled',
    'PasswordChangeNotifications:Enabled', 'StaffNotifications:Enabled',
    'StaffNotifications:NewOrderEnabled', 'StaffNotifications:LowStockEnabled',
    'StaffNotifications:OutOfStockEnabled'
)
$demoMailArgs = @($demoEmailOff | ForEach-Object { "--$_=false" })

$demoJwtBytes = New-Object byte[] 32
$demoRng = [Security.Cryptography.RandomNumberGenerator]::Create()
try {
    $demoRng.GetBytes($demoJwtBytes)
    $env:JwtSettings__Secret = [Convert]::ToBase64String($demoJwtBytes)
} finally {
    $demoRng.Dispose()
    [Array]::Clear($demoJwtBytes, 0, $demoJwtBytes.Length)
}

$demoGuard = @'
IF DB_NAME() <> N'NexoraDemo' OR ISNULL(CONVERT(int, SERVERPROPERTY('IsLocalDB')), 0) <> 1
    OR NOT EXISTS (
        SELECT 1 FROM sys.extended_properties
        WHERE class = 0 AND name = N'NexoraPresentation'
          AND CONVERT(nvarchar(40), value) = N'NexoraDemo'
    )
    THROW 51020, 'Expected the marked presentation LocalDB database.', 1;
'@

function Invoke-NexoraDemoSql([string]$Query) {
    sqlcmd.exe -S $demoServer -d $demoCatalog -E -C -b -X -x -Q "$demoGuard`n$Query"
    if ($LASTEXITCODE -ne 0) { throw 'Presentation SQL failed. Check the target before continuing.' }
}

$demoVerify = @"
IF (SELECT COUNT(*) FROM dbo.__EFMigrationsHistory) <> 11
    OR (SELECT MAX(MigrationId) FROM dbo.__EFMigrationsHistory) <> N'$demoLatestMigration'
    THROW 51021, 'Expected all eleven presentation migrations.', 1;
SELECT SERVERPROPERTY('ServerName') AS ServerName, SERVERPROPERTY('IsLocalDB') AS IsLocalDB, DB_NAME() AS Catalog;
SELECT MigrationId FROM dbo.__EFMigrationsHistory ORDER BY MigrationId;
"@
```

### 2. Create the private instance and database once

If the instance already exists from a previous setup, use `SqlLocalDB.exe info NexoraDemo` and `Invoke-NexoraDemoSql $demoVerify` to verify it, then resume at the required step. If verification fails, inspect the target before proceeding. The creation block stops when a named instance already exists.

```powershell
$demoInstances = @(SqlLocalDB.exe info)
if ($LASTEXITCODE -ne 0 -or $demoInstances -contains $demoInstance) {
    throw 'The instance already exists or LocalDB could not list instances.'
}
if ((Read-Host "Type $demoServer/$demoCatalog to create the presentation database") -cne "$demoServer/$demoCatalog") {
    throw 'Creation cancelled.'
}
SqlLocalDB.exe create $demoInstance -s
if ($LASTEXITCODE -ne 0) { throw 'Could not create and start the private instance.' }
SqlLocalDB.exe info $demoInstance
if ($LASTEXITCODE -ne 0) { throw 'Could not verify the private instance.' }

$demoCreate = @'
IF DB_NAME() <> N'master' OR ISNULL(CONVERT(int, SERVERPROPERTY('IsLocalDB')), 0) <> 1
    OR EXISTS (SELECT 1 FROM sys.databases WHERE database_id > 4)
    THROW 51022, 'Expected a fresh private LocalDB instance.', 1;
EXEC(N'CREATE DATABASE [NexoraDemo]');
'@
sqlcmd.exe -S $demoServer -d master -E -C -b -X -x -Q $demoCreate
if ($LASTEXITCODE -ne 0) { throw 'Could not create NexoraDemo.' }

$demoMark = @'
IF DB_NAME() <> N'NexoraDemo' OR ISNULL(CONVERT(int, SERVERPROPERTY('IsLocalDB')), 0) <> 1
    THROW 51023, 'Unexpected presentation database target.', 1;
EXEC sys.sp_addextendedproperty @name=N'NexoraPresentation', @value=N'NexoraDemo';
'@
sqlcmd.exe -S $demoServer -d $demoCatalog -E -C -b -X -x -Q $demoMark
if ($LASTEXITCODE -ne 0) { throw 'Could not mark NexoraDemo.' }
Invoke-NexoraDemoSql "SELECT SERVERPROPERTY('ServerName') AS ServerName, SERVERPROPERTY('IsLocalDB') AS IsLocalDB, DB_NAME() AS Catalog;"
```

### 3. Save the local profile and apply all eleven migrations

The local profile lives outside the repository and contains only a Windows-authenticated connection string and settings. Keep the original `ConnectionStrings:DefaultConnection`, JWT settings, and any existing Admin settings in the project's User Secrets. Normal presentation startup uses `NexoraPresentation`, which omits the project's Development settings and User Secrets. The Admin bootstrap below temporarily uses `Development` with explicit overrides. User Secrets are shared by Development runs of this project. [ASP.NET Core User Secrets and configuration precedence](https://learn.microsoft.com/en-us/aspnet/core/security/app-secrets?view=aspnetcore-10.0)

```powershell
$demoProfile = [ordered]@{
    'ConnectionStrings:DefaultConnection' = $demoConnection
    'JwtSettings:Issuer' = 'NexoraPresentation'
    'JwtSettings:Audience' = 'NexoraPresentationBrowser'
    'JwtSettings:AccessTokenExpiryMinutes' = 30
    'EmailTemplates:ApplicationBaseUrl' = 'http://localhost:4200'
}
foreach ($demoKeyName in $demoEmailOff) { $demoProfile[$demoKeyName] = $false }
New-Item -ItemType Directory -Path $demoConfigRoot -Force -ErrorAction Stop | Out-Null
$demoProfile | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $demoConfigRoot 'appsettings.json') -Encoding UTF8 -ErrorAction Stop

Invoke-NexoraDemoSql @"
IF OBJECT_ID(N'dbo.__EFMigrationsHistory') IS NOT NULL
    EXEC(N'IF EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId > N''$demoLatestMigration'')
        THROW 51024, ''Found a newer migration. Stop and review before upgrading.'', 1;');
"@
$env:DOTNET_ENVIRONMENT = 'NexoraPresentation'
$env:ASPNETCORE_ENVIRONMENT = 'NexoraPresentation'
dotnet ef database update $demoLatestMigration --project ECommerce.Infrastructure --startup-project ECommerce_API --context ApplicationDbContext --connection $demoConnection -- --environment NexoraPresentation --contentRoot $demoConfigRoot --ConnectionStrings:DefaultConnection $demoConnection @demoMailArgs
if ($LASTEXITCODE -ne 0) { throw 'Presentation migration failed.' }
Invoke-NexoraDemoSql $demoVerify
```

Expect eleven history entries from `20261114125446_InitialCreate` through `20261206181420_AddEmailOutbox`. The SQL and EF commands use the same explicit LocalDB target. The certificate trust option applies to this local SQL connection. [EF Core database update reference](https://learn.microsoft.com/en-us/ef/core/cli/dotnet#dotnet-ef-database-update)

### 4. Seed and verify the dataset

Run both commands from the same terminal. The CLI checks Development mode, exact confirmation, the connected LocalDB catalog, and complete EF migration history. It exits before web hosting, Identity startup, and email services. [Seeder reports and conflict handling](#seed-the-confirmed-catalog)

```powershell
Invoke-NexoraDemoSql $demoVerify
$env:DOTNET_ENVIRONMENT = 'Development'
$env:ASPNETCORE_ENVIRONMENT = 'Development'

foreach ($demoCommand in '--seed-demo-catalog', '--enrich-demo-catalog') {
    $demoConfirm = Read-Host "Type $demoServer/$demoCatalog for $demoCommand"
    if ($demoConfirm -cne "$demoServer/$demoCatalog") { throw 'Seeding cancelled.' }
    dotnet run --project ECommerce_API -c Release --no-launch-profile -- $demoCommand --environment Development --server $demoServer --database $demoCatalog --confirm $demoConfirm
    if ($LASTEXITCODE -ne 0) { throw "$demoCommand reported exit code $LASTEXITCODE. Review its report before proceeding." }
}
```

The fresh dataset has **30 categories** (6 roots, 24 subcategories), **72 products** (66 active, 6 inactive), **58 opening stock movements**, **432 specifications** (6 per product), and **5 discounts**. Among active products, 43 have healthy stock, 15 are at the low-stock threshold, and 8 are out of stock. All six inactive products start at zero. Discount windows are set relative to the first successful enrichment in UTC. They continue to age in this persistent database and reruns leave them as entered.

```powershell
Invoke-NexoraDemoSql @'
SELECT COUNT(*) AS Categories,
       COUNT(CASE WHEN ParentId IS NULL THEN 1 END) AS Roots,
       COUNT(CASE WHEN ParentId IS NOT NULL THEN 1 END) AS Subcategories,
       COUNT(ImageUrl) AS CategoryImages FROM dbo.Categories;
SELECT COUNT(*) AS Products,
       COUNT(CASE WHEN Status = 1 THEN 1 END) AS Active,
       COUNT(CASE WHEN Status = 2 THEN 1 END) AS Inactive,
       COUNT(CASE WHEN Status = 1 AND Stock > MinimumStock THEN 1 END) AS Healthy,
       COUNT(CASE WHEN Status = 1 AND Stock > 0 AND Stock <= MinimumStock THEN 1 END) AS Low,
       COUNT(CASE WHEN Status = 1 AND Stock = 0 THEN 1 END) AS OutOfStock,
       COUNT(CASE WHEN Status = 2 AND Stock = 0 THEN 1 END) AS InactiveAtZero FROM dbo.Products;
SELECT COUNT(*) AS Movements,
       COUNT(CASE WHEN Type = 1 AND PreviousStock = 0 AND PerformedByUserId IS NULL THEN 1 END) AS OpeningStockIn
FROM dbo.StockMovements;
SELECT COUNT(*) AS Specifications, COUNT(DISTINCT ProductId) AS SpecifiedProducts FROM dbo.ProductSpecifications;
SELECT COUNT(*) AS Discounts FROM dbo.Discounts;
SELECT Name, ProductId, CategoryId, Type, Value, StartDate, EndDate, IsActive FROM dbo.Discounts ORDER BY Id;
SELECT COUNT(*) AS ProductImages, COUNT(DISTINCT CASE WHEN IsPrimary = 1 THEN ProductId END) AS ProductGalleries
FROM dbo.ProductImages;
SELECT COUNT(*) AS OutboxMessages FROM dbo.OutboxMessages;
'@
```

Before approved images are added, both image queries show zero images. Outbox messages should also be zero. For images later, [prepare approved assets](#prepare-approved-local-images), verify this same target with `Invoke-NexoraDemoSql $demoVerify`, then run the [image command](#seed-the-approved-images). Running it with the initially empty manifest returns before writing any image rows or completion markers. New ready mappings stay eligible even after other galleries have been seeded. Existing integration coverage verifies a previously incomplete gallery is added once its file arrives, while previously handled deletions stay deleted. [Image seeder regression](../tests/ECommerce.Api.IntegrationTests/DemoImageSeederTests.cs)

### 5. Bootstrap Admin and start the apps

Use the documented localhost URLs. Stop any existing API on port 7069 before switching targets. If HTTPS is untrusted, run `dotnet dev-certs https --trust`. Define this launcher in the dedicated terminal after step 1. It verifies the target and forces all eight email switches off, including SMTP and the outbox, even if other values are inherited. Step 1 generates a separate JWT signing secret for the presentation terminal. Reopening the terminal requires a fresh login. The Admin account and all demo data persist in the database.

```powershell
SqlLocalDB.exe start $demoInstance
if ($LASTEXITCODE -ne 0) { throw 'Could not start the presentation instance.' }

function Start-NexoraDemoApi([string]$RunEnvironment = 'NexoraPresentation') {
    Invoke-NexoraDemoSql $demoVerify
    if (-not (Test-Path -LiteralPath (Join-Path $demoConfigRoot 'appsettings.json') -PathType Leaf)) {
        throw 'Create the local presentation profile in step 3 first.'
    }
    $env:DOTNET_ENVIRONMENT = $RunEnvironment
    $env:ASPNETCORE_ENVIRONMENT = $RunEnvironment
    dotnet run --project ECommerce_API -c Release --no-launch-profile -- --environment $RunEnvironment --contentRoot $demoConfigRoot --urls 'https://localhost:7069' --ConnectionStrings:DefaultConnection $demoConnection --JwtSettings:Issuer=NexoraPresentation --JwtSettings:Audience=NexoraPresentationBrowser --JwtSettings:AccessTokenExpiryMinutes=30 --EmailTemplates:ApplicationBaseUrl=http://localhost:4200 @demoMailArgs
}
```

On the first run, choose a unique synthetic Admin email (such as `admin@nexora-demo.example.test`) and a password from your password manager with at least eight characters, an uppercase letter, a lowercase letter, and a digit. The hidden input is passed only to the bootstrap process. Identity creates the account with a password hash and assigns the existing `Admin` role. An email that belongs to a non-Admin account will be rejected. An existing Admin's password is preserved. [Development Admin seeder](../ECommerce.Infrastructure/Data/Seeder/AdminSeeder.cs)

```powershell
$demoAdminEmail = Read-Host 'Synthetic presentation Admin email'
$demoAdminPassword = Read-Host 'Presentation Admin password' -AsSecureString
try {
    if ([string]::IsNullOrWhiteSpace($demoAdminEmail) -or $demoAdminPassword.Length -lt 8) {
        throw 'A synthetic email and a password of at least eight characters are required.'
    }
    $env:SeedAdmin__Email = $demoAdminEmail.Trim()
    $env:SeedAdmin__Password = [System.Net.NetworkCredential]::new('', $demoAdminPassword).Password
    Start-NexoraDemoApi 'Development'
} finally {
    Remove-Item Env:\SeedAdmin__Email, Env:\SeedAdmin__Password -ErrorAction SilentlyContinue
    $demoAdminPassword.Dispose()
}
```

When the API reports it is listening, stop the bootstrap run with **Ctrl+C** and start the normal presentation API in the dedicated terminal. If the terminal closed, rerun step 1 and the launcher definition first.

```powershell
Start-NexoraDemoApi
```

In a second terminal at the repository root, install the locked frontend dependencies if needed and start Angular.

```powershell
Set-Location ECommerce.Client
npm.cmd ci
if ($LASTEXITCODE -ne 0) { throw 'Angular dependency installation failed.' }
npm.cmd start -- --host localhost --port 4200
```

Check the [public API](https://localhost:7069/api/categories) and [storefront](http://localhost:4200). Sign in as the presentation Admin and open the [staff dashboard](http://localhost:4200/staff/dashboard). Confirm the dashboard and catalog reflect this presentation database. Keep delivery and notification settings off for the presentation.

### Switch back to original development

Sign out in Angular, stop the presentation API with **Ctrl+C**, and close its dedicated terminal to discard its process settings. Open a fresh terminal that does not inherit presentation settings. Run the original Development API using its existing User Secrets and development configuration. Keep Angular at the same origin and sign in with the account for the database you selected.

```powershell
$env:DOTNET_ENVIRONMENT = 'Development'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --project ECommerce_API --no-launch-profile -- --urls 'https://localhost:7069'
```

To switch back to the presentation, stop the original API and sign out, then use step 1 and the launcher from step 5 in a dedicated terminal. The databases and their accounts are independent. The persistent presentation database keeps its data when the API or LocalDB stops.

### Back up and restore the presentation database

Stop the presentation API before taking a demo snapshot. Backups may contain account data and password hashes. Keep them in a private folder outside the repository. The backup preserves the presentation marker, migrations, demo ownership and image completion state, and database changes. Back up approved image files and the manifest separately. [SQL Server copy-only backup](https://learn.microsoft.com/en-us/sql/relational-databases/backup-restore/copy-only-backups-sql-server)

```powershell
Invoke-NexoraDemoSql $demoVerify
$demoBackupRoot = Join-Path $demoRoot 'backups'
New-Item -ItemType Directory -Path $demoBackupRoot -Force -ErrorAction Stop | Out-Null
$demoBackup = Join-Path $demoBackupRoot "NexoraDemo-$(Get-Date -Format 'yyyyMMdd-HHmmss').bak"
if (Test-Path -LiteralPath $demoBackup) { throw 'Backup destination already exists.' }
$demoBackupSql = $demoBackup.Replace("'", "''")
Invoke-NexoraDemoSql @"
BACKUP DATABASE [NexoraDemo] TO DISK = N'$demoBackupSql' WITH COPY_ONLY, CHECKSUM, STATS = 10;
RESTORE VERIFYONLY FROM DISK = N'$demoBackupSql' WITH CHECKSUM;
"@
Write-Host "Verified backup file $demoBackup"
```

Restore to a fresh `NexoraDemoRestore` instance for recovery or verification. Use a trusted backup from the previous block and the same or a compatible newer LocalDB version. Keep the original presentation database available while checking the copy. The restore command uses new file paths and no overwrite option. [Restore a SQL Server database to new file paths](https://learn.microsoft.com/en-us/sql/relational-databases/backup-restore/restore-a-database-to-a-new-location-sql-server)

```powershell
$demoBackup = (Resolve-Path -LiteralPath (Read-Host 'Full path to the verified NexoraDemo .bak file') -ErrorAction Stop).Path
if ([IO.Path]::GetExtension($demoBackup) -ine '.bak') { throw 'Choose a .bak file.' }
$demoBackupSql = $demoBackup.Replace("'", "''")
$demoRestoreServer = '(localdb)\NexoraDemoRestore'
$demoInstances = @(SqlLocalDB.exe info)
if ($LASTEXITCODE -ne 0 -or $demoInstances -contains 'NexoraDemoRestore') {
    throw 'Use a fresh NexoraDemoRestore instance.'
}
SqlLocalDB.exe create NexoraDemoRestore -s
if ($LASTEXITCODE -ne 0) { throw 'Could not start the restore instance.' }
sqlcmd.exe -S $demoRestoreServer -d master -E -C -b -X -x -Q "RESTORE FILELISTONLY FROM DISK = N'$demoBackupSql';"
if ($LASTEXITCODE -ne 0) { throw 'Could not read the backup file list.' }

# Use the LogicalName values from the single data row (D) and single log row (L).
$demoDataName = Read-Host 'Logical data file name'
$demoLogName = Read-Host 'Logical log file name'
if (-not $demoDataName -or -not $demoLogName -or $demoDataName -eq $demoLogName) {
    throw 'Enter the two distinct logical file names shown above.'
}
$demoDataNameSql = $demoDataName.Replace("'", "''")
$demoLogNameSql = $demoLogName.Replace("'", "''")
$demoRestoreRoot = Join-Path $demoRoot 'restored-data'
New-Item -ItemType Directory -Path $demoRestoreRoot -ErrorAction Stop | Out-Null
$demoDataFile = (Join-Path $demoRestoreRoot 'NexoraDemo.mdf').Replace("'", "''")
$demoLogFile = (Join-Path $demoRestoreRoot 'NexoraDemo_log.ldf').Replace("'", "''")
$demoMove = "MOVE N'$demoDataNameSql' TO N'$demoDataFile', MOVE N'$demoLogNameSql' TO N'$demoLogFile'"
if ((Read-Host 'Type (localdb)\NexoraDemoRestore/NexoraDemo to restore the copy') -cne "$demoRestoreServer/NexoraDemo") {
    throw 'Restore cancelled.'
}

$demoRestoreSql = @"
IF DB_NAME() <> N'master' OR ISNULL(CONVERT(int, SERVERPROPERTY('IsLocalDB')), 0) <> 1
    OR EXISTS (SELECT 1 FROM sys.databases WHERE database_id > 4)
    THROW 51025, 'Expected the fresh private restore instance.', 1;
RESTORE VERIFYONLY FROM DISK = N'$demoBackupSql' WITH CHECKSUM, $demoMove;
RESTORE DATABASE [NexoraDemo] FROM DISK = N'$demoBackupSql' WITH CHECKSUM, RECOVERY, $demoMove;
"@
sqlcmd.exe -S $demoRestoreServer -d master -E -C -b -X -x -Q $demoRestoreSql
if ($LASTEXITCODE -ne 0) { throw 'Could not restore the copy.' }
sqlcmd.exe -S $demoRestoreServer -d NexoraDemo -E -C -b -X -x -Q "$demoGuard`n$demoVerify`nDBCC CHECKDB (N'NexoraDemo') WITH NO_INFOMSGS;"
if ($LASTEXITCODE -ne 0) { throw 'Restored database verification failed.' }
```

Before using the restored copy, run the dataset verification in step 4 against it and compare with the expected snapshot. To use the copy as the presentation target, stop the API and repeat step 1 with `$demoInstance = 'NexoraDemoRestore'`. Rewrite the local profile using the first block of step 3 through `Set-Content`, then use the normal launcher from step 5. The backup already contains the schema, seed state, and Admin account present at the time of backup.

## Confirm the target

Run from the repository root on Windows with .NET 10 and SQL Server Express LocalDB. Select an approved, existing LocalDB catalog with the complete migration history. For a disposable target, the [email acceptance guide](email-integration-acceptance.md#1-create-the-disposable-environment) shows how to create a named instance and catalog and apply the migrations. Use its database steps and stop before launching the API. For a development catalog you intend to keep, take an approved backup before writing.

List the LocalDB instances and enter the approved instance and catalog names. The query is read-only. Check that its output matches the intended catalog and lists all eleven migrations through `20261206181420_AddEmailOutbox`.

```powershell
SqlLocalDB.exe info
$demoInstance = Read-Host 'Approved LocalDB instance name, without the (localdb) prefix'
$demoCatalog = Read-Host 'Approved catalog name'
if ($demoInstance -notmatch '^[A-Za-z0-9][A-Za-z0-9_-]{0,127}$' -or
    $demoCatalog -notmatch '^[A-Za-z0-9][A-Za-z0-9_-]{0,127}$' -or
    $demoCatalog -in @('master','tempdb','model','msdb')) {
    throw 'Use an explicit LocalDB instance and non-system catalog.'
}
SqlLocalDB.exe info $demoInstance
if ($LASTEXITCODE -ne 0) { throw 'Could not verify the selected LocalDB instance.' }
$demoServer = "(localdb)\$demoInstance"
sqlcmd.exe -S $demoServer -d $demoCatalog -E -C -b -X -Q "SELECT SERVERPROPERTY('ServerName') AS ServerName, SERVERPROPERTY('IsLocalDB') AS IsLocalDB, DB_NAME() AS Catalog; SELECT MigrationId FROM dbo.__EFMigrationsHistory ORDER BY MigrationId;"
if ($LASTEXITCODE -ne 0) { throw 'Could not verify the selected catalog and migration history.' }
```

## Seed the confirmed catalog

Run in a dedicated PowerShell session. Type the full displayed target at the confirmation prompt. The command uses integrated Windows authentication. It checks the connected LocalDB catalog and its migration history before writing. It exits without starting the web host, normal identity seeders, SMTP, or the outbox worker.

```powershell
$env:DOTNET_ENVIRONMENT = 'Development'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
Write-Host "Selected seed target: $demoServer/$demoCatalog"
$demoConfirm = Read-Host 'Type the complete target exactly as displayed'
dotnet run --project ECommerce_API -c Release --no-launch-profile -- --seed-demo-catalog --environment Development --server $demoServer --database $demoCatalog --confirm $demoConfirm
$demoExit = $LASTEXITCODE
Write-Host "Demo seeder exit code: $demoExit"
```

| Result | Categories | Products |
| --- | --- | --- |
| Fresh catalog | 30 created | 72 created |
| Repeat on the same unchanged catalog | 30 skipped | 72 skipped |

The report counts created, skipped, and conflicting definitions separately. Matching trims names and compares them case-insensitively. A category must have a single match in its expected branch. A product must have a single match with the same brand and category. Existing records are preserved, including edited fields and stock. A renamed record is preserved and the original demo name can be inserted again. Ambiguous matches, wrong branches or brands, and dependent records whose categories cannot be resolved are reported. Unambiguous insertions commit together under the existing category hierarchy lock. A validation or persistence failure aborts the transaction.

| Exit code | Meaning |
| --- | --- |
| `0` | The command completed without conflicts |
| `1` | The command failed while connecting, validating, or writing. Verify the target before retrying |
| `2` | Development mode, target confirmation, or migration history was rejected |
| `3` | Safe insertions committed and the listed conflicts were left for review |

Normal API startup leaves the demo catalog alone. Close the dedicated terminal when finished. If you used a disposable catalog, use its documented cleanup procedure.

## Enrich the same confirmed catalog

Use the target verification above and run the current base command first. Then type the same target when prompted for enrichment. Keep both commands in Development. For an older Phase 10.1F catalog, use a fresh disposable database to try the full dataset.

```powershell
$env:DOTNET_ENVIRONMENT = 'Development'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
Write-Host "Selected enrichment target: $demoServer/$demoCatalog"
$demoConfirm = Read-Host 'Type the complete target exactly as displayed'
dotnet run --project ECommerce_API -c Release --no-launch-profile -- --enrich-demo-catalog --environment Development --server $demoServer --database $demoCatalog --confirm $demoConfirm
$demoExit = $LASTEXITCODE
Write-Host "Demo enrichment exit code: $demoExit"
```

| Fresh demo catalog | Expected result |
| --- | --- |
| Products | 72 eligible |
| Active stock examples | 43 healthy, 15 at the low-stock threshold, and eight at zero |
| Inactive stock examples | Six at zero |
| Opening stock | 58 `StockIn` movements with no staff actor |
| Specifications | 432, six per product |
| Discounts | Five examples across product, category, and storewide scopes |

Specifications contain the model, brand, product type, typical use, setup guidance, and source label. They are illustrative listing data. Confirm technical details with the manufacturer.

The discounts include an active fixed GEL product offer, an active category percentage offer, a scheduled product offer, and expired and disabled storewide examples. Windows are set in UTC on the first successful enrichment and are never moved on rerun. The category offer is skipped if its category is unowned or contains products outside the verified demo dataset. Normal category pricing rules still apply to products later added to that category. The storewide examples are deliberately ineligible so they cannot alter prices for unrelated products.

The base command records ownership only for the rows it inserts. The ownership manifest and enrichment marker use a database-level SQL Server extended property named `NexoraDemoCatalogV1` and participate in the same transactions as the catalog writes. A name match alone never enrolls an existing row. Pre-existing catalogs seeded by Phase 10.1F have no provenance and are left alone. Keep the metadata with the database and leave it intact during normal edits. [SQL Server extended properties](https://learn.microsoft.com/sql/relational-databases/system-stored-procedures/sp-addextendedproperty-transact-sql)

Enrichment uses the shared inventory repository and skips stock when a product already has stock, a movement history, or edited minimum or status settings. Stock, movements, specifications, discounts, and the completion marker commit together. Existing specification names and discount names are preserved. The completion marker prevents subsequent reruns from replenishing stock, restoring deleted rows, or recreating promotions. It also preserves intentionally skipped records on rerun. Neither command starts the web host or email services, and demo stock changes suppress staff notifications.

Exit `0` means enrichment applied without skips or was already applied. Exit `3` reports ownership or preservation skips, with any eligible writes committed together. Exit `1` indicates a failure to complete, and exit `2` indicates a rejected target or environment. For a complete baseline, apply enrichment immediately after base seeding on a fresh disposable or dedicated presentation database.

## Prepare approved local images

The [demo image manifest](demo-image-manifest.json) lists all 72 products and 30 categories. It ships with 0 of 72 product galleries and 0 of 30 category images populated. Unmapped entries retain the storefront's existing placeholder behavior. Full coverage needs 72 primary product images and 30 category images. Additional product views are optional.

1. Use your own photography or assets with permission to distribute them in this repository and demo. Record the source, rights holder, license or permission, and attribution requirements for each asset. Use the exact product model for product photos and relevant imagery for category tiles.
2. Place approved JPEG (`.jpg` or `.jpeg`), PNG (`.png`), or WebP (`.webp`) files under `ECommerce.Client/public/demo-images/`. Use descriptive filenames with letters, digits, hyphens, or underscores. Subdirectories are allowed. Store the files directly in that tree. The command rejects symbolic links and junctions. Aim for 1200 × 1200 pixels for product photos and 1200 × 675 for category tiles. Keep consistent framing and compress images for the storefront.
3. Keep the manifest identity keys as listed. Product keys use `parent/subcategory/product name`. Category keys use `parent` or `parent/subcategory`. Supply paths relative to `public/demo-images/`, with `/` as the separator. A product maps to an ordered array of files whose first entry is the primary. A category maps to one file. Leave products as `[]` and categories as `null` until their files are ready. If a mapped gallery file is missing, supply it and rerun to seed that gallery together.

## Seed the approved images

Run from the repository root after [confirming the target](#confirm-the-target) and [seeding the base catalog](#seed-the-confirmed-catalog). Inventory enrichment is optional. Use the same dedicated PowerShell session and reconfirm the explicit LocalDB target.

```powershell
$env:DOTNET_ENVIRONMENT = 'Development'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
Write-Host "Selected image seed target: $demoServer/$demoCatalog"
$demoConfirm = Read-Host 'Type the complete target exactly as displayed'
dotnet run --project ECommerce_API -c Release --no-launch-profile -- --seed-demo-images --environment Development --server $demoServer --database $demoCatalog --confirm $demoConfirm
$demoExit = $LASTEXITCODE
Write-Host "Demo image seeder exit code: $demoExit"
```

The report shows ready mappings, missing files, inserted galleries and category images, preserved images, previously handled records, and any unverified identities. Exit `0` includes empty manifests, missing files, and safe reruns. Exit `3` reports unverified ownership or identity for a ready mapping. Exit `1` indicates a failed run and exit `2` a rejected target or environment.

The command accepts only records owned by the base seeder with their expected identities. An existing product gallery or category image stays as entered and is marked handled. Successful mappings and their completion markers commit together using the existing category and product-image locks. Reruns leave handled records alone, including after staff edit or delete seeded images. Empty and missing-file mappings stay eligible for later completion. Leave a mapping empty if an image was removed before its first image-seeding run and should stay absent. Use the staff tools for any later edits to handled records.

The stored URLs point to Angular's static assets at `http://localhost:4200/demo-images/`. Keep the approved files in `public/demo-images/` and serve the frontend at that origin. For the API, reuse the isolated content root and synthetic JWT settings in the [disposable startup guide](stable-mvp.md#start-with-a-disposable-database). Use the already confirmed `$demoServer` and `$demoCatalog` in its connection string and skip its database creation and migration steps. With frontend dependencies installed, run the following from a second terminal at the repository root and check a seeded product gallery and home page category tile against the manifest.

```powershell
Set-Location ECommerce.Client
npm.cmd start -- --host localhost --port 4200
```
