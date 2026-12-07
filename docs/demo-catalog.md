# Nexora demo catalog

The demo catalog adds six parent categories, 24 subcategories, and 72 electronics products, with three products per subcategory. It includes 66 active products and six inactive ones. Prices are illustrative GEL amounts, and descriptions are demo copy. The model names include discontinued products. [Lenovo ThinkCentre M70q Gen 4](https://psref.lenovo.com/Product/ThinkCentre/ThinkCentre_M70q_Gen_4) · [HyperX ChargePlay Duo for PS5](https://uk.hyperx.com/products/hyperx-chargeplay-duo-ps5-controller-charging-station?variant=42076299919516)

All new products start with stock zero. Inventory, images, specifications, and discounts are reserved for Phase 10.1G.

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
