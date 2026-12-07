# Nexora demo catalog

The demo catalog adds six parent categories, 24 subcategories, and 72 electronics products, with three products per subcategory. It includes 66 active products and six inactive ones. Prices are illustrative GEL amounts, and descriptions are demo copy. The model names include discontinued products. [Lenovo ThinkCentre M70q Gen 4](https://psref.lenovo.com/Product/ThinkCentre/ThinkCentre_M70q_Gen_4) · [HyperX ChargePlay Duo for PS5](https://uk.hyperx.com/products/hyperx-chargeplay-duo-ps5-controller-charging-station?variant=42076299919516)

The base command creates products with stock zero. Separate commands add opening inventory, specifications, example discounts, and any approved local demo images.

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

Exit `0` means enrichment applied without skips or was already applied. Exit `3` reports ownership or preservation skips, with any eligible writes committed together. Exit `1` indicates a failure to complete, and exit `2` indicates a rejected target or environment. For full examples, keep the seeding target disposable and apply enrichment immediately after base seeding.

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
