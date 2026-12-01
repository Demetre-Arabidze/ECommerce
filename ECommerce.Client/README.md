# Nexora storefront

Nexora is the visual identity of the existing `ecommerce-client` Angular 22 application. The Angular client includes the storefront, the staff layout, shared light and dark themes, and authentication against the ASP.NET Core API.

## Run locally

Use Node.js 24.22.3 and npm 11.19.1, or compatible versions. Run these commands from the repository root.

```powershell
cd ECommerce.Client
npm ci
npm start
```

Open [the storefront](http://localhost:4200), [the staff layout](http://localhost:4200/staff), or [the development API check](http://localhost:4200/dev/api-check). Product search and shopping tools show their current availability. The staff routes require Admin or StoreManager. The current staff pages are placeholders and make no administrative API requests.

From the repository root in a second terminal, start the backend with `dotnet run --project ECommerce_API --launch-profile https`. If the browser does not trust the local development certificate, run `dotnet dev-certs https --trust` and verify that [the categories endpoint](https://localhost:7069/api/categories) opens directly. The storefront and diagnostic page use this endpoint. Start Angular on `localhost:4200` to match the backend's development CORS policy.

The theme initially follows your system setting. The theme button saves an explicit override in this browser's local storage and applies it across both layouts.

## Authentication

[Sign in](http://localhost:4200/login) with an authorized test account or open [registration](http://localhost:4200/register). The browser uses the API response from POST /api/auth/login or POST /api/auth/register to establish the session. Registration signs in the Customer assigned by ASP.NET Core Identity. The account page reads GET /api/users/me.

The browser keeps the JWT and session metadata in sessionStorage for the current tab, and a refresh restores them until the server-provided expiry. JavaScript on Nexora's origin can read this storage, so a cross-site scripting flaw could expose the token. Logout clears the browser copy. The backend can still accept an already issued token until it expires. Angular guards control navigation and ASP.NET Core enforces access to the API.

### Manual verification with authorized accounts

1. As a guest, visit /orders or /staff/orders. Sign-in should retain the protected destination.
2. Sign in as an existing Customer after opening /orders. Expect the order placeholder, then open /account to verify the API profile. Reload the page to verify restoration. Opening /staff should show access denied.
3. Sign out. Sign in as an existing StoreManager or Admin from /login and expect /staff/dashboard. A staff-only account opening /cart should see access denied. An account assigned Customer plus a staff role can open both areas.
4. For a registration check, use a new email address only when your test database can accept a new Customer record. Check that registration signs in immediately, then sign out and verify /account returns to sign-in.

## Build and test

```powershell
npm run build
npm test -- --watch=false
```

The development build selects the localhost API URL and exposes the diagnostic route. The production build uses the relative base path `/api` and expects the deployed hosting configuration to serve or forward that path to the backend.

## Hero image

The built-in image generation tool created the editorial image in [public/images/nexora-hero.jpg](public/images/nexora-hero.jpg). It is brand imagery. Category data and category images come from the API.

> Photorealistic editorial hero photograph for a premium minimalist electronics retailer, wide 3:2 composition. On a solid pale ice-blue studio cyclorama and tabletop, create a sculptural grouping of premium unbranded consumer technology: brushed silver over-ear headphones standing on the left overlapping a slim standing midnight-navy smartphone shown from the back on the right, plus a small closed silver wireless earbud case resting in the foreground. Objects occupy the central 75% of the frame and feel large and tactile. Controlled soft daylight from upper left, believable contact shadows, finely rendered metal and soft-touch matte polymer, editorial commercial photography, restrained cool monochrome blue palette. The scene should extend naturally to all edges and crop well at landscape and near-square ratios. No people, no typography, no marks, no logos, no watermark, no price tags. This is a category-neutral brand image, not a product listing.
