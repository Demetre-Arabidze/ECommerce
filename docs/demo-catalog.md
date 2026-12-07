# Nexora demo catalog

The demo catalog adds six parent categories, 24 subcategories, and 72 electronics products, with three products per subcategory. It includes 66 active products and six inactive ones. Prices are illustrative GEL amounts, and descriptions are demo copy. The model names include discontinued products. [Lenovo ThinkCentre M70q Gen 4](https://psref.lenovo.com/Product/ThinkCentre/ThinkCentre_M70q_Gen_4) · [HyperX ChargePlay Duo for PS5](https://uk.hyperx.com/products/hyperx-chargeplay-duo-ps5-controller-charging-station?variant=42076299919516)

The base command creates products with stock zero. Separate commands add opening inventory, specifications, example discounts, and any approved local demo images.

## Seed an existing local SQL Server Express development database

Run these steps yourself from the repository root on Windows with .NET 10 and ODBC `sqlcmd.exe`. Use the existing development catalog and its local SQL Server **Express** instance. Stop the API and other writers before taking the backup. Use Windows authentication with permission to back up the catalog and manage its database-level extended properties. [SQL Server shared-memory connections](https://learn.microsoft.com/en-us/sql/database-engine/configure-windows/logging-in-to-sql-server) · [Database-level extended properties](https://learn.microsoft.com/sql/relational-databases/system-stored-procedures/sp-addextendedproperty-transact-sql)

### 1. Confirm the catalog and migration history

Enter the instance name from your existing development configuration. For a default instance, press Enter for the instance name. Enter only the catalog name, without a connection string. The seeders accept `.`, `localhost`, or the current Windows computer name, optionally followed by `\Instance`. Their connections force shared memory and require it to be enabled on the instance. The SQL commands below also verify the instance, Express edition, and catalog before running each query. The certificate trust switch applies only to this local connection.

```powershell
if (-not (Test-Path -LiteralPath 'ECommerce.slnx' -PathType Leaf)) {
    throw 'Run this from the Nexora repository root.'
}
$demoInstance = Read-Host 'Existing local SQL Express instance name (for example SQLEXPRESS, or Enter for default)'
$demoCatalog = Read-Host 'Existing development catalog name'
if (($demoInstance -and $demoInstance -notmatch '^[A-Za-z0-9][A-Za-z0-9_-]{0,127}$') -or
    $demoCatalog -notmatch '^[A-Za-z0-9][A-Za-z0-9_-]{0,127}$' -or
    $demoCatalog -in @('master', 'tempdb', 'model', 'msdb')) {
    throw 'Use a local instance name and a non-system catalog name.'
}
$demoMachine = $env:COMPUTERNAME
if ($demoMachine -notmatch '^[A-Za-z0-9][A-Za-z0-9_-]{0,127}$') {
    throw 'Could not identify the local Windows computer.'
}
$demoServer = if ($demoInstance) { ".\$demoInstance" } else { '.' }
$demoSqlServer = if ($demoInstance) { "lpc:$demoMachine\$demoInstance" } else { "lpc:$demoMachine" }
$demoInstanceTag = if ($demoInstance) { $demoInstance } else { 'MSSQLSERVER' }
$demoApproval = "Development:$demoMachine\$demoInstanceTag/$demoCatalog"

$demoGuard = @"
SET NOCOUNT ON;
IF DB_NAME() <> N'$demoCatalog'
   OR ISNULL(CONVERT(int, SERVERPROPERTY('IsLocalDB')), -1) <> 0
   OR ISNULL(CONVERT(int, SERVERPROPERTY('EngineEdition')), -1) <> 4
   OR ISNULL(CONVERT(nvarchar(128), SERVERPROPERTY('ComputerNamePhysicalNetBIOS')), N'') <> N'$demoMachine'
   OR ISNULL(CONVERT(nvarchar(128), SERVERPROPERTY('InstanceName')), N'MSSQLSERVER') <> N'$demoInstanceTag'
   OR ISNULL(CONVERT(nvarchar(40), CONNECTIONPROPERTY('net_transport')), N'') <> N'Shared memory'
    THROW 51020, 'The connection did not match the selected local SQL Server Express target.', 1;
"@

function Invoke-NexoraDemoSql([string]$Query) {
    sqlcmd.exe -S $demoSqlServer -d $demoCatalog -E -C -b -X -x -Q ($demoGuard + [Environment]::NewLine + $Query)
    if ($LASTEXITCODE -ne 0) { throw 'SQL verification or execution failed. Check the target before continuing.' }
}

Invoke-NexoraDemoSql "SELECT SERVERPROPERTY('ServerName') AS ServerName, SERVERPROPERTY('Edition') AS Edition, DB_NAME() AS Catalog;"

$demoExpected = @(Get-ChildItem ECommerce.Infrastructure/Data/Migrations -File |
    Where-Object { $_.Name -match '^\d{14}_.+\.cs$' -and $_.Name -notlike '*.Designer.cs' } |
    Sort-Object Name | ForEach-Object { $_.BaseName })
$demoHistory = @(sqlcmd.exe -S $demoSqlServer -d $demoCatalog -E -C -b -X -x -h -1 -W -Q (
    $demoGuard + [Environment]::NewLine + 'SELECT MigrationId FROM dbo.__EFMigrationsHistory ORDER BY MigrationId;'))
if ($LASTEXITCODE -ne 0) { throw 'Could not read the target migration history.' }
$demoApplied = @($demoHistory | ForEach-Object { $_.Trim() } | Where-Object { $_ })
if ($demoExpected.Count -ne 11 -or $demoExpected[-1] -cne '20261206181420_AddEmailOutbox' -or
    ($demoApplied -join '|') -cne ($demoExpected -join '|')) {
    throw 'Expected all eleven migrations from this checkpoint. Stop and review the migration history.'
}
$demoApplied
```

Check that the displayed instance and catalog match the development database you intend to enrich. The history must match all eleven migrations through `20261206181420_AddEmailOutbox`. If it differs, stop. Review the upgrade separately with a verified backup and rerun these checks after approval. The seeders never apply migrations.

### 2. Back up the confirmed catalog

Choose an existing private backup folder outside the repository, writable by the SQL Server service account. Confirm the same target again. The following generates a unique filename, takes a copy-only backup, and verifies its checksums. Keep the backup private because it contains the existing database, including account data and password hashes. [SQL Server copy-only backups](https://learn.microsoft.com/en-us/sql/relational-databases/backup-restore/copy-only-backups-sql-server) · [Backup checksums](https://learn.microsoft.com/en-us/sql/relational-databases/backup-restore/enable-or-disable-backup-checksums-during-backup-or-restore-sql-server)

```powershell
if ((Read-Host "Type $demoServer/$demoCatalog to back up the development catalog") -cne "$demoServer/$demoCatalog") {
    throw 'Backup cancelled.'
}
$demoBackupFolder = Read-Host 'Absolute path to the private local backup folder (for example C:\SqlBackups)'
if ($demoBackupFolder -notmatch '^[A-Za-z]:\\' -or -not (Test-Path -LiteralPath $demoBackupFolder -PathType Container)) {
    throw 'Choose an existing absolute local folder outside the repository.'
}
$demoBackupFolder = (Resolve-Path -LiteralPath $demoBackupFolder -ErrorAction Stop).ProviderPath
$demoBackup = Join-Path $demoBackupFolder "$demoCatalog-before-demo-$([guid]::NewGuid().ToString('N')).bak"
$demoBackupSql = $demoBackup.Replace("'", "''")
Invoke-NexoraDemoSql @"
BACKUP DATABASE [$demoCatalog] TO DISK = N'$demoBackupSql' WITH COPY_ONLY, CHECKSUM, STATS = 10;
RESTORE VERIFYONLY FROM DISK = N'$demoBackupSql' WITH CHECKSUM;
"@
Write-Host "Backup verified at $demoBackup"
```

### 3. Approve the confirmed development catalog

The Express seeders require a database-level `NexoraDemoSeedTargetV1` approval whose value identifies this computer, instance, and catalog as a Development target. Add it only after confirming that this database is used for development. Keep production databases and copies of production data out of this workflow. The approval is bound to the named target, so restoring the database under another name or onto another instance does not carry the approval over. LocalDB keeps its existing verification rules and needs no approval property.

```powershell
if ((Read-Host "Type $demoServer/$demoCatalog to approve this catalog for development seeding") -cne "$demoServer/$demoCatalog") {
    throw 'Development approval cancelled.'
}
Invoke-NexoraDemoSql @"
IF EXISTS (SELECT 1 FROM sys.extended_properties WHERE class = 0 AND name = N'NexoraDemoSeedTargetV1')
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM sys.extended_properties WHERE class = 0 AND name = N'NexoraDemoSeedTargetV1'
          AND CONVERT(nvarchar(512), [value]) = N'$demoApproval'
    )
        THROW 51021, 'The existing Development approval belongs to a different target.', 1;
END
ELSE
    EXEC sys.sp_addextendedproperty @name=N'NexoraDemoSeedTargetV1', @value=N'$demoApproval';
"@
```

### 4. Run base seeding and enrichment

Run the base command first and review its report before running enrichment. Existing rows remain outside demo ownership, even if their names match. The [baseline dataset counts](#enrich-the-same-confirmed-catalog) describe an empty catalog. Use the command reports to check what was added to an existing one. The commands never start the web API, SMTP, or the outbox worker.

```powershell
$env:DOTNET_ENVIRONMENT = 'Development'
$env:ASPNETCORE_ENVIRONMENT = 'Development'

function Invoke-NexoraDemoSeed([ValidateSet('--seed-demo-catalog', '--enrich-demo-catalog')][string]$demoCommand) {
    $demoConfirm = Read-Host "Type $demoServer/$demoCatalog for $demoCommand"
    if ($demoConfirm -cne "$demoServer/$demoCatalog") { throw 'Seeding cancelled.' }
    dotnet run --project ECommerce_API -c Release --no-launch-profile -- $demoCommand --environment Development --server $demoServer --database $demoCatalog --confirm $demoConfirm
    $demoExit = $LASTEXITCODE
    if ($demoExit -notin @(0, 3)) { throw "$demoCommand returned $demoExit. Review its report." }
    Write-Host "$demoCommand returned $demoExit"
}
Invoke-NexoraDemoSeed '--seed-demo-catalog'
```

If the base command exits with code 3, review the listed conflicts first. Eligible writes may already have committed. Run enrichment once you're satisfied that it should proceed for the owned records that were inserted.

```powershell
Invoke-NexoraDemoSeed '--enrich-demo-catalog'
```

An enrichment exit code of 3 reports records preserved or skipped during enrichment. Use the detailed report to review those records before deciding on any manual changes.

When approved image files are available, keep the selected Express target and use the [image command](#seed-the-approved-images). An empty image manifest writes no completion markers, so you can fill it in later. You can revoke Express seeding approval after the run and add it back for a later image run. The following removes only the authorization property. Keep the separate ownership and image completion properties.

```powershell
Invoke-NexoraDemoSql @"
IF EXISTS (
    SELECT 1 FROM sys.extended_properties WHERE class = 0 AND name = N'NexoraDemoSeedTargetV1'
      AND CONVERT(nvarchar(512), [value]) = N'$demoApproval'
)
    EXEC sys.sp_dropextendedproperty @name=N'NexoraDemoSeedTargetV1';
"@
```

## Confirm a LocalDB target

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

Run from the repository root after confirming and seeding the [Express development target](#seed-an-existing-local-sql-server-express-development-database) or [LocalDB target](#confirm-a-localdb-target). Inventory enrichment is optional. Use the same dedicated PowerShell session and reconfirm the target. For Express, repeat the migration check and renew development approval if you revoked it.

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

The stored URLs point to Angular's static assets at `http://localhost:4200/demo-images/`. Keep the approved files in `public/demo-images/` and serve the frontend at that origin. For an existing development database, start the API using its usual development configuration. For a disposable LocalDB target, reuse the isolated content root and synthetic JWT settings in the [disposable startup guide](stable-mvp.md#start-with-a-disposable-database). Use the already confirmed `$demoServer` and `$demoCatalog` and skip the guide's database creation and migrations. With frontend dependencies installed, run the following from a second terminal at the repository root and check a seeded product gallery and home page category tile against the manifest.

```powershell
Set-Location ECommerce.Client
npm.cmd start -- --host localhost --port 4200
```
