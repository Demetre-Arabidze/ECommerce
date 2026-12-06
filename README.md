# Nexora E-commerce

Nexora is a .NET 10 and Angular 22 e-commerce MVP. Customers can browse the catalog, save products, manage a cart and shipping addresses, place cash-on-delivery orders, and review products from delivered orders. Admins and StoreManagers use the staff dashboard to manage products, categories, images, inventory, automatic discounts, order fulfillment, and review moderation.

## Architecture

| Project | Responsibility |
| --- | --- |
| `ECommerce.Domain` | Entities and domain enums |
| `ECommerce.Application` | Use cases, DTOs, business limits, pricing, and persistence contracts |
| `ECommerce.Infrastructure` | EF Core and SQL Server, migrations, repositories, Unit of Work, ASP.NET Core Identity, JWT issuance, and checkout confirmation |
| `ECommerce_API` | HTTP controllers, request validation, authentication and role authorization, rate limiting, and error responses |
| `ECommerce.Client` | Angular storefront and staff UI with lazy routes, standalone components, Signals, RxJS, reactive forms, and SCSS |

The API validates the signature and current account security version on authenticated requests. Password and role changes invalidate old tokens when the account version changes. Identity lockout and API request limits protect login, and registration creates the account and Customer role in one transaction. [Authentication security](docs/authentication-security.md)

Checkout requires a server preview, a customer-bound confirmation token, and a purchase UUID. A matching replay returns the committed order without another stock deduction or cart clear. SQL transactions coordinate cart and checkout by customer, wishlist and addresses by customer, cancellation and fulfillment by order, image changes by product, and category hierarchy writes with category-targeted discounts. Database uniqueness and conditional stock updates enforce the associated invariants. [Checkout contract](docs/checkout-reliability.md) · [Concurrency and regression coverage](tests/README.md#phase-974-critical-sql-integration-tests)

## Run and verify

- [Disposable API and Angular startup, smoke checklist, and acceptance gates](docs/stable-mvp.md)
- [Development database backup, migration preflight, upgrade, and verification](docs/database-upgrade.md)
- [Application, LocalDB API, Angular, and GitHub Actions verification](tests/README.md#github-actions-ci)
- [Angular feature reference](ECommerce.Client/README.md)

Cart limits are 100 units per product, 1,000 total units, and 100 distinct products. Catalog prices and new order gross subtotal and final total are capped at GEL 999,999,999.99. Oversized legacy carts remain readable and can be reduced or cleared. [Numeric policy and boundary tests](tests/README.md#phase-978b-cart-and-checkout-numeric-limits)

## MVP scope

The application supports cash on delivery and automatic discounts. Online payments, email notifications, refresh tokens, password recovery, coupons, advanced reporting, and browser automation are deferred. Stock previews are informational until checkout commits. [Hosting prerequisites and known limits](docs/stable-mvp.md#production-hosting)
