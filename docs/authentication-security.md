# Nexora authentication security

## Account state and JWTs

The API first validates the JWT signature, issuer, audience, and expiry. After those checks, it makes one SQL query for the active account's Identity security stamp and current roles. The token carries a version made with HMAC-SHA256 over the account ID, stamp, and sorted roles. A key derived from the JWT signing key is used for the version. The API compares the version in fixed time and confirms that the signed role claims match the current role names. The stamp itself stays on the server. Missing accounts, disabled accounts, old tokens without the version, and verification failures are rejected.

Identity changes the stamp on a successful password change. The Nexora Identity store also changes it in the same save as an added or removed role membership. Current-role comparison catches out-of-band SQL membership changes while the role set differs. Operational changes that must permanently invalidate tokens, including disable-and-reenable or direct SQL edits later reverted, should also rotate the Identity stamp. Use Identity for role changes. Each authentication check pays for a database read and there is no cache delaying invalidation. Requests already authorized before an account change can finish.

Angular clears the current tab's memory and session storage after a successful password change and opens sign-in with a confirmation and an allowlisted return destination. An authenticated HTTP 401 also clears the session that sent the request. Older saved tokens will prompt users to sign in again after updating the API. Logout clears the current tab's session. A copy of a JWT can remain usable until expiration or an account change invalidates it. The application has no per-device or individual-token revocation.

## Login and registration protection

Set overrides under `AuthenticationSecurity`, for example `AuthenticationSecurity__LoginPermitLimit` in the API process environment. Invalid or out-of-range values fail API startup.

| Setting | Default | Accepted range |
| --- | --- | --- |
| `FailedAttempts` | 5 | 1–20 |
| `LockoutMinutes` | 5 | 1–60 minutes |
| `LoginPermitLimit` | 20 | 1–5,000 requests per source bucket |
| `LoginWindowSeconds` | 60 | 1–900 seconds |
| `RegistrationPermitLimit` | 10 | 1–5,000 requests per source bucket |
| `RegistrationWindowSeconds` | 300 | 1–900 seconds |

Identity counts failed password attempts and resets the count on a successful sign-in. A temporary lockout blocks new password sign-ins while already valid JWTs remain usable. This limits repeated guessing against an account and can also let someone temporarily lock out a known account. Unknown email, wrong password, disabled account, and active lockout all return the same public HTTP 401 response. Identical responses leave possible timing differences. Malformed input returns standard API validation errors. Public registration still returns HTTP 409 for a duplicate email. [ASP.NET Core Identity lockout configuration](https://learn.microsoft.com/aspnet/core/security/authentication/identity-configuration?view=aspnetcore-10.0)

Login and registration have separate fixed windows. The middleware uses the connection IP, mapped into one of 4,096 buckets per policy, with one shared fallback for missing connection IPs. This bounds memory and means some sources share a limit through address sharing or hash collisions. The windows allow a burst around a window boundary. Excess requests receive HTTP 429 and the server exposes the limiter's retry estimate as `Retry-After` through CORS. Requests are rejected immediately when a limit is reached. The counters are process-local, so several API instances do not share a limit. [ASP.NET Core rate limiting](https://learn.microsoft.com/aspnet/core/performance/rate-limit?view=aspnetcore-10.0)

When deployed behind a proxy, configure forwarded headers with explicit trusted proxy addresses or networks and the correct hop count. The edge should remove client-supplied forwarded headers and set its own. Process trusted forwarding before HTTPS redirection and rate limiting so the limiter sees the correct connection IP. Without that deployment configuration, clients behind a proxy may share the proxy's source bucket. [ASP.NET Core trusted proxy configuration](https://learn.microsoft.com/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0)

Registration uses one Read Committed transaction on the same scoped DbContext as Identity. A transaction-owned SQL application lock serializes requests for the same normalized username, with a five-second wait. The lock key uses a hash of the normalized username. Identity checks and the existing SQL unique username index preserve duplicate protection. User creation and assignment of the Customer role must both succeed before commit, and the JWT is issued after commit. Either a failed Identity role result or an exception rolls back the account and membership. No additional migration is required. [SQL Server application locks](https://learn.microsoft.com/sql/relational-databases/system-stored-procedures/sp-getapplock-transact-sql?view=sql-server-ver17)

## Manual acceptance

Use a disposable or separately approved test API database and synthetic accounts.

1. Sign in with the same test Customer in two independent browser tabs. In the first tab, submit an incorrect current password in **Your account → Security** and confirm the session remains active. Change the password successfully and confirm that the page redirects to sign-in with a confirmation. The old password should fail and the new one should work.
2. In the second tab, open an account page to make a protected request. It should redirect to sign-in and clear the old session. Unrelated signed-in accounts should remain active.
3. Use a fresh test account to make five incorrect login attempts and confirm the correct password is also denied during the lockout. Check that another valid session for the account still works and that a new sign-in is accepted after lockout expiry.
4. On an isolated API, temporarily lower the login request limit and use invalid sign-in submissions for different synthetic emails from one source. Check for HTTP 429, an exposed `Retry-After` header, retry information in Angular, and a successful submission after the window. Restore the test configuration afterward.
5. Register a fresh email, verify the Customer role, then submit the same email again and check for HTTP 409. For role changes, disabled and deleted accounts, and forced registration failures, use the [isolated API tests](../tests/README.md#phase-975-authentication-regressions).
