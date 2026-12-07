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

### Cart quantity regression

`GetCartAsync_Cor08_LegacyAggregateAboveInt32RemainsReadable` runs in the standard suite. It seeds two saved lines with `int.MaxValue` and `1` units and verifies the exact aggregate, read-only price calculations, and blocked checkout.

```powershell
dotnet test .\tests\ECommerce.Application.Tests -c Release --filter 'FullyQualifiedName~Cor08'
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

## Phase 9.7.4 critical SQL integration tests

| Area | Tests and committed state checks |
| --- | --- |
| Checkout and inventory | `CheckoutTests` proves a successful purchase and a total mismatch. `OrderRollbackTests` forces the second stock operation to fail during checkout and cancellation. It reads the order items, first stock change, and movement inside the live transaction before injecting the failure. A fresh context verifies rollback, including cart and order state. `OrderContentionTests` races last-unit checkouts and last-unit stock-outs, and overlaps a customer's cancellation with staff cancellation. |
| Shopping and addresses | `ShoppingContentionTests` checks first-cart and first-wishlist creation, duplicate products, same-line increments, and distinct additions. `AddressIntegrityTests` verifies first default, replacement after deletion, the filtered unique SQL index, and overlapping first-address and default-selection requests. |
| Catalog and numeric boundaries | `CatalogIntegrityTests` checks discount references, category hierarchy and primary images. `CatalogValidationTests` verifies HTTP and SQL behavior at the name, image URL, and product price limits. `NumericBoundaryTests` verifies rejection before exceeding inventory and order-money limits and checks aggregate cart overflow with two rows. |
| Account and ownership | `RegistrationIntegrityTests` checks both Identity failure paths and probes login with six sequential and four concurrent requests per full run. `MutationOwnershipTests` verifies that another customer's order, address, cart line, and review remain unchanged after attempted mutations. |

The collection runs test cases serially. Each race uses independent HTTP requests and waits for two distinct request DbContexts at a test probe before a transaction lock, at EF's save boundary, or at the inventory repository's stock-update boundary. The inventory decorator forwards to the real repository. All waits are bounded, and the tests inspect the committed rows with a fresh context. The registration probe targets only the synthetic email. It verifies the persisted Identity row before replacing the role result or throwing an exception. When registration has no active transaction, it also checks whether the row is already visible on an independent connection. Diagnostics retain exception types and SQL error numbers only.

### Audit resolutions

| Audit finding | Local observation |
| --- | --- |
| SEC-01 | `JwtAccountSecurityTests` verifies that password changes, role changes, disablement, and account deletion invalidate affected JWTs. |
| SEC-02 | `LoginProtectionTests` verifies Identity lockout, distinct login and registration rate limits, and `Retry-After` handling. |
| COR-01 | `CheckoutReliabilityTests` and `CheckoutSnapshotTests` verify that checkout confirms a server-reviewed purchase and that same-key recovery preserves order, stock, and cart integrity. |
| COR-02 | Before Phase 9.7.7A, concurrent creation and same-product inserts could return HTTP 500 with SQL error 2601, and two successful cart increments could leave only one increment persisted. The five affected cases now pass in the standard suite. Concurrent duplicate wishlist additions return one success and one HTTP 409. |
| COR-03 | Phase 9.7.6 promoted the final-unit checkout regression with HTTP 201/409. Phase 9.7.7B promoted the remaining regressions for stock-out, cancellation, first-address creation, and switching the default. |
| COR-04 | Phase 9.7.8A promoted coverage for the 151-character product name, 501-character image URL, null description, and fractional-cent price. These inputs now return field-level HTTP 400 errors before persistence. Stored boundary values are verified for creation and updates. |
| COR-05 | Phase 9.7.8A promoted the discount-reference regression. Deleting a category referenced by a discount now returns HTTP 409 and preserves both records. |
| COR-06 | Phase 9.7.7C promoted the reparenting regression with HTTP 200/409 and exactly one committed parent change. Phase 9.7.7D promoted concurrent primary selection with HTTP 204/204 and exactly one committed primary. |
| COR-07 | Before Phase 9.7.5, a failed Identity result triggered compensating deletion after the account committed. An exception left a roleless user and the retry returned 409. Phase 9.7.5 resolved both paths with a registration transaction and verified rollback in the standard suite. |
| COR-08 | Adding an item past Int32 capacity previously committed both quantities and returned HTTP 500 during serialization. Phase 9.7.8B promoted the Application and API regressions. The API rejects excess quantities before writing and still reads, reduces, or removes oversized saved lines. Checkout independently rejects the legacy cart until it is within limits. |

Run regressions by audit ID to inspect their response and persisted-state assertions. Each API run uses a new private database and instance. Replace `Cor0` with the specific ID in the test name, for example `Cor03`, to narrow the run.

```powershell
$env:NEXORA_TEST_SQL = 'LocalDB'
dotnet test .\tests\ECommerce.Api.IntegrationTests -c Release --filter 'FullyQualifiedName~Cor0' --logger 'console;verbosity=detailed' -- xUnit.DiagnosticMessages=true
```

At the stable MVP checkpoint, standard discovery with explicit execution disabled found 410 Application cases and 105 API cases, including both COR-08 regressions. The CI workflow runs the complete projects. The standalone checkout verifier checks the actual preview and submission shape with synthetic authentication and in-memory repositories. The staff catalog verifier uses a separate temporary LocalDB catalog and covers read contracts and product updates. [Checkpoint acceptance and release issues](../docs/stable-mvp.md#acceptance-and-open-issues)

### Remaining stabilization and later coverage

- The bounded login probe did not reproduce the prior intermittent HTTP 500. Its original cause remains unconfirmed. The existing host applies all migrations and verifies the three Identity roles before issuing requests. The probe uses the initialized host, so it does not rule out startup-related or environment-specific failures.
- The two-request races cover specific SQL interleavings. Mixed adjustment and checkout loads, wider contention, and concurrency on other SQL Server configurations remain unmeasured. Keep broader role matrices, scheduled discount edges, staff catalog query counts, delivered-order review eligibility, duplicate review races, moderation aggregate checks, and browser coverage for later work.

## Phase 9.7.5 authentication regressions

| Suite | Coverage |
| --- | --- |
| `AuthenticationTests` and `JwtAccountSecurityTests` | Real JWTs, signature and expiry checks, missing account version, password changes, disabled or deleted accounts, role changes and restoration, and out-of-band membership changes. |
| `LoginProtectionTests` | Identity lockout for all three roles, failure counts and reset, expiry, and survival of already-issued sessions. A fresh test host with small limits exercises the real login and registration middleware, independent policies, CORS, the retry header, and window recovery. The broad integration host uses higher test-only limits. |
| `RegistrationIntegrityTests` | Both COR-07 fault paths run normally. The thrown-exception row was promoted from explicit. The tests prove the user write exists inside the transaction and is invisible to an independent committed reader, then verify rollback and successful registration afterward. A pair of differently cased requests overlaps before the SQL lock and verifies one committed Customer and one HTTP 409. |
| Angular account and authentication specs | Failed password changes preserve the session. Successful changes and revoked-session responses clear it and open sign-in. The login page handles 429 with and without retry information and sends no automatic retry. |

Run the API authentication tests against the usual private LocalDB fixture.

```powershell
$env:NEXORA_TEST_SQL = 'LocalDB'
dotnet test .\tests\ECommerce.Api.IntegrationTests -c Release --filter 'FullyQualifiedName~AuthenticationTests|FullyQualifiedName~JwtAccountSecurityTests|FullyQualifiedName~LoginProtectionTests|FullyQualifiedName~RegistrationIntegrityTests' -- xUnit.DiagnosticMessages=true
```

See the [authentication security guide](../docs/authentication-security.md) for settings, session behavior, and manual acceptance.

## Phase 9.7.6 checkout reliability regressions

- **COR-01.** The preview and placement suites check complete purchase confirmation, rejection of same-total mutations, customer-bound and expiring tokens, no preview writes, restored requests after an ambiguous response, and one purchase per customer/key across concurrent requests and host restarts.
- **Checkout-specific COR-03.** `Cor03_FinalUnitCheckoutCommitsExactlyOneOrderAndRejectsTheOtherAsConflict` is an ordinary test. It verifies the coded SQL contention conflict, one deduction and one order, and the losing cart.
- The Application suite covers deterministic snapshot encoding and replay with no writes. The Angular checkout spec checks preview replacement and cancellation, recovery with the original UUID and request, fresh confirmation, and account isolation. The console verifier uses its in-memory test confirmation implementation and the actual preview route.

```powershell
$env:NEXORA_TEST_SQL = 'LocalDB'
dotnet test .\tests\ECommerce.Api.IntegrationTests -c Release --filter 'FullyQualifiedName~Checkout|FullyQualifiedName~OrderRollbackTests' -- xUnit.DiagnosticMessages=true
```

See the [checkout reliability guide](../docs/checkout-reliability.md) for the API and migration.

## Phase 9.7.7A cart and wishlist concurrency

The focused suite exercises first-cart and first-wishlist creation, overlapping same-product writes, existing quantity increments, and distinct additions. It synchronizes requests before they acquire their SQL lock. A cart-versus-checkout case checks both serialization outcomes and verifies that replay preserves the newly populated cart.

All cart writes share checkout's customer-scoped transaction-owned SQL lock. Wishlist writes use a separate customer-scoped lock. A five-second lock wait can return HTTP 409. These locks coordinate application writes in the same database. They do not reserve stock or replace the existing unique indexes.

```powershell
$env:NEXORA_TEST_SQL = 'LocalDB'
dotnet test .\tests\ECommerce.Api.IntegrationTests -c Release --filter 'FullyQualifiedName~ShoppingContentionTests|FullyQualifiedName~Checkout|FullyQualifiedName~OrderRollbackTests|FullyQualifiedName~AnotherCustomerCannotUpdateOrDeleteAnItemFromOwnersCart' -- xUnit.DiagnosticMessages=true
```

## Phase 9.7.7B order, inventory, and address contention

Order cancellation and fulfillment acquire the same per-order SQL lock before loading the order. Address writes acquire a per-customer SQL lock before reading or changing addresses. These are exclusive, transaction-owned locks with a five-second acquisition timeout. Each path takes one application lock before touching its rows. Checkout and cart writes still share their existing customer lock. Manual inventory keeps its conditional stock update and records the movement in the same transaction.

These mutation transactions translate a pre-commit SQL Server deadlock rollback (1205) into HTTP 409. The logs record the operation and SQL error number or lock result. Commit errors follow the existing error path. The API does not replay mutations, and checkout reloads the saved address list after an address conflict. [SQL Server error 1205](https://learn.microsoft.com/en-us/sql/relational-databases/errors-events/mssqlserver-1205-database-engine-error?view=sql-server-ver17) · [SQL Server application locks](https://learn.microsoft.com/en-us/sql/relational-databases/system-stored-procedures/sp-getapplock-transact-sql?view=sql-server-ver16)

The four promoted COR-03 regressions run in the standard suite. The stock-out regression also covers stock-out competing with adjustment and checks the rollback message and committed ledger. The order and address races meet before taking their application lock and verify exactly one stock restoration, a consistent shipment or cancellation, and one default after concurrent creation, selection, and deletion.

```powershell
$env:NEXORA_TEST_SQL = 'LocalDB'
dotnet test .\tests\ECommerce.Api.IntegrationTests -c Release --filter 'FullyQualifiedName~OrderContentionTests|FullyQualifiedName~OrderRollbackTests|FullyQualifiedName~AddressIntegrityTests|FullyQualifiedName~Checkout|FullyQualifiedName~StockAboveInt32|FullyQualifiedName~MutationOwnershipTests' -- xUnit.DiagnosticMessages=true
```

## Phase 9.7.7C category hierarchy integrity

Category creation, updates, and deletion acquire the same exclusive SQL application lock before reading category or ancestor rows. The transaction owns the lock and waits up to five seconds to acquire it. A single hierarchy-wide lock coordinates moves between branches. Serializable isolation keeps the deletion checks for children and products consistent through commit. The existing contention handling returns HTTP 409 for lock contention or a confirmed pre-commit deadlock rollback. [SQL Server application locks](https://learn.microsoft.com/en-us/sql/relational-databases/system-stored-procedures/sp-getapplock-transact-sql?view=sql-server-ver16) · [SQL Server transaction isolation](https://learn.microsoft.com/en-us/sql/t-sql/statements/set-transaction-isolation-level-transact-sql?view=sql-server-ver16)

The promoted reparenting regression synchronizes both requests before lock acquisition and checks the exact committed parent IDs. The focused cases also verify that child creation and deletion of its proposed parent cannot both commit, that valid moves and roots are allowed, and that a pre-existing cycle is rejected without changing the original rows.

```powershell
$env:NEXORA_TEST_SQL = 'LocalDB'
dotnet test .\tests\ECommerce.Api.IntegrationTests -c Release --filter 'FullyQualifiedName~CatalogIntegrityTests&FullyQualifiedName~Category' -- xUnit.Explicit=off xUnit.DiagnosticMessages=true
```

## Phase 9.7.7D primary-image integrity

Image creation, primary selection, and deletion share a transaction-owned SQL application lock per product with a five-second acquisition timeout. Selection saves the old primary's cleared flag before promoting the target. Deletion saves removal of the primary before promoting the remaining image with the lowest display order and then lowest ID. Both saves belong to the same transaction. Lock contention and confirmed pre-commit deadlock rollbacks return HTTP 409. [SQL Server application locks](https://learn.microsoft.com/en-us/sql/relational-databases/system-stored-procedures/sp-getapplock-transact-sql?view=sql-server-ver16)

The focused tests overlap requests before lock acquisition, verify the filtered index with a direct SQL write, and inject a failure after the old primary has been cleared or deleted. The migration test starts a separate disposable LocalDB instance at migration nine and verifies that duplicate primary rows survive the rejected upgrade.

```powershell
$env:NEXORA_TEST_SQL = 'LocalDB'
dotnet test .\tests\ECommerce.Api.IntegrationTests -c Release --filter 'FullyQualifiedName~ProductImageIntegrityTests|FullyQualifiedName~Cor06_SimultaneousPrimarySelection' -- xUnit.Explicit=off xUnit.DiagnosticMessages=true
```

### Migration and manual acceptance

`20261206135515_AddUniquePrimaryProductImageIndex` adds the filtered unique index `UX_ProductImages_PrimaryPerProduct` on `ProductId` for rows with `IsPrimary = 1`. The migration holds a table lock from its duplicate check through index creation. It stops with SQL error 51001 if duplicates exist and writes no image data. The index enforces at most one primary. If a legacy product has images with no primary, staff can explicitly select one. [EF Core filtered indexes](https://learn.microsoft.com/ef/core/modeling/indexes)

Review the following read-only query on an approved database before upgrading. Pause image writers during remediation and the upgrade. For each returned product, review the image IDs and choose the intended primary. In a separately reviewed data-fix transaction, clear `IsPrimary` from the other rows for those products while preserving every image. Re-run the query and continue when it returns zero rows.

```sql
SELECT [ProductId], COUNT_BIG(*) AS [PrimaryCount]
FROM [ProductImages]
WHERE [IsPrimary] = 1
GROUP BY [ProductId]
HAVING COUNT_BIG(*) > 1;
```

Generate and review the migration script, then apply it to the approved, backed-up target before enabling image writes on the updated API.

```powershell
dotnet ef migrations script 20261206005215_AddCheckoutIdempotency 20261206135515_AddUniquePrimaryProductImageIndex --project ECommerce.Infrastructure --startup-project ECommerce_API
```

For manual acceptance on an isolated test catalog, add a first image and verify that it is primary. Add two more with different display orders, choose a new primary, and reload to verify that only the selection is primary. Delete it and verify that the next image by display order becomes primary. Remove the remaining images and verify that the list is empty. Use two staff sessions to select different primaries on the same product, then reload to verify that only one is primary.

## Phase 9.7.8A product validation and category deletion

Product creation and updates share the same request validation. The API and Application check name length (2–150), description length (up to 2,000), and brand length (up to 100) after trimming. The description must be supplied and can be empty. Product image URLs are trimmed before the 500-character check and must use HTTP or HTTPS without embedded credentials. The staff forms validate the normalized values. The existing product price range of 0.01 to 999,999,999.99 fits within SQL Server's `decimal(18,2)`. Values with nonzero digits beyond cents return HTTP 400. Discount values already enforce the storage precision, and checkout compares the expected total to its calculated total before writing. [ASP.NET Core model validation](https://learn.microsoft.com/en-us/aspnet/core/mvc/models/validation?view=aspnetcore-10.0)

Category deletion checks discount references inside the existing locked transaction, and discount creation or updates with a category target acquire the same lock before validating the target. The race can commit the discount and reject deletion with HTTP 409, or commit deletion and reject the new discount with HTTP 404. The database foreign key remains restrictive. Infrastructure only translates SQL 547 for the discount-to-category constraint in this transaction path. A test forces that exact constraint violation and verifies rollback. [SQL Server foreign keys](https://learn.microsoft.com/en-us/sql/relational-databases/tables/primary-and-foreign-key-constraints?view=sql-server-ver16)

```powershell
$env:NEXORA_TEST_SQL = 'LocalDB'
dotnet test .\tests\ECommerce.Api.IntegrationTests -c Release --filter 'FullyQualifiedName~CatalogValidationTests|FullyQualifiedName~CatalogIntegrityTests|FullyQualifiedName~ProductImageIntegrityTests' -- xUnit.Explicit=off xUnit.DiagnosticMessages=true
cd ECommerce.Client
npm test -- --watch=false --include=src/app/features/staff/staff-catalog.spec.ts --include=src/app/features/staff/discounts/discounts.spec.ts
```

## Phase 9.7.8B cart and checkout numeric limits

| Value | Limit |
| --- | ---: |
| Units per cart product | 100 |
| Total units per cart | 1,000 |
| Distinct products per cart | 100 |
| Catalog unit price | GEL 999,999,999.99 |
| New order gross subtotal and final total | GEL 999,999,999.99 |
| Inventory stock | 0 through 2,147,483,647 |

`CommerceLimits` defines the server policy. The Angular cart helpers mirror the quantity limits for input feedback, and the API supplies the authoritative checkout limit message. The server checks the proposed cart inside its existing transaction lock before persisting additions or increases. Stock can impose a lower quantity limit. Preview and placement both validate the current purchase and use decimal arithmetic for prices, discounts, and totals. The gross cap applies before discounts, including to fully discounted orders. Zero remains a valid total.

The money cap fits SQL Server's `decimal(18,2)` and keeps supported amounts distinguishable to the cent when Angular receives and resubmits a numeric preview. Legacy reads keep their numeric JSON shape. Very large historical amounts can lose cent precision in the browser, while the API reads their stored decimal values. Cart and order summary counts use 64-bit aggregates. A legacy cart can be reduced by setting a line to a valid quantity even when another line still exceeds a limit. Customers can also remove or clear lines. A matching replay returns its stored order before applying the current purchase limits. [SQL decimal precision](https://learn.microsoft.com/en-us/sql/t-sql/data-types/decimal-and-numeric-transact-sql?view=sql-server-ver16) · [ECMAScript Number](https://tc39.es/ecma262/multipage/ecmascript-data-types-and-values.html#sec-ecmascript-language-types-number-type)

```powershell
$env:NEXORA_TEST_SQL = 'LocalDB'
dotnet test .\tests\ECommerce.Api.IntegrationTests -c Release --filter 'FullyQualifiedName~NumericBoundaryTests|FullyQualifiedName~ShoppingContentionTests|FullyQualifiedName~Checkout|FullyQualifiedName~OrderRollbackTests' -- xUnit.DiagnosticMessages=true
cd ECommerce.Client
npm test -- --watch=false --include=src/app/features/shopping/shopping.spec.ts --include=src/app/features/checkout/checkout.spec.ts
```

For manual acceptance on a disposable catalog, stock a low-price product above 100 units. Add 100 and verify the cart rejects an increase, then reduce the quantity and proceed to checkout. Try a product priced at GEL 999,999,999.99 and verify that adding another one-cent item is rejected. Place a valid order and recover it with the same request to verify that it returns the same order without a second stock deduction. The focused SQL tests seed a legacy cart beyond Int32 capacity and verify recovery without using a development database.

## Phase 9.7.9A category image URL validation

Category creation and update trim the optional URL before applying the shared 500-character rule. The service uses the same rule for direct Application calls. The SQL integration cases verify that a padded 500-character URL is stored without padding, a 501-character URL returns an `ImageUrl` validation error with HTTP 400, and rejected writes preserve the original category. Null and omitted images are accepted on create and clear an existing image on update.

```powershell
$env:NEXORA_TEST_SQL = 'LocalDB'
dotnet test .\tests\ECommerce.Api.IntegrationTests -c Release --filter '(FullyQualifiedName~CatalogIntegrityTests&FullyQualifiedName~Category)|FullyQualifiedName~CategoryImageUrl' -- xUnit.DiagnosticMessages=true
```

## Phases 10.1A and 10.1B email service and templates

`EmailTests` and `EmailTemplateTests` run in the standard API test project outside the LocalDB collection. The SMTP cases use in-memory options and a loopback sink on an ephemeral port. They verify configuration, single-part and multipart MIME content, SMTP rejection, strict STARTTLS, timeouts, and cancellation. The template cases verify HTML and plain-text rendering, escaping, optional sections, and safe application links. These tests need no database, Mailpit container, or provider credentials.

```powershell
dotnet test .\tests\ECommerce.Api.IntegrationTests -c Release --filter 'FullyQualifiedName~EmailTests|FullyQualifiedName~EmailTemplateTests'
```

The existing API integration job runs both email classes and includes their results in `api-integration-results`. The standalone Mailpit verifier is opt-in and sends one branded multipart preview to a local sink. [Manual email smoke test](../docs/email-service.md#local-mailpit-smoke-test)

## Phase 10.1C transactional email outbox

`EmailOutboxTests` uses the disposable LocalDB fixture with a fake `IEmailService`. It exercises the hosted worker, transactional commit and rollback, the unique deduplication index, protected payloads, backoff, permanent failure, and competing leases. The concurrency cases pause the fake transport after the claim commits. Lease-expiry tests make a row due in the disposable database instead of waiting for a real lease timeout. `EmailOutboxSettingsTests` covers disabled startup, key validation, and the SMTP timeout budget outside the SQL test collection.

```powershell
$env:NEXORA_TEST_SQL = 'LocalDB'
try {
    dotnet test .\tests\ECommerce.Api.IntegrationTests -c Release --filter 'FullyQualifiedName~EmailOutbox' -- xUnit.DiagnosticMessages=true
} finally {
    Remove-Item Env:NEXORA_TEST_SQL
}
```

Expect all eleven migrations to apply and the disposable database and instance to be removed. Both test classes run in the existing CI job and their results are included in `api-integration-results`. [Outbox configuration and guarantees](../docs/email-service.md#transactional-email-outbox)

## Phase 10.1D1 customer order email

`OrderNotificationTests` verifies the Application template inputs, order snapshots, failure to find an eligible recipient, and the event keys. The SQL `OrderEmailNotificationTests` uses the real API and outbox with a fake sender. It checks checkout replay, fulfillment, both cancellation paths, concurrent confirmation, transport failure after commit, and disabled or unconfirmed recipients. A save interceptor forces a rollback after the order mutation and email have both been written inside the transaction. The test verifies that neither change commits.

```powershell
dotnet test .\tests\ECommerce.Application.Tests -c Release --filter 'FullyQualifiedName~OrderNotificationTests'
$env:NEXORA_TEST_SQL = 'LocalDB'
try {
    dotnet test .\tests\ECommerce.Api.IntegrationTests -c Release --filter 'FullyQualifiedName~OrderEmailNotificationTests' -- xUnit.DiagnosticMessages=true
} finally {
    Remove-Item Env:NEXORA_TEST_SQL
}
```

Expect eleven migrations and LocalDB cleanup. Both classes run in the existing CI jobs. The optional Mailpit walkthrough checks delivery and the storefront link using synthetic accounts in a separate disposable database. [Manual order email acceptance](../docs/email-service.md#manual-order-email-acceptance-with-mailpit)

## Phase 10.1D2 password change security email

`PasswordChangeEmailNotificationTests` exercises the real Identity and outbox stores in disposable LocalDB with a fake sender. It checks credential-free message content, confirmation and disabled settings, password validation, successive and concurrent changes, SMTP failure after commit, and JWT revocation. One test forces an actual SQL unique-index failure while inserting the outbox row and checks that the old password and JWT remain valid after rollback. `JwtAccountSecurityTests` covers the existing account-version rules with notifications disabled.

```powershell
$env:NEXORA_TEST_SQL = 'LocalDB'
try {
    dotnet test .\tests\ECommerce.Api.IntegrationTests -c Release --filter 'FullyQualifiedName~PasswordChangeEmailNotificationTests|FullyQualifiedName~JwtAccountSecurityTests' -- xUnit.DiagnosticMessages=true
} finally {
    Remove-Item Env:NEXORA_TEST_SQL
}
```

Expect eleven migrations and successful cleanup. The standard integration CI job runs these cases with synthetic accounts and a fake sender. [Manual password email check](../docs/email-service.md#manual-password-email-check)

## Phase 10.1D3A staff new-order email

`StaffNotificationSettingsTests` checks startup defaults, recipient validation, and the storefront URL requirement. `StaffOrderNotificationTests` runs checkout against disposable LocalDB with a fake sender. It verifies independent staff and customer eligibility, normalized recipient deduplication, distinct outbox keys, the staff message, idempotent and concurrent replay, rollback after outbox writes, and delivery failure after checkout commits. The existing CI jobs discover these tests automatically.

```powershell
$env:NEXORA_TEST_SQL = 'LocalDB'
try {
    dotnet test .\tests\ECommerce.Api.IntegrationTests -c Release --filter 'FullyQualifiedName~StaffNotificationSettingsTests|FullyQualifiedName~StaffOrderNotificationTests' -- xUnit.DiagnosticMessages=true
} finally {
    Remove-Item Env:NEXORA_TEST_SQL
}
```

Expect eleven migrations and successful cleanup. The optional Mailpit walkthrough covers the staff link and MIME alternatives through synthetic checkout. [Manual staff new-order check](../docs/email-service.md#manual-staff-new-order-check)

## Phase 10.1D3B staff stock email

`StockNotificationTests` uses the real movement workflow, disposable LocalDB, and a fake sender. It covers threshold boundaries, repeated reductions, direct depletion, minimum zero, recovery and subsequent crossings, inactive products, independent switches, and normalized recipients. It also verifies checkout replay, cancellation, concurrent stock writes, rollback after the alert insert, and SMTP retry after commit. `StaffNotificationSettingsTests` checks validation for all three staff notification switches.

Run the entire API suite after changes to the shared movement workflow.

```powershell
dotnet build ECommerce.slnx -c Release
dotnet test .\tests\ECommerce.Application.Tests -c Release --no-build
$env:NEXORA_TEST_SQL = 'LocalDB'
try {
    dotnet test .\tests\ECommerce.Api.IntegrationTests -c Release --no-build -- xUnit.DiagnosticMessages=true
} finally {
    Remove-Item Env:NEXORA_TEST_SQL
}
```

Expect eleven migrations and successful cleanup of the disposable databases and instances. [Manual staff stock alert check](../docs/email-service.md#manual-staff-stock-alert-check)

For one browser and Mailpit run covering all nine notifications, use the [consolidated email integration acceptance walkthrough](../docs/email-integration-acceptance.md).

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

Artifacts are retained for 10 days. Failed runs can still upload reports produced before the failure. Use the step logs if setup failed before a report was written. The uploads are limited to test results and Application coverage. The unit job uses `xUnit.Explicit=off`, and the API job uses xUnit's default to exclude explicit cases. The reproduction commands above run those cases separately.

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
