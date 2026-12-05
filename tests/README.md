# Nexora backend tests

## Projects

| Project | What it exercises |
| --- | --- |
| `ECommerce.Application.Tests` | xUnit unit tests for all ten Application services and selected request DTO constraints. Runs with the .NET 10 SDK alone. |
| `ECommerce.Api.IntegrationTests` | Discoverable xUnit tests using ASP.NET Core TestServer, real Identity and JWTs, and migrated SQL Server LocalDB. |
| `ECommerce.Checkout.Verification` | Console verifier for checkout HTTP validation and pricing edge cases using in-memory repositories and transaction fakes. |
| `ECommerce.StaffCatalog.Verification` | Console verifier for staff catalog queries using fixture authentication and a randomly named LocalDB database. |

## Prerequisites

Use the .NET 10 SDK for both projects. The API integration suite also requires Windows, SQL Server Express LocalDB with `SqlLocalDB.exe` on `PATH`, and an explicit `NEXORA_TEST_SQL=LocalDB` opt-in in the test runner's environment. Run `sqllocaldb versions` to confirm LocalDB is installed. Missing configuration or unavailable SQL fails integration setup with an error.

## Application unit tests

Run these commands from the repository root. The unit project works without `NEXORA_TEST_SQL`, a database, or running application servers.

```powershell
dotnet test .\tests\ECommerce.Application.Tests -c Release
dotnet test .\tests\ECommerce.Application.Tests -c Release --filter 'FullyQualifiedName~PricingServiceTests'
dotnet test .\tests\ECommerce.Application.Tests -c Release --filter 'FullyQualifiedName~DiscountServiceTests'
dotnet test .\tests\ECommerce.Application.Tests -c Release --filter 'FullyQualifiedName~.Orders.'
dotnet test .\tests\ECommerce.Application.Tests -c Release --filter 'FullyQualifiedName~InventoryServiceTests'
dotnet test .\tests\ECommerce.Application.Tests -c Release --filter 'FullyQualifiedName~CartServiceTests'
dotnet test .\tests\ECommerce.Application.Tests -c Release --filter 'FullyQualifiedName~WishlistServiceTests'
dotnet test .\tests\ECommerce.Application.Tests -c Release --filter 'FullyQualifiedName~AddressServiceTests'
dotnet test .\tests\ECommerce.Application.Tests -c Release --filter 'FullyQualifiedName~CategoryServiceTests'
dotnet test .\tests\ECommerce.Application.Tests -c Release --filter 'FullyQualifiedName~.Products.'
dotnet test .\tests\ECommerce.Application.Tests -c Release --filter 'FullyQualifiedName~.Reviews.'
dotnet test .\tests\ECommerce.Application.Tests -c Release --filter 'FullyQualifiedName~CatalogAddressReviewDtoTests'
dotnet test .\tests\ECommerce.Application.Tests -c Release --settings .\tests\ECommerce.Application.Tests\coverage.runsettings --collect 'XPlat Code Coverage'
```

Coverlet writes `coverage.cobertura.xml` in the unit project's `TestResults` directory. The coverage settings include the Application assembly. Group entries by service source file when reading per-service numbers because the report includes compiler-generated async state machines as separate class entries. Assembly totals also include DTOs, mapping code, and other Application types. There is no pass threshold.

NSubstitute supplies repository results and verifies interactions that affect behavior, including a single batched pricing query and the absence of writes on rejected requests. The tests run the real services, domain entities, decimal calculations, and Mapster configuration. Keep future tests with the service they exercise in this project, and share setup only where it expresses common test data. Separate DTO annotation tests from service rules when they own different behavior.

`Orders/` separates checkout, retrieval, fulfillment, and cancellation. `Inventory/`, `Cart/`, and `Wishlist/` follow their service boundaries. The transaction substitute invokes the real callback so the tests can inspect operation ordering and conflict propagation. Pricing inputs are fixed where the service consumes prices. A saved cart or wishlist line is reloaded with its product navigation populated. These doubles cover service coordination and mapping. SQL rollback, locks, query filters, and EF relationship loading require database tests.

