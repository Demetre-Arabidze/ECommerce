# Checkout preview, idempotency, and recovery

## HTTP contract

Both endpoints require an authenticated Customer. The API resolves the customer ID from the JWT and validates the current account before handling either request.

| Request | Body | Response |
| --- | --- | --- |
| `POST /api/orders/checkout-preview` | `addressId` and `paymentMethod` (`1`, cash on delivery) | HTTP 200 with `purchase`, `confirmationToken`, and UTC `expiresAt` |
| `POST /api/orders` | `addressId`, `paymentMethod`, required numeric `expectedTotalAmount`, `confirmationToken`, and `idempotencyKey` | HTTP 201, `OrderDto`, and `Location: /api/orders/my/{id}` |

The preview returns the selected address and its shipping snapshot, payment method, GEL currency, product IDs and names, quantities, original and final unit prices, applied discount IDs and names, line discounts and totals, subtotal, shipping, tax, and total payable. Shipping and tax are both zero. Preview reads the cart and pricing data and does not reserve stock or change the cart.

The key is a client-generated non-empty UUID in the 36-character hyphenated format. It is scoped to the authenticated customer. Keep the original key and exact request fields when recovering a purchase. The server returns the existing order on a matching replay, including its current fulfillment or payment status and the historical purchase snapshots. Both the initial and replay responses use the same status and order URL. A materially different request under the same key receives HTTP 409 with `checkout_key_conflict`. A freshly issued confirmation token constitutes a different submission even if the quoted details are identical.

| Failure | Response |
| --- | --- |
| Missing or malformed request fields or key | HTTP 400 |
| Missing or unowned shipping address | HTTP 404 |
| Invalid or stale purchase confirmation | HTTP 409 with `checkout_confirmation_required` |
| Expired confirmation for a new purchase | HTTP 409 with `checkout_confirmation_expired` |
| Unavailable product or insufficient stock | HTTP 409 with the relevant business error |
| Customer lock temporarily unavailable | HTTP 409 with `checkout_in_progress` |
| SQL Server rolled back checkout as a deadlock victim before commit | HTTP 409 with `checkout_contention` |

Checkout-specific conflicts include a `Code` field in the existing Pascal-case error envelope.

After an uncertain response, retry the same request. A committed replay is resolved before cart, price, address or token expiry validation. If the original request never committed and its confirmation has since expired, the server asks for a new preview. The browser then requires review and a new Place order action. The API does not automatically retry an uncertain commit.

## Confirmation and transaction

Preview and placement share one purchase builder and use the existing pricing, availability, address ownership and money-limit rules. The fingerprint covers the selected address ID and all shipping fields, cash-on-delivery selection, currency, shipping, tax and totals. It includes product IDs and names, quantities, original and final unit prices, and applied discount identity and amounts. Line totals follow from those inputs. The builder sorts lines by product ID and canonicalizes decimals without binary floating-point conversions. Unrelated account or catalog changes, stock changes that leave sufficient availability, and display-only address flags do not change the fingerprint.

The opaque `v1` token uses AES-GCM with a random nonce and a purpose-derived key from the existing API signing key. It protects the caller's ID, the snapshot fingerprint, and a ten-minute expiry. The token carries no readable shipping details. Keep the configured signing key stable across API instances to accept fresh confirmations across hosts. Rotation can invalidate unused previews. A committed request with the original exact token can still replay after rotation, subject to current JWT authentication. [AES-GCM nonce and authentication requirements](https://learn.microsoft.com/dotnet/api/system.security.cryptography.aesgcm.encrypt?view=net-10.0)

Final checkout uses one Serializable transaction and acquires a SQL application lock for the customer before checking the submitted key. The lock has a five-second wait limit and serializes different keys against the same cart too. The idempotency lookup uses Read Committed under that customer lock to avoid range-locking absent keys for other customers. The order stores a submission fingerprint over the expected total, address ID, payment and original token. Order and item snapshots, the key, inventory movements, and cart clearing commit together. SQL Server error 1205 inside the transaction body is reported as a recoverable checkout conflict. Unknown commit outcomes remain eligible for same-key recovery. [SQL Server deadlock error 1205](https://learn.microsoft.com/sql/relational-databases/errors-events/mssqlserver-1205-database-engine-error?view=sql-server-ver17)

## Schema and manual migration

`20261206005215_AddCheckoutIdempotency` adds nullable `CheckoutKey` (`uniqueidentifier`) and `CheckoutRequestFingerprint` (`char(64)`) columns to `Orders`. A filtered unique index enforces one order per user and key, and a check constraint requires both values or neither. Historical rows retain their existing order IDs and snapshots and have no checkout identity. Earlier migrations are preserved. [EF Core filtered indexes](https://learn.microsoft.com/ef/core/modeling/indexes)

Review and back up the target database before applying the migration. Configure the API for an explicitly approved database and verify the expected server and database names before executing the update. Use the normal configuration provider for the database and existing JWT settings.

```powershell
dotnet ef migrations script 20261130150632_AddOrderDiscountSnapshots 20261206005215_AddCheckoutIdempotency --project ECommerce.Infrastructure --startup-project ECommerce_API
dotnet ef database update 20261206005215_AddCheckoutIdempotency --project ECommerce.Infrastructure --startup-project ECommerce_API
```

Deploy the matching API and Angular client together. Older checkout clients cannot place orders under the new contract.

## Angular recovery and acceptance

Angular cancels obsolete preview requests and only enables placement for the current preview. A deliberate Place order generates one UUID. The original request is saved by API and customer ID in tab session storage before submission. The record contains an opaque token, address ID, total, method and UUID. Browser reload can recover the matching customer's purchase, even when the cart is already empty. Account switching hides the previous customer's record. Tab closure or blocked browser storage limits recovery after leaving the page.

1. Use an approved disposable database and a synthetic Customer. Open Checkout, change the shipping selection, and verify that the preview refreshes for the selected address.
2. Place an order and verify the order number, original snapshots, cart refresh, stock deduction, and one ledger movement.
3. Using the same test setup, interrupt a checkout response, then click **Recover order**. Verify that a committed purchase opens the same order and no stock is deducted twice. Reload the checkout page before recovering to check tab-session persistence.
4. Edit the reviewed address or change a line's price or quantity after the preview. Verify the API rejects stale confirmation. Review the new preview, confirm the updated details, and choose Place order again.
5. Test an expired preview and the last-unit race using the isolated API suite. Those tests control expiry without waiting ten minutes.

Cash on delivery is the only supported payment method. Preview does not reserve stock, and inventory, cancellation and address-contention handling outside checkout remains separate. The browser displays monetary amounts using JavaScript numbers. The API compares money as decimals, so a total it cannot represent exactly in the browser can be rejected by the additional monetary assertion.
