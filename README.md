# Nexora — E-commerce Platform

**A full-stack electronics e-commerce application built with ASP.NET Core, Angular and SQL Server.**

![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)
![Angular 22](https://img.shields.io/badge/Angular-22-DD0031)
![TypeScript](https://img.shields.io/badge/TypeScript-3178C6)
![SQL Server](https://img.shields.io/badge/SQL%20Server-CC2927)
![CI](https://github.com/Demetre-Arabidze/ECommerce/actions/workflows/ci.yml/badge.svg)

## Overview

Nexora is an electronics retail platform developed as a graduation project. It provides an English-language customer storefront with prices in Georgian lari (GEL), together with a role-based staff administration interface.

The project demonstrates the development of a full-stack business application using Clean Architecture, REST APIs, relational database design, secure authentication, transactional workflows, automated testing and continuous integration. Particular attention is given to reliable checkout, inventory consistency and asynchronous email notifications.

## Features

### Customer storefront

- Registration, login, profile management and password changes.
- Hierarchical product categories, product search, filtering, sorting and pagination.
- Product details, image galleries, specifications, ratings and availability.
- Wishlist, shopping cart and saved shipping addresses.
- Automatic product, category and storewide discounts.
- Server-calculated checkout preview and cash-on-delivery orders.
- Order history, order details and cancellation of eligible orders.
- Product ratings and reviews after a qualifying delivered purchase.
- Responsive Angular interface for desktop and mobile browsers.

### Staff administration

- Role-based access for Admin and StoreManager accounts.
- Dashboard with catalog, inventory, order and sales summaries.
- Product creation, editing and deactivation; category hierarchy management.
- Product image URL management, primary images and specifications.
- Stock receipts, stock withdrawals, inventory adjustments and movement history.
- Discount configuration with percentage or fixed GEL amounts, targeting and scheduled validity.
- Order fulfillment, payment receipt recording and eligible order cancellation.
- Product review moderation.

### Email notifications

Nexora includes reusable HTML and plain-text templates, SMTP delivery through MailKit, and a database-backed transactional outbox. Notifications are opt-in and disabled by default.

| Audience | Notification events |
| --- | --- |
| Customers | Order placed, confirmed, shipped, delivered and cancelled; password changed |
| Staff | New order, low stock and out of stock |

The nine notification types were exercised manually with synthetic accounts and a local Mailpit inbox, including SMTP failure and subsequent recovery. This is a development acceptance walkthrough, not a certification of every individual security or presentation check.

## Technology stack

| Area | Technologies |
| --- | --- |
| Backend | C#, .NET 10, ASP.NET Core Web API |
| Frontend | Angular 22, TypeScript, RxJS, Signals, standalone components, SCSS |
| Database | Microsoft SQL Server, Entity Framework Core, migrations |
| Authentication | ASP.NET Core Identity, JWT Bearer authentication, role-based authorization |
| Mapping | Mapster |
| Email | MailKit, MimeKit, SMTP, transactional outbox, Mailpit for local verification |
| API documentation | OpenAPI / Swagger |
| Testing | xUnit, NSubstitute, Coverlet, ASP.NET Core TestServer, SQL Server LocalDB, Vitest |
| CI | GitHub Actions |

## Architecture

The solution separates business rules from infrastructure and presentation concerns using Clean Architecture principles.

```mermaid
flowchart TB
    Client[Angular storefront and staff UI] -->|HTTPS / REST / JWT| API[ASP.NET Core Web API]
    API --> App[Application layer]
    App --> Domain[Domain layer]
    API --> Infra[Infrastructure / dependency wiring]
    Infra --> App
    Infra --> Domain
    Infra --> SQL[(SQL Server)]
    Infra --> SMTP[SMTP relay]
```

| Project | Responsibility |
| --- | --- |
| `ECommerce.Domain` | Domain entities and enumerations |
| `ECommerce.Application` | Business workflows, DTOs, service and repository contracts, validation, pricing and mapping |
| `ECommerce.Infrastructure` | EF Core persistence, repositories, Unit of Work, Identity, JWT generation, email delivery, outbox processing and seeders |
| `ECommerce_API` | REST controllers, dependency injection, authentication, authorization, rate limiting and HTTP error handling |
| `ECommerce.Client` | Angular storefront and staff UI, routing, forms, state and API integration |
| `tests` | Application unit tests, API integration tests and verification tools |
| `docs` | Setup instructions, design notes and acceptance guides |

The diagram shows application dependencies and external integrations, rather than every individual class or runtime request.

## Technical highlights

### Transactional checkout and inventory

Checkout starts with a server-priced preview and a customer-bound confirmation token. Order placement revalidates the purchase, records price and discount snapshots, deducts stock and clears the cart in a coordinated transaction. A purchase UUID acts as an idempotency key: a matching replay returns the committed order instead of creating a duplicate order or deducting stock twice.

Inventory operations maintain stock movement records. Conditional updates, database constraints and transactional coordination protect against invalid stock changes and competing operations. Eligible order cancellations restore inventory.

### Authentication and authorization

ASP.NET Core Identity handles passwords and accounts. JWT validation checks the current account security version and role state. Password and role changes can invalidate old tokens; lockout and rate limiting protect authentication endpoints. Customer, Admin and StoreManager permissions are enforced by the API, not only by the UI.

### Reliable asynchronous email

```mermaid
flowchart LR
    Event[Business operation] --> Tx[Database transaction]
    Tx --> Data[(Business records)]
    Tx --> Outbox[(Encrypted outbox)]
    Outbox --> Worker[Background worker]
    Worker --> SMTP[SMTP server]
    SMTP --> Result[Record outcome / retry]
    Result -. Retry when eligible .-> Outbox
```

Business changes and their notification records are committed together. The background worker claims queued messages, sends them through SMTP and records results. Encrypted payloads, bounded retry delays, leases and duplicate-event protection support reliable delivery without holding a business transaction open during SMTP calls.

Delivery uses at-least-once semantics: a duplicate remains possible if SMTP accepts a message before the application can record its success.

### Pricing and data integrity

The backend calculates discount eligibility and order totals using decimal monetary values. Historical orders retain their pricing snapshots. Stock movements, unique primary product images, category hierarchy validation, address ownership and purchase-based review eligibility help preserve consistent data.

## Getting started

These instructions are for local Windows development. Use a dedicated development database that you own, never a production database. For an existing database, follow the backup and upgrade guide before applying migrations.

### Prerequisites

- .NET 10 SDK and EF Core CLI 10.0.15 (the documented migration tooling version).
- SQL Server Express or SQL Server Express LocalDB.
- Node.js 24.22.3 and npm 11.19.1 (the documented frontend/CI versions).
- Git and a .NET 10-compatible IDE, such as Visual Studio or VS Code.
- Optional: Docker and Mailpit for local email testing.

### 1. Clone and restore

```powershell
git clone https://github.com/Demetre-Arabidze/ECommerce.git
cd ECommerce
dotnet restore ECommerce.slnx
```

Access to the repository and the branch containing this README is required.

### 2. Configure the backend

The API needs a SQL Server connection string and a JWT signing secret. Configure these through ASP.NET Core User Secrets rather than committing credentials. Use the following example for a **new, dedicated local development database**; substitute your own approved instance and catalog when appropriate.

```powershell
$env:DOTNET_ENVIRONMENT = 'Development'
$env:ASPNETCORE_ENVIRONMENT = 'Development'

$connection = 'Server=(localdb)\MSSQLLocalDB;Database=NexoraDevelopment;Integrated Security=True;Encrypt=True;TrustServerCertificate=True'
dotnet user-secrets set 'ConnectionStrings:DefaultConnection' $connection --project ECommerce_API

$key = New-Object byte[] 32
$rng = [Security.Cryptography.RandomNumberGenerator]::Create()
try { $rng.GetBytes($key) } finally { $rng.Dispose() }
dotnet user-secrets set 'JwtSettings:Secret' ([Convert]::ToBase64String($key)) --project ECommerce_API
[Array]::Clear($key, 0, $key.Length)
dotnet user-secrets set 'JwtSettings:Issuer' 'Nexora' --project ECommerce_API
dotnet user-secrets set 'JwtSettings:Audience' 'NexoraClient' --project ECommerce_API
dotnet user-secrets set 'JwtSettings:AccessTokenExpiryMinutes' '60' --project ECommerce_API
```

The certificate trust option is for local development only. Do not regenerate a working signing secret on every startup. Email delivery and the outbox worker are disabled by default; keep them disabled unless deliberately configuring the local email walkthrough.

For a development Admin account, configure `SeedAdmin:Email` and `SeedAdmin:Password` in User Secrets before starting the API. Choose a unique local test email and a strong password; never commit or publish the password. Normal startup initializes Identity roles and can bootstrap the configured development Admin.

### 3. Apply database migrations

If the database already exists, first verify the target and follow [the database upgrade guide](docs/database-upgrade.md).

Install the documented EF CLI version if it is not already available:

```powershell
dotnet tool install --global dotnet-ef --version 10.0.15
```

Then apply the current migrations to the approved development target:

```powershell
dotnet ef database update --project ECommerce.Infrastructure --startup-project ECommerce_API --context ApplicationDbContext --connection $connection
```

The graduation checkpoint includes eleven migrations, ending with `20261206181420_AddEmailOutbox`. Do not downgrade a newer database to this checkpoint.

### 4. Start the API

```powershell
dotnet dev-certs https --trust
dotnet run --project ECommerce_API --launch-profile https
```

- API: <https://localhost:7069>
- Swagger: <https://localhost:7069/swagger>
- Public catalog check: <https://localhost:7069/api/categories>

### 5. Start the Angular frontend

Open a second terminal at the repository root:

```powershell
cd ECommerce.Client
npm.cmd ci
npm.cmd start
```

- Storefront: <http://localhost:4200>
- Staff dashboard: <http://localhost:4200/staff/dashboard> (staff authentication required)

## Demo catalog

Nexora includes an explicit, reusable demo catalog workflow. It is not executed automatically on API startup.

| Dataset | Fresh-catalog target |
| --- | ---: |
| Parent categories | 6 |
| Subcategories | 24 |
| Electronics products | 72 |
| Product specifications | 432 |
| Opening stock movements | 58 |
| Discounts | 5 |

The catalog contains illustrative GEL prices, healthy and low-stock examples, out-of-stock products and inactive products. Separate opt-in commands create the base catalog (`--seed-demo-catalog`), enrich it (`--enrich-demo-catalog`) and associate approved local images (`--seed-demo-images`). These commands preserve pre-existing records and require explicit development target verification. Local SQL Server Express requires an additional database approval.

The existing development database was successfully backed up, upgraded and populated during the graduation preparation: 29 categories, 69 products, 56 opening stock movements, 414 specifications and four discounts were added. A pre-existing Smartphones category conflict and its three dependent products were safely skipped. The populated storefront was manually observed. Actual additions on another database may differ.

Image seeding is implemented, but a complete approved photo collection is not bundled. Unmapped products and categories use the existing placeholders. Prices and seeded specifications are illustrative, not verified retail offers or manufacturer specifications.

See [Demo catalog setup and safety instructions](docs/demo-catalog.md) before executing any seeder.

## Testing and continuous integration

Application tests cover service behavior, validation, pricing, checkout, inventory and other business rules. API integration tests use real Identity, JWT validation and migrated, disposable SQL Server LocalDB databases. Angular tests use Vitest. GitHub Actions builds and tests the backend and frontend and runs database integration checks on Windows, together with dependency audits.

Run the backend checks from the repository root:

```powershell
dotnet build ECommerce.slnx -c Release
dotnet test tests/ECommerce.Application.Tests -c Release
```

For SQL integration tests, install LocalDB first and use the explicit opt-in:

```powershell
$env:NEXORA_TEST_SQL = 'LocalDB'
try {
    dotnet test tests/ECommerce.Api.IntegrationTests -c Release
} finally {
    Remove-Item Env:\NEXORA_TEST_SQL -ErrorAction SilentlyContinue
}
```

For the frontend, from the repository root:

```powershell
cd ECommerce.Client
npm.cmd ci
npm.cmd run build
npm.cmd test -- --watch=false
```

A recorded full local backend regression during catalog enrichment passed 422 Application tests and 240 API integration tests (662 total). Subsequent image and SQL Express seeder changes had focused verification. Consult [GitHub Actions](https://github.com/Demetre-Arabidze/ECommerce/actions) for the results of the actual revision being reviewed rather than treating those historical counts as the current total.

See [Testing documentation](tests/README.md) for additional test commands and fixture requirements.

## Documentation

| Guide | Description |
| --- | --- |
| [Authentication security](docs/authentication-security.md) | JWT account checks, authentication safeguards and verification |
| [Checkout reliability](docs/checkout-reliability.md) | Checkout preview, idempotency and transaction contracts |
| [Database upgrade](docs/database-upgrade.md) | Backup, migration preflight and safe upgrades |
| [Email service](docs/email-service.md) | SMTP settings, templates and Mailpit smoke testing |
| [Email acceptance](docs/email-integration-acceptance.md) | Current eleven-migration disposable environment and manual notification walkthrough |
| [Demo catalog](docs/demo-catalog.md) | Safe development database seeding, enrichment and images |
| [MVP checkpoint](docs/stable-mvp.md) | Historical ten-migration smoke checklist and hosting considerations |
| [Frontend documentation](ECommerce.Client/README.md) | Angular application reference |
| [Testing documentation](tests/README.md) | Test suites, SQL fixtures and CI |

## Current scope and future improvements

Nexora is a graduation-project MVP intended for local development and demonstration. Cash on delivery is implemented; online card payments and refunds are not. Email notifications are implemented, while account verification, password recovery and refresh-token sessions remain future work. Other planned improvements include image uploading and managed storage, product variants, coupons, expanded reporting, browser end-to-end automation and production deployment hardening.

No claim of production readiness or live payment processing is made. Real SMTP delivery, public hosting, secret management, backup recovery and operational monitoring need appropriate deployment configuration and verification.

## Author

**Demetre Arabidze**  
Graduation project — Nexora E-commerce Platform  
[GitHub profile](https://github.com/Demetre-Arabidze)
