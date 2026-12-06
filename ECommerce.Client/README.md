# Nexora storefront

Nexora is the visual identity of the existing `ecommerce-client` Angular 22 application. The Angular client includes a storefront and product catalog, shared light and dark themes, authentication, and a staff layout.

## Run locally

Use Node.js 24.22.3 and npm 11.19.1, or compatible versions. Run these commands from the repository root.

```powershell
cd ECommerce.Client
npm ci
npm start
```

Open [the storefront](http://localhost:4200), [the staff dashboard](http://localhost:4200/staff), or [the development API check](http://localhost:4200/dev/api-check). Product search opens the catalog. Cart and wishlist require the Customer role. Staff routes require Admin or StoreManager. The dashboard, products, categories, inventory, and orders are connected to the API.

From the repository root in a second terminal, start the backend with `dotnet run --project ECommerce_API --launch-profile https`. If the browser does not trust the local development certificate, run `dotnet dev-certs https --trust` and verify that [the categories endpoint](https://localhost:7069/api/categories) opens directly. The storefront and diagnostic page use this endpoint. Start Angular on `localhost:4200` to match the backend's development CORS policy.

The theme initially follows your system setting. The theme button saves an explicit override in this browser's local storage and applies it across both layouts.

## Authentication

[Sign in](http://localhost:4200/login) with an authorized test account or open [registration](http://localhost:4200/register). The browser uses the API response from POST /api/auth/login or POST /api/auth/register to establish the session. Registration signs in the Customer assigned by ASP.NET Core Identity. The account page reads GET /api/users/me.

The browser keeps the JWT and session metadata in sessionStorage for the current tab. Refresh restores the saved session, and the API checks the account and roles when it receives the JWT. An authenticated HTTP 401 clears the session that sent the request. A cross-site scripting flaw on Nexora's origin could expose the saved JWT. Logout clears the browser copy, and the API still accepts other valid copies. See the [authentication security guide](../docs/authentication-security.md) for session invalidation, login protection, and manual checks.

### Manual verification with authorized accounts

1. As a guest, visit /orders or /staff/orders. Sign-in should retain the protected destination.
2. Sign in as an existing Customer after opening /orders. Expect the order history, then open /account to verify the API profile. Reload the page to verify restoration. Opening /staff should show access denied.
3. Sign out. Sign in as an existing StoreManager or Admin from /login and expect /staff/dashboard. A staff-only account opening /cart should see access denied. An account assigned Customer plus a staff role can open both areas.
4. For a registration check, use a new email address only when your test database can accept a new Customer record. Check that registration signs in immediately, then sign out and verify /account returns to sign-in.

## Product catalog

Open [Products](http://localhost:4200/products) to browse the live ASP.NET Core catalog. Search text, exact brand and category filters, original price range, availability, sort, and pagination are stored in the URL. The frontend uses the backend result count, GEL pricing, and ratings. Older category links redirect to the catalog with their category selected.

When the backend is running with the Phase 4 build, browse a product with and without an image or reviews, then open a product detail link. The catalog and detail response include the primary image URL. The browser loads the image directly when present. Products without an image show a local fallback.

The homepage uses one page of eight products sorted by newest. It shows offers only among those results. The product details route shows availability, pricing and savings, a gallery, specifications, and public reviews.

## Product details and reviews

Open a product from the live catalog. Test the gallery, specifications, rating breakdown, and public review pages. The gallery, specifications, public ratings, and public review list can each retry independently.

To test review management, use an authorized Customer account and an existing delivered order that contains the selected product. Write a review only when the backend reports eligibility and the test database is approved for review writes. Confirm that the review and rating summary refresh, then test editing and confirmed deletion with an approved test review. An existing review remains manageable when hidden, and the public list and ratings use the backend?s published results.

## Shopping cart and wishlist

Use an authorized Customer account and a test database approved for cart and wishlist writes.

1. As a guest, filter the catalog or open a product. Select Add to cart or the wishlist heart. Sign in and verify the original page opens with the same filters or product. Select the action again to make the change.
2. Add an in-stock product from the catalog and another quantity from its details. Verify the header badge matches the sum of quantities. Open [the cart](http://localhost:4200/cart), change a quantity, and compare the GEL prices, discount, and order summary with the API. Remove one line, then test cancelling and confirming Clear cart.
3. Save an active product, including one that is out of stock. Verify the heart and count across the catalog, details, and [wishlist](http://localhost:4200/wishlist). Add an available saved product to the cart and confirm it remains saved. Remove a saved product and test Clear wishlist.
4. If your approved test data includes unavailable products or low stock, verify that those cart lines stay visible, the cart explains why checkout is blocked, and inactive wishlist entries can still be removed.
5. Sign out and sign in with a different authorized account. The header and shopping pages should show only the current Customer's data. Staff-only accounts have no access to these pages.

## Checkout and customer orders

Checkout fetches a server preview for the selected address. The Customer-only order request includes the reviewed GEL total, confirmation token, and a purchase UUID. Delivery and additional tax are zero, and a fully discounted order can send zero. See the [checkout reliability guide](../docs/checkout-reliability.md) for the API, migration, and local acceptance steps.

1. Sign in as an authorized Customer, open [Checkout](http://localhost:4200/checkout) from a cart with available items, and check that the server’s default address is selected. Use an approved test database before adding or editing an address.
2. Review the GEL amount and cash-on-delivery payment method. Place an order only on a test database approved for order writes. Check the order number, pending payment, shipping snapshot, and emptied cart badge. Reload the confirmation page and verify that it still loads the same order.
3. Open [Your orders](http://localhost:4200/orders), check pagination where applicable, and open a detail page. With an approved Pending or Confirmed order, verify that cancellation requires confirmation and that the order then shows Cancelled. Delivered orders link to the existing product review section.
4. To check confirmation with approved test data, change a price, discount, quantity, or shipping address after opening checkout. The first submission should return a conflict and ask you to review the new preview. Confirm the displayed details, then select Place order again.

If the response is uncertain, use **Recover order** to submit the exact original request. The recovery record stays in the current browser tab and is shown only for the matching customer. Recovery can open an already committed order after a reload or after the cart has been cleared.

The backend verification executable runs the actual controller, model validation, error middleware, pricing and checkout service with fixture authentication and in-memory repositories. From the repository root, run `dotnet run --project tests/ECommerce.Checkout.Verification -c Release`. It does not start the production API or connect to SQL Server.

## Account and saved addresses

Open [Your account](http://localhost:4200/account) from the storefront or staff header. Every signed-in user can edit their first and last names and change their password. Customer accounts also get links to saved addresses, orders, and the wishlist. Staff accounts retain the Staff panel link.

1. Sign in with an authorized test account. Open Personal information and cancel an edit, then save an approved name change. Check the updated name in the header. For a staff account, also check the staff header.
2. In Security, check the validation and visibility controls. Change the password only on an approved test account. A successful change clears the session and opens sign-in with a confirmation. Sign in with the new password to return to Security. A failed change keeps the current session.
3. As a Customer, add and edit an address using approved test data, set a different default, then cancel and confirm a deletion. Check the default returned by the server and open checkout from a non-empty cart. Checkout should select the current default. Historical order addresses stay as saved at purchase.

## Staff dashboard

Sign in to an authorized Admin or StoreManager account and open [the dashboard](http://localhost:4200/staff/dashboard). Check the store totals, order status counts, inventory alerts, and Refresh dashboard. For a read-only failure check, make the API temporarily unavailable after a successful load and try refreshing. The last successful summary should remain visible with an out-of-date warning.

Paid sales sum paid, non-cancelled orders. Customer totals count users assigned the Customer role. Stock alerts count active products. Low stock means stock at or below the product minimum, so it includes zero-stock products. The preview displays up to 10 rows by stock then product ID and links to individual inventory pages. Order status labels open the corresponding staff order filter.

## Staff products and categories

Restart the API with the Phase 9.2 build. Admin and StoreManager can use `GET /api/products/admin`, `GET /api/products/admin/{id}`, and the staff detail `/images` and `/specifications` reads. The public catalog continues to show active products.

1. Sign in as an authorized staff user and open [Products](http://localhost:4200/staff/products). Verify filtering and pagination, then open an inactive product. Check its original price, stock, images, and specifications.
2. With approved test data, create a product and confirm it starts active with zero stock. Add an HTTP or HTTPS image by URL, set it as primary, and add or edit a specification. Confirm a deactivation, then reactivate the product. Only Admin sees the separate soft-delete action, which leaves the product inactive and retrievable by staff.
3. Open [Categories](http://localhost:4200/staff/categories). Create a root and a subcategory using approved test data. Edit the parent and check that the edited category and its descendants are excluded from the parent options. With an authorized Admin, check deletion confirmation and server conflicts for categories containing products or subcategories. Return to the storefront to see its fresh category list.

The forms use the existing SQL limits of 150 characters for product names and 500 characters for image URLs, even though their request DTOs allow more. A blank product description is sent as an empty string because the SQL column is required. Product image display order can be set at creation. The existing API supports primary-image selection and removal.

Run the staff integration verification from the repository root with `dotnet run --project tests/ECommerce.StaffCatalog.Verification -c Release`. It requires SQL Server LocalDB and uses a randomly named disposable database with fixture authentication.

## Staff inventory

With the API running, sign in as Admin or StoreManager and open [Inventory](http://localhost:4200/staff/inventory). Check the search, category, product status, availability filters and pagination. The API supports filtering by in-stock or out-of-stock. The dashboard provides a preview of up to ten low-stock active products. In the inventory list, positive stock at or below the minimum is marked low and zero stock is marked out of stock.

1. Open a product from Inventory, the product editor or the dashboard preview. Confirm that the minimum stock link opens the product editor and that the stock screen also works for an inactive product.
2. On a database approved for test writes, receive a positive whole quantity and enter a reason. Confirm the refreshed stock and the new movement. Remove stock and review the preview before confirming.
3. Adjust stock to a different absolute quantity, including zero when appropriate. Check the signed difference and confirm the operation. An unchanged quantity produces no adjustment. Inspect movement history, which is returned in full by the backend in newest-first order.
4. To verify a concurrent change with approved test data, open an operation in two tabs. Complete one, then submit the other. Review the refreshed stock and movements before starting a new operation.

All five inventory endpoints require Admin or StoreManager. Stock changes return the recorded movement. The editor checks the displayed stock again before sending the write and reconciles from the API after a conflict or uncertain result. The current write contract has no expected-stock version or idempotency key, so the check cannot guarantee that stock stays the same before the server receives the mutation. Check the latest history after an uncertain result.

## Staff order fulfillment

With the API running, sign in as Admin or StoreManager and open [Orders](http://localhost:4200/staff/orders). Filter by customer user ID, order status, payment status or creation dates. Date fields represent calendar days in the browser's time zone and include both selected days. The client sends the first day's local midnight as the inclusive UTC lower bound and the next local day's midnight after the through date as the exclusive UTC upper bound. This also works on days with a daylight-saving offset change. The list count is the server's total for the applied filters.

1. Open an order, compare the historical recipient, shipping address and item prices with its order snapshot, then check the product and inventory links.
2. With approved test orders, follow Confirmed → Processing → Shipped → Delivered from a pending order. Each write uses the existing staff order API and displays the returned order. Positive cash-on-delivery totals require payment confirmation at delivery, including confirmation of previous receipt when the order is already Paid. A zero-total order requires no collection confirmation. Delivery marks cash-on-delivery payment Paid.
3. Confirm cancellation on an eligible Pending, Confirmed or Processing order. Paid and Refunded orders are ineligible. Reopen inventory to check the server-generated Order cancelled movement and restored quantity. Revisit the dashboard to check its latest figures.
4. To check conflict handling, use two staff tabs with approved test data. After changing an order in one tab, submit an incompatible action from the other. Review and acknowledge the refreshed order before choosing another action. The API does not expose an expected status version or idempotency key. An uncertain write is never retried automatically.

## Staff discounts

Open [Discounts](http://localhost:4200/staff/discounts) as Admin or StoreManager. The API returns the full collection. Search, filters and the ten-row pages use that collection locally. Enabled promotions become effective at the start time and expire at the end time. The browser refreshes these labels while the page is open, and the API determines eligibility for actual prices.

1. With approved test data, create a promotion for the store, one category, or one product. The category applies only to direct product assignments. Product search uses the staff API, includes inactive products and loads one page at a time.
2. Enter times in the time zone shown by the browser. The editor sends UTC ISO timestamps. Saved instants keep their original seconds and fractional seconds when their local minute is left unchanged. Skipped or repeated times during a clock change require an unambiguous local time for a new or changed entry.
3. Enter an original GEL unit price in the illustrative preview. It uses the same two-decimal rounding and cap as the server for one eligible promotion. Actual pricing uses the eligible discount with the largest savings, breaking ties by lowest discount ID. Storefront, wishlist, cart, and checkout use server prices. Checkout still checks the confirmed total, and existing orders keep their snapshots.
4. Edit or change the enabled flag and confirm the save. Admin can also confirm deletion. The editor checks the saved promotion immediately before update or deletion. The API has no concurrency version or idempotency key, so a server-side race is still possible. A write with an uncertain result triggers a fresh read for review and is never replayed automatically.

## Staff review moderation

Sign in as Admin or StoreManager and open [Reviews](http://localhost:4200/staff/reviews). Choose an active or inactive product using the paginated product search, or follow **Manage reviews** from its staff product editor. The selected product, visibility filter, and review page can be shared through the staff URL. The public rating counts visible reviews, while the moderation result count reflects the selected filter.

1. With approved test reviews, hide a visible review and check that the result count and public rating refresh. The review remains editable by its customer and hidden from the public product page. Editing it does not restore it.
2. Open the Hidden filter and restore the review. Refresh the public product page for an active product and verify the restored review and rating.
3. As Admin, confirm permanent deletion of an approved review. StoreManager can hide and restore only. A customer with a qualifying delivered order can submit a new review after the previous one is deleted, provided the product is active.
4. After a conflict or uncertain result, wait for the review page and product data to reload. Review and acknowledge the refreshed state before submitting another action.

The API loads reviews for one product at a time and filters by visibility. It has no moderation history, reasons, storewide review search, or row version. A client-side submission lock prevents repeated actions in the current view. Concurrent staff requests remain possible at the server.

## Build and test

```powershell
npm run build
npm test -- --watch=false
```

The development build selects the localhost API URL and exposes the diagnostic route. The production build uses the relative base path `/api` and expects the deployed hosting configuration to serve or forward that path to the backend.

## Hero image

The built-in image generation tool created the editorial image in [public/images/nexora-hero.jpg](public/images/nexora-hero.jpg). It is brand imagery. Category data and category images come from the API.

> Photorealistic editorial hero photograph for a premium minimalist electronics retailer, wide 3:2 composition. On a solid pale ice-blue studio cyclorama and tabletop, create a sculptural grouping of premium unbranded consumer technology: brushed silver over-ear headphones standing on the left overlapping a slim standing midnight-navy smartphone shown from the back on the right, plus a small closed silver wireless earbud case resting in the foreground. Objects occupy the central 75% of the frame and feel large and tactile. Controlled soft daylight from upper left, believable contact shadows, finely rendered metal and soft-touch matte polymer, editorial commercial photography, restrained cool monochrome blue palette. The scene should extend naturally to all edges and crop well at landscape and near-square ratios. No people, no typography, no marks, no logos, no watermark, no price tags. This is a category-neutral brand image, not a product listing.