| New service area | Test files |
| --- | --- |
| Addresses | `Addresses/AddressServiceTests.cs` |
| Categories | `Categories/CategoryServiceTests.cs` |
| Products | `Products/ProductServiceTests.cs`, `ProductLifecycleTests.cs`, `ProductImageTests.cs`, `ProductSpecificationTests.cs` |
| Reviews | `Reviews/ProductReviewServiceTests.cs`, `ReviewModerationTests.cs` |
| DTO validation | `Validation/CatalogAddressReviewDtoTests.cs` |

Address tests cover ownership coordination, default persistence order, and replacement selection. Category tests exercise hierarchy traversal and deletion guards under the current rules. Product list doubles supply prefiltered pages and rating summaries. Review doubles supply purchase eligibility and aggregates. The tests verify that the services call the intended queries and map their results.

### Phase 9.7.4 integration backlog

1. **HTTP contracts, roles, ownership, and sign-in.** Exercise model binding for invalid or missing inputs and the real JWT role policies, including Admin-only deletion and staff review visibility. Extend the two-customer SQL and HTTP checks to cart and wishlist operations, address mutations/defaults, orders, and own-review operations. Recheck the two intermittent sign-in `500` responses observed during Phase 9.7.2 with synthetic users and isolated fixtures. Compare standalone execution with a bounded parallel run and capture sanitized server and SQL diagnostics if the issue recurs.
2. **Order, inventory, cart, and wishlist integrity.** Check rollback after a later inventory write fails, concurrent orders for the final stock unit, competing staff and customer cancellations, and the committed order, cart, and movement state. Exercise the inventory repository's active-transaction requirement, conditional writes, and stock overflow. Check concurrent cart additions and first-cart creation, concurrent first-wishlist creation, and duplicate membership. Test HTTP behavior at quantity, total, and decimal limits. Keep same-total checkout confirmation and durable replay under COR-01, shopping concurrency under COR-02, SQL contention under COR-03, and numeric behavior under COR-08.
3. **Pricing and discounts.** Verify eligibility of enabled and disabled discounts before, at, and after the schedule boundaries, and verify storewide, product, and exact category targeting through SQL. Supply a fixed UTC instant directly to the repository to test the inclusive start and exclusive end. Exact timing through the pricing service requires a controllable clock because it uses `DateTime.UtcNow`. Verify saved monetary precision, storage limits, and reduction to a zero-value order.
4. **Address and catalog integrity.** Race default-address changes and confirm the filtered unique index preserves a single default. Check concurrent category reparenting and primary-image selection under COR-06, and the discount foreign key when deleting a referenced category under COR-05. For COR-04, send a product name over 150 characters, an image URL over 500 characters, a missing product description, and a fractional-cent product price through the API. Verify their actual database outcomes. Unit tests confirm which inputs the DTO and service accept. Verify public and staff SQL visibility, stable paging, target hydration, specification duplicates, and query-count bounds.
5. **Review eligibility and moderation.** Check delivered-order SQL predicates, owner filtering, concurrent duplicate review creation, public JSON privacy, and visible ratings and distribution after hide, restore, or permanent deletion. Confirm hidden review edits and review eligibility after deletion through the API and SQL.

### Known explicit regression

`GetCartAsync_Cor08_AggregateOfValidQuantitiesShouldRemainReadable` is excluded from the standard suite while COR-08 is open. Two saved lines have valid per-product stock and quantities of `int.MaxValue` and `1`. Accessing `CartDto.TotalItems` throws `OverflowException`. Run it separately to reproduce the failure.

```powershell
dotnet test .\tests\ECommerce.Application.Tests -c Release --filter 'FullyQualifiedName~Cor08' -- xUnit.Explicit=only
```

## API integration and full backend suite

