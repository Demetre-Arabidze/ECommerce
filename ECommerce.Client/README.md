# ECommerce Client

Angular 22 client-side application. Phase 1 provides a temporary connectivity check for the public categories endpoint.

## Run locally

Use Node.js 24.22.3 and npm 11.19.1, or compatible versions. Run these commands from the repository root.

```powershell
cd ECommerce.Client
npm ci
npm start
```

Open [http://localhost:4200](http://localhost:4200). The page makes a GET request to `https://localhost:7069/api/categories` and displays the number of returned categories. A count of zero is a successful response.

Start the existing ASP.NET Core API using its HTTPS launch profile. If the browser does not trust the local development certificate, run `dotnet dev-certs https --trust` and verify that [the categories endpoint](https://localhost:7069/api/categories) opens directly. On the Angular page, select **Check again**. The browser's Network panel can confirm the request and HTTP status. Start Angular on `localhost:4200` to match the backend's development CORS policy.

## Build and test

```powershell
npm run build
npm test -- --watch=false
```

The development build selects the localhost API URL. The production build uses the relative base path `/api` and expects the deployed hosting configuration to serve or forward that path to the backend.
