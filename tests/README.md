# Nexora backend tests

## Projects

| Project | What it exercises |
| --- | --- |
| `ECommerce.Application.Tests` | xUnit unit tests for pricing, discounts, orders, inventory, carts, wishlists, and selected request DTO constraints. Runs with the .NET 10 SDK alone. |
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
dotnet test .\tests\ECommerce.Application.Tests -c Release --settings .\tests\ECommerce.Application.Tests\coverage.runsettings --collect 'XPlat Code Coverage'
```

Coverlet writes `coverage.cobertura.xml` in the unit project's `TestResults` directory. The coverage settings include the Application assembly. Group entries by service source file when reading per-service numbers because the report includes compiler-generated async state machines as separate class entries. The assembly totals also include services outside this phase. There is no pass threshold.

NSubstitute supplies repository results and verifies interactions that affect behavior, including a single batched pricing query and the absence of writes on rejected requests. The tests run the real services, domain entities, decimal calculations, and Mapster configuration. Keep future tests with the service they exercise in this project, and share setup only where it expresses common test data. Separate DTO annotation tests from service rules when they own different behavior.

`Orders/` separates checkout, retrieval, fulfillment, and cancellation. `Inventory/`, `Cart/`, and `Wishlist/` follow their service boundaries. The transaction substitute invokes the real callback so the tests can inspect operation ordering and conflict propagation. Pricing inputs are fixed where the service consumes prices. A saved cart or wishlist line is reloaded with its product navigation populated. These doubles cover service coordination and mapping. SQL rollback, locks, query filters, and EF relationship loading require database tests.

### Deferred SQL and API cases

- For checkout and cancellation, test rollback after a later inventory write fails, simultaneous orders for the final unit, and competing staff and customer cancellations. Keep stale same-total confirmation and durable replay under COR-01 and transaction contention under COR-03.
- For cart and wishlist, verify the SQL owner filters, concurrent increments and first-container creation, and duplicate constraints under COR-02.
- For inventory, verify the conditional stock update, the requirement for an active transaction, stock overflow rejection, and committed movement history. Verify monetary storage and the end-to-end cart response at the limits under COR-08.
- For discounts, test enabled and disabled state before, at, and after schedule boundaries with a fixed UTC instant passed directly to the repository. Its query includes the start instant and excludes the end instant. Exact timing through the pricing service requires a controllable clock because it uses `DateTime.UtcNow`.
- At the API boundary, test ASP.NET Core model binding and role policies. Retain direct DataAnnotations tests for DTO rules and SQL tests for persistence constraints.

### Known failing case

`GetCartAsync_Cor08_AggregateOfValidQuantitiesShouldRemainReadable` is an explicit regression case. Two saved lines have valid per-product stock and quantities of `int.MaxValue` and `1`. Accessing `CartDto.TotalItems` throws `OverflowException`. Run it separately while COR-08 is open.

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

## Remaining verifier coverage

- Checkout's missing, null, and negative input cases, insufficient stock, and acceptance of zero-total orders remain in its console verifier. The Application suite covers discount rounding and calculations that produce a zero price. Port the remaining checkout contracts to API tests.
- The staff catalog verifier retains combined filters, stable pagination, query-count bounds, pricing and rating enrichment, image ordering, specifications, and reactivation. Preserve the SQL assertions when moving these into xUnit.
- Review moderation's earlier temporary SQL harness remains separate. Port delivered-order eligibility, duplicate reviews, hidden/public visibility and ratings, role checks, deletion, and re-review into checked-in xUnit scenarios. The current automated suite has no dependency on that harness.