```powershell
$env:NEXORA_TEST_SQL = 'LocalDB'
dotnet test .\ECommerce.slnx -c Release
dotnet test .\tests\ECommerce.Api.IntegrationTests -c Release --filter 'FullyQualifiedName~CheckoutTests'
dotnet test .\tests\ECommerce.Api.IntegrationTests -c Release --list-tests
```

To run one method, use a filter such as `'FullyQualifiedName~MismatchedTotalConflicts'`. To show setup and cleanup diagnostics, append `--logger 'console;verbosity=detailed' -- xUnit.DiagnosticMessages=true`. The only test-host setting you provide is the LocalDB opt-in. Test identities and signing settings are generated at runtime.

In a .NET 10-capable Visual Studio installation, open `ECommerce.slnx`, build, and open **Test > Test Explorer**. Select `ECommerce.Application.Tests` or filter by a service class to run unit tests. To include integration tests, start Visual Studio from a Developer PowerShell that has the LocalDB opt-in set, for example `devenv .\ECommerce.slnx`. Start a new Visual Studio process if the existing process was launched before setting the variable.

Run the standalone verifiers separately from `dotnet test`.

```powershell
dotnet run --project .\tests\ECommerce.Checkout.Verification -c Release
dotnet run --project .\tests\ECommerce.StaffCatalog.Verification -c Release
```

## Isolation and cleanup

Each xUnit test collection run creates a private, uniquely named LocalDB instance and a fresh database. The harness accepts no connection string. It connects to the instance's local named pipe using integrated security, verifies its SQL Server identity, then records the database ID and a per-run ownership marker. It verifies that marker before applying the application's EF Core migrations and again before API startup. The API receives its SQL and JWT settings before the minimal entry point binds configuration. The `IntegrationTesting` environment keeps the development admin seeder and User Secrets out of startup. The normal role seeder creates the three Identity roles. Cases share one host and run serially with separate accounts, products, categories, and HTTP clients.

The fixture disposes of the host and clears its database's connection pool before dropping the database. It rechecks the instance, database ID, and ownership marker through unpooled connections before closing any lingering sessions and dropping the verified catalog. It checks that no user databases remain, removes its private instance, and verifies that the instance is gone. `sqllocaldb info` before and after a successful run should show the same instance list. A cleanup error identifies the private instance for investigation. If a run is terminated or ownership cannot be verified, examine only the exact instance named in that run's output. A name prefix alone is insufficient evidence to delete an instance or database.

For startup failures, first verify `sqllocaldb versions`, `NEXORA_TEST_SQL` in the runner environment, and access to `SqlLocalDB.exe` under the runner's Windows account. Keep the migration or startup exception with the test output. The application starts in process and requires no running Angular app or development API. The checked-in implementation supports Windows LocalDB for this phase. Full browser tests and an external SQL Server runner are future work.

## GitHub Actions CI

[.github/workflows/ci.yml](../.github/workflows/ci.yml) runs Nexora CI on pushes to `main`, development branches such as `develop` or `development/**`, and `feature/**` including `feature/angular-frontend`. It also runs for pull requests targeting `main` and manual dispatches. For same-repository branches with an open pull request to `main`, the routing job lets the pull request run perform the checks. If the lookup fails, the push runs the checks. Obsolete runs are cancelled for the same branch or pull request.

| Job | GitHub-hosted runner | What runs | Artifact |
| --- | --- | --- | --- |
| Backend build and unit tests | Ubuntu 24.04 | .NET SDK 10.0.401, NuGet restore and audit, Release solution build, then the Application test project with Coverlet | `backend-unit-results` contains TRX and `coverage.cobertura.xml` |
| Angular build and tests | Ubuntu 24.04 | Node.js 24.22.3 with npm 11.19.1, `npm ci`, the production build, one Vitest run through `ng test`, and npm advisory checks | `angular-test-results` contains JUnit XML |
| API integration tests with LocalDB | Windows Server 2025 | .NET SDK 10.0.401, a LocalDB installation check, and the API integration project in Release | `api-integration-results` contains TRX |

