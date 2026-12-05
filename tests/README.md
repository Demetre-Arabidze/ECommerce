# Nexora backend tests

## Projects

| Project | What it exercises |
| --- | --- |
| `ECommerce.Api.IntegrationTests` | Discoverable xUnit tests using ASP.NET Core TestServer, real Identity and JWTs, and migrated SQL Server LocalDB. |
| `ECommerce.Checkout.Verification` | Console verifier for checkout HTTP validation and pricing edge cases using in-memory repositories and transaction fakes. |
| `ECommerce.StaffCatalog.Verification` | Console verifier for staff catalog queries using fixture authentication and a randomly named LocalDB database. |

## Prerequisites

Use Windows, the .NET 10 SDK, and SQL Server Express LocalDB with `SqlLocalDB.exe` available on `PATH`. Run `sqllocaldb versions` to confirm that a LocalDB version is installed. Use a .NET 10-capable Visual Studio installation for Test Explorer. The test suite requires an explicit `NEXORA_TEST_SQL=LocalDB` opt-in in the test runner's environment. Missing configuration or unavailable SQL fails setup with an error.

## Run from the repository root

```powershell
$env:NEXORA_TEST_SQL = 'LocalDB'
dotnet test .\ECommerce.slnx -c Release
dotnet test .\tests\ECommerce.Api.IntegrationTests -c Release --filter 'FullyQualifiedName~CheckoutTests'
dotnet test .\tests\ECommerce.Api.IntegrationTests -c Release --list-tests
```

To run one method, use a filter such as `'FullyQualifiedName~MismatchedTotalConflicts'`. To show setup and cleanup diagnostics, append `--logger 'console;verbosity=detailed' -- xUnit.DiagnosticMessages=true`. The only test-host setting you provide is the LocalDB opt-in. Test identities and signing settings are generated at runtime.

In Visual Studio, open `ECommerce.slnx` from a Developer PowerShell that has the opt-in set, for example `devenv .\ECommerce.slnx`. Build the solution, open **Test > Test Explorer**, and run the integration tests. Start a new Visual Studio process if an existing one was launched before setting the variable.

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

- Checkout's missing, null, and negative input cases, rounded percentage pricing, insufficient stock, and zero-total orders remain in its console verifier. Port the request contracts to API tests and put the pricing combinations in focused Application tests.
- The staff catalog verifier retains combined filters, stable pagination, query-count bounds, pricing and rating enrichment, image ordering, specifications, and reactivation. Preserve the SQL assertions when moving these into xUnit.
- Review moderation's earlier temporary SQL harness remains separate. Port delivered-order eligibility, duplicate reviews, hidden/public visibility and ratings, role checks, deletion, and re-review into checked-in xUnit scenarios. The current automated suite has no dependency on that harness.