The three checks run independently once the routing job completes. npm uses its lockfile for installs and its package download cache. The NuGet cache key uses the runner OS, SDK, and package configuration files. Restore still runs with auditing on a cache hit. The current Angular project has a JUnit reporter and no configured coverage provider or lint script. The build uses the existing production bundle budgets.

The Angular job supplies a temporary Vitest configuration with a 15-second per-test timeout for CI. Local verification hit Vitest's five-second default in several tests that load lazy routes or initialize Angular's TestBed. The job runs each test once and fails on any assertion failure or timeout.

NuGet audits both direct and transitive dependencies. High and Critical findings (NU1903 and NU1904) fail restore. NuGet advisory retrieval errors or missing audit data (NU1900 and NU1905) also fail restore. Low and Moderate findings remain visible as warnings. npm audit fails on High and Critical findings. The checks leave package updates to a separate review.

The Windows job checks `SqlLocalDB.exe versions` and searches the installed SQL Server tools directories if the executable is absent from PATH. The opt-in is scoped to the test execution step. The existing fixture creates and verifies its own private instance and database, applies the migrations, uses synthetic Identity and JWT settings, and removes both resources. The job compares the LocalDB instance inventory before and after execution. Add future API integration cases as xUnit tests in `ECommerce.Api.IntegrationTests` using the existing `NexoraWebApplicationFactory` and `LocalDbDatabase` fixture. The job discovers those cases automatically. The standalone verifiers remain available for manual runs.

Artifacts are retained for 10 days. Failed runs can still upload reports produced before the failure. Use the step logs if setup failed before a report was written. The uploads are limited to test results and Application coverage. COR-08 remains open and the unit job uses `xUnit.Explicit=off`. After the quantity defect is fixed, run the explicit regression and enable it in the standard suite once it passes.

### First hosted run

1. Review the workflow and test the commands locally with the toolchain versions above.
2. Commit the workflow and this guide, then push your branch. GitHub tests the pushed source, so include any pending application or test changes you want validated in a separate reviewed commit. The first eligible push triggers CI automatically. For a branch with an open pull request to `main`, use that pull request's checks. GitHub exposes manual dispatch once the workflow exists on the default branch. [Manual workflow runs](https://docs.github.com/en/actions/how-tos/manage-workflow-runs/manually-run-a-workflow)
3. Open **Actions → Nexora CI**, select the run, and inspect the three checks. For a failure, open the job and its first failed step. Use **Re-run jobs → Re-run failed jobs** after a transient issue, or push a correction for a source failure.
4. Download the reports from the run summary under **Artifacts**. Open the TRX files in a compatible test viewer and use the Cobertura XML for Application coverage.
5. After a successful pull request run, choose the three substantive check names as required status checks in the repository's branch protection or ruleset, if supported by the GitHub plan.

Run these commands from `feature/angular-frontend` after reviewing the two files.

```powershell
git add -- .github/workflows/ci.yml tests/README.md
git commit -m "Add Nexora CI workflow" -- .github/workflows/ci.yml tests/README.md
git push origin feature/angular-frontend
```

Private repositories consume their account's included GitHub-hosted runner allowance and can incur charges beyond it. [GitHub Actions billing](https://docs.github.com/en/billing/concepts/product-billing/github-actions)

## Remaining verifier coverage

- Checkout's missing, null, and negative input cases, insufficient stock, and acceptance of zero-total orders remain in its console verifier. The Application suite covers discount rounding and calculations that produce a zero price. Port the remaining checkout contracts to API tests.
- The staff catalog verifier retains combined filters, stable pagination, query-count bounds, pricing and rating enrichment, image ordering, specifications, and reactivation. Preserve the SQL assertions when moving these into xUnit.
- Review moderation's earlier temporary SQL harness remains separate. Port delivered-order eligibility, duplicate reviews, hidden/public visibility and ratings, role checks, deletion, and re-review into checked-in xUnit scenarios. The current automated suite has no dependency on that harness.
