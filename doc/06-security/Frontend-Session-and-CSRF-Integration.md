# Frontend Session and CSRF Integration


> **Current source-archive reconciliation — 2026-12-09:** The React/TypeScript client exists under `web/`; `web/src/api/client.ts` implements `credentials: 'same-origin'` and adds `X-CSRF: 1` to unsafe methods, with Vitest coverage. This document's backend contract remains relevant. Browser E2E against the Product Host is conditional on `PLAYWRIGHT_E2E_ENABLED` and a configured staging environment; it has not been executed against this source archive. No `.git` is included in the ZIP, so no commit SHA can be attributed. See [Security-Implementation-Update-2026-12-09.md](./Security-Implementation-Update-2026-12-09.md).

**Work Package:** `WP-FE-SEC-01`
**Status (source archive 2026-12-09):** Backend contract and React API client integration present; Product Host browser E2E remains conditional/pending. Recheck the current ADR status in the ADR index rather than relying on the historical proposal labels.
**Target Architecture:** Same-Origin React SPA hosted by `RetailFlow.Api` (`ADR-007`, `ADR-004`)
**Source Verification Commit:** `2c014d80092560b6f7960c52a1e8961866b55e24` (`main`)
**Official References:** [Frontend-Official-Documentation-Register.md](../11-references/Frontend-Official-Documentation-Register.md) (`REF-A-01`, `REF-B-03`, `REF-B-05`, `REF-B-06`, `REF-B-07`, `REF-B-08`, `REF-B-09`)
**Traceability:** [Frontend-Standards-Traceability-Matrix.md](../09-traceability/Frontend-Standards-Traceability-Matrix.md) (`FE-REQ-04`, `FE-REQ-05`)

---

## 1. Executive Summary

RetailFlow's existing backend authentication, cookie, and CSRF protection in [ProductHostExtensions.cs](../../src/RetailFlow.Api/Hosting/ProductHostExtensions.cs) is an **intentional, operational security design** built for a same-origin React SPA hosted by the Product Host.

Key verified conclusions:
- The session cookie (`__Host-RetailFlow.Session`) is host-only, `HttpOnly`, `Secure` (`CookieSecurePolicy.Always`), `SameSite=Lax`, scoped to `/`, and backed by server-side `ITicketStore` (`SqlSessionTicketStore`).
- State-changing authenticated requests (`POST`, `PUT`, `PATCH`, `DELETE`) are protected by a centralized CSRF middleware enforcing `X-CSRF: 1`, Fetch Metadata (`Sec-Fetch-Site` in `{same-origin, none}` when present), and `Origin`/`Referer` same-origin validation.
- **No `IAntiforgery` synchronizer-token endpoint exists in Product Host source.** Under the accepted same-origin architecture (`ADR-007`), this absence is **not** a backend security defect or a blocker to building the React SPA.
- The React/TypeScript client in `web/` must consume this contract directly (`credentials: 'same-origin'`, centralized `X-CSRF: 1` attachment, controlled same-origin destinations, strict `401` vs `403` handling, and store-scoped cache isolation) rather than introducing JWTs, `localStorage` tokens, or an unapproved antiforgery mechanism. Source presence is verified; browser-level consumption remains an E2E gate.

---

## 2. Verified Cookie Configuration

Verified in `ProductHostExtensions.AddProductHostInfrastructure` ([ProductHostExtensions.cs](../../src/RetailFlow.Api/Hosting/ProductHostExtensions.cs#L64-L96)) and [RetailFlowCookieEvents.cs](../../src/RetailFlow.Api/Auth/RetailFlowCookieEvents.cs):

| Property | Verified Configuration | Security Purpose |
|---|---|---|
| Cookie name | `__Host-RetailFlow.Session` | `__Host-` prefix enforces `Secure`, `Path=/`, and no `Domain` attribute (host-only binding) |
| `HttpOnly` | `true` | Blocks JavaScript `document.cookie` access |
| `SecurePolicy` | `CookieSecurePolicy.Always` | Transmitted over HTTPS only |
| `SameSite` | `SameSiteMode.Lax` | Mitigates cross-site subresource/POST cookie transmission while allowing top-level GET navigation |
| `Path` | `/` | Valid across the entire Product Host origin |
| `SlidingExpiration` | `true` | Renews active sessions within server-enforced absolute limits |
| `ExpireTimeSpan` | `TimeSpan.FromHours(12)` | Idle session ticket window (clamped by `AbsoluteExpirationPropertyKey` in `RetailFlowCookieEvents`) |
| Ticket storage | Server-side `ITicketStore` / `SqlSessionTicketStore` | Cookie carries an opaque protected ticket key; session state and `SecurityStamp` remain server-side |
| Challenge / Denied | `RetailFlowCookieEvents` | Returns `401 Unauthorized` / `403 Forbidden` for API requests instead of HTML login redirects |

Auxiliary Identity cookies (`IdentityConstants.ExternalScheme` -> `__Host-RetailFlow.External`, `IdentityConstants.TwoFactorRememberMeScheme` -> `__Host-RetailFlow.TwoFactorRememberMe`) are likewise configured with `HttpOnly = true`, `SameSite = SameSiteMode.Strict`, `CookieSecurePolicy.Always`, and `Path = "/"`.

---

## 3. Verified CSRF Middleware Behavior

Verified in `ProductHostExtensions.UseProductHostPipeline` ([ProductHostExtensions.cs](../../src/RetailFlow.Api/Hosting/ProductHostExtensions.cs#L406-L462)):

### Exact Middleware Execution Order
1. `UseForwardedHeaders()`
2. `UseExceptionHandler()` & `CorrelationIdMiddleware` & `UseStatusCodePages(...)`
3. `UseHsts()` (outside `Development`) & `UseHttpsRedirection()`
4. Security Response Headers (`X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy`, `COOP`, `CORP`, `CSP`)
5. `UseRouting()`
6. `UseSensitiveResponseNoStore()`
7. `UseRateLimiter()`
8. `RetailFlowIdentityScopeMiddleware`
9. `UseAuthentication()` (populates `context.User`)
10. **CSRF Validation Middleware** (executes **after** authentication and **before** authorization/endpoint filters)
11. `UseAuthorization()`
12. `UseDefaultFiles()` & `UseStaticFiles()` & endpoint execution (`StoreResolutionEndpointFilter`, `TenantClaimMatchEndpointFilter`)

### Specific Behavior Verification
1. **Authenticated state-changing request (`POST`, `PUT`, `PATCH`, `DELETE`):** Must present `X-CSRF: 1` (ordinal exact match) AND pass `IsSameOriginIfPresent(context.Request)`. Otherwise, the middleware logs `Audit: CsrfValidationFailed` (`RetailFlow.Audit.Security`) and short-circuits with `403 Forbidden` (`ProblemDetails` title `"CSRF Validation Failed"`).
2. **Anonymous state-changing request:** Because the guard checks `if (isUnsafeMethod && context.User.Identity?.IsAuthenticated == true)`, unauthenticated requests bypass this CSRF middleware and proceed to routing, rate limiting, and endpoint validation (e.g., `/auth/login`, `/auth/register`, `/auth/forgot-password`, `/auth/reset-password`, `/auth/confirm-email`, `/auth/resend-confirmation`).
3. **Missing or incorrect `X-CSRF` header (authenticated unsafe request):** Returns `403 Forbidden` with detail `"Missing or invalid X-CSRF header for authenticated state-changing request."` before authorization or endpoint handlers run.
4. **`Sec-Fetch-Site: cross-site`:** `IsSameOriginIfPresent` returns `false`; middleware returns `403 Forbidden` with detail `"Origin/Referer header does not match request host."` (even if `Origin` and `Referer` are absent).
5. **Present and mismatched `Origin`:** `IsSameOriginIfPresent` parses `Origin` as an absolute URI and compares `Scheme`, `Host`, and effective `Port` (443 for `https`, 80 for `http`). Any mismatch or malformed URI returns `false` -> `403 Forbidden`.
6. **Absent `Origin` with present and mismatched `Referer`:** Falls back to `Referer` and performs the same scheme/host/effective-port comparison; mismatch or malformed URI returns `false` -> `403 Forbidden`.
7. **Both `Origin` and `Referer` absent (with no failing `Sec-Fetch-Site`):** `IsSameOriginIfPresent` returns `true` (lines 675–678), so non-browser/same-origin requests without `Origin`/`Referer` still succeed **only if `X-CSRF: 1` is present**.
8. **Unexpected `Sec-Fetch-Site` value:** Any non-empty value other than `"same-origin"` or `"none"` (case-insensitive) — including `"cross-site"` and `"same-site"` — returns `false` -> `403 Forbidden` (lines 661–667).
9. **Affecting middleware/filters:** `UseRateLimiter()` and `UseAuthentication()` run before the CSRF middleware; `UseAuthorization()`, `StoreResolutionEndpointFilter`, and `TenantClaimMatchEndpointFilter` run after it. Therefore, an expired/invalid cookie makes `IsAuthenticated == false` (returning `401` on `[Authorize]` endpoints rather than `403` CSRF), while a valid session failing CSRF returns `403` before `TenantClaimMatchEndpointFilter`.
10. **Endpoint exceptions:** No `[IgnoreAntiforgeryToken]` or per-endpoint CSRF bypass exists; the single condition is `isUnsafeMethod && context.User.Identity?.IsAuthenticated == true`.

---

## 4. State-Changing Method Matrix

| Method | Authenticated Session | `X-CSRF: 1` | Source / Fetch Metadata | Verified Outcome |
|---|---|---|---|---|
| `GET` / `HEAD` / `OPTIONS` | Yes or No | Not checked | Not checked | Proceeds to authorization / endpoint |
| `POST` / `PUT` / `PATCH` / `DELETE` | **Yes** | Present (`"1"`) | Valid (`same-origin` / `none`, matching `Origin`/`Referer` or absent) | Proceeds to authorization / endpoint |
| `POST` / `PUT` / `PATCH` / `DELETE` | **Yes** | Missing or `!= "1"` | Any | **`403 Forbidden`** (`CSRF Validation Failed`) |
| `POST` / `PUT` / `PATCH` / `DELETE` | **Yes** | Present (`"1"`) | `Sec-Fetch-Site` not `same-origin`/`none`, or mismatched `Origin`/`Referer` | **`403 Forbidden`** (`CSRF Validation Failed`) |
| `POST` / `PUT` / `PATCH` / `DELETE` | **No** (Anonymous) | Not required by middleware | Not required by middleware | Proceeds to endpoint (e.g., `/auth/login`, `/auth/register`, or `401` if endpoint requires auth) |

---

## 5. Anonymous versus Authenticated Request Behavior

- **Anonymous public auth mutations** (`/api/stores/{slug}/auth/register`, `/login`, `/forgot-password`, `/reset-password`, `/confirm-email`, `/resend-confirmation`, and `/api/platform/auth/*` equivalents) are not blocked by the CSRF middleware when the caller has no authenticated session.
- **Authenticated mutations** (including `/auth/logout`, `/auth/change-password`, `/auth/sessions/revoke-all`, `/auth/2fa/*`, `/cart/*`, `/checkout`, `/orders/*`, `/merchant/*`, `/api/platform/stores/*`, `/api/platform/users/*`) require **both** a valid `__Host-RetailFlow.Session` cookie **and** `X-CSRF: 1` + valid same-origin context.
- **Note for React SPA:** Sending `X-CSRF: 1` uniformly on all same-origin unsafe API requests (`POST`, `PUT`, `PATCH`, `DELETE`) — even anonymous ones — is safe and avoids edge cases where a browser still holds an active session cookie during a login/auth transition.

### Anonymous Authentication Mutations & Residual Login-CSRF Risk
Verified in [AuthEndpoints.cs](../../src/RetailFlow.Api/Auth/AuthEndpoints.cs):
- **Endpoint routes & parameter binding (`Code Inspected`):** All six anonymous auth mutation endpoints (`POST /api/stores/{slug}/auth/login` -> `LoginCommand`, `/register` -> `RegisterCustomerCommand`, `/forgot-password` -> `ForgotPasswordCommand`, `/reset-password` -> `ResetPasswordCommand`, `/confirm-email` -> `ConfirmEmailCommand`, `/resend-confirmation` -> `ResendConfirmationCommand`, plus `/api/platform/auth/*` equivalents) bind complex DTO records from the JSON request body by ASP.NET Core Minimal API convention.
- **Runtime `415` Verification Status (`Code Inspected / Runtime Verification Pending`):** In `tests/RetailFlow.Api.IntegrationTests/`, `RequestLimitsAndValidationTests.CustomerCancelOrder_NonEmptyTextPlainBody_Returns415UnsupportedMediaType` verifies `415 Unsupported Media Type` on `CustomerOrderEndpoints` (`CancelOrder`), **not** on these six anonymous auth endpoints. Therefore, rejection of `application/x-www-form-urlencoded` or `multipart/form-data` simple HTML `<form>` submissions on anonymous auth endpoints is classified as **`Code Inspected / Runtime Verification Pending`** until dedicated integration tests exercise each auth route.
- **Middleware & rate-limiting posture:** When unauthenticated (`context.User.Identity?.IsAuthenticated != true`), these routes bypass the authenticated-session CSRF middleware and rely on `AccountRateLimiter` (`RedisAccountRateLimiter` / `InMemoryAccountRateLimiter`), ASP.NET Core `UseRateLimiter()`, strict input validation, non-enumerating responses, and the absence of credentialed CORS.
- **Residual Login-CSRF Risk (Owner Review Required):** Because an anonymous caller does not yet hold `__Host-RetailFlow.Session` and no pre-auth synchronizer token exists, Login-CSRF and unauthenticated edge cases are not blocked by the authenticated-session CSRF middleware. This residual Login-CSRF risk remains explicitly documented for owner review (`FE-REQ-05` in [Frontend-Standards-Traceability-Matrix.md](../09-traceability/Frontend-Standards-Traceability-Matrix.md)); `ADR-010` remains `Proposed`.

---

## 6. Fetch Metadata and Origin/Referer Validation

`IsSameOriginIfPresent` enforces defense-in-depth in two stages:
1. **Fetch Metadata (`Sec-Fetch-Site`):** If sent by the browser, only `"same-origin"` or `"none"` is accepted; `"cross-site"`, `"same-site"`, or any unexpected value is rejected with `403`.
2. **Origin / Referer Check:** Reads `Origin` first, falling back to `Referer`, and verifies exact match of `Scheme`, `Host`, and effective `Port` against the incoming `HttpRequest`.

**Browser responsibility:** Client JavaScript must **never** attempt to manually set `Origin`, `Referer`, or `Sec-Fetch-Site` (they are forbidden header names controlled by the user agent).

---

## 7. Security Architecture Explanation

RetailFlow's browser security relies on **10 complementary controls**:
1. **Host-only `__Host-` session cookie:** Prevents subdomain cookie injection or path-scoped cookie overwriting.
2. **`HttpOnly` protection:** Prevents XSS payloads from reading the session key via `document.cookie`.
3. **`Secure` transport (`CookieSecurePolicy.Always` + HSTS):** Prevents plaintext cookie interception.
4. **`SameSite=Lax`:** Blocks automatic cookie attachment on cross-site `POST` forms and subresource fetches.
5. **Required custom `X-CSRF: 1` header:** Non-CORS-safelisted header; browsers cannot send it cross-origin without a CORS preflight approval, which RetailFlow does not grant.
6. **Fetch Metadata validation (`Sec-Fetch-Site`):** Explicitly rejects `cross-site` and `same-site` browser requests.
7. **`Origin`/`Referer` same-origin validation:** Verifies scheme, host, and port when provided.
8. **Server-side session ticket storage (`SqlSessionTicketStore`):** Allows immediate server-side revocation, `SecurityStamp` validation, and sliding/absolute expiration clamping.
9. **Backend authentication & authorization policies:** Enforces `Customer`, `MerchantOwner`, `PlatformAdmin`, and `PlatformAdminEnrollment` policies on every protected route.
10. **Tenant-scoped authorization (`StoreResolutionEndpointFilter` + `TenantClaimMatchEndpointFilter`):** Prevents cross-store BOLA regardless of client-supplied URLs or state.

### Critical Security Distinctions
- **Same-Origin preservation:** Same-origin deployment (`ADR-007`) must be preserved; do not introduce casual cross-origin credentials or wildcard/arbitrary CORS origins.
- **CSRF != XSS protection:** Custom headers and cookies do **not** protect against XSS; strict CSP (`default-src 'self'` on SPA HTML, `default-src 'none'` on `/api/*`), React escaping, and avoiding unsafe HTML sinks remain mandatory.
- **UI != Authorization:** Store slugs, `StoreId` in client state, and hidden UI controls are UX context only, never authorization boundaries.
- **No conformance claim:** This document verifies the session/CSRF integration contract; it does **not** certify overall OWASP ASVS 5.0.0 conformance (see [Security-Sign-Off.md](./Security-Sign-Off.md)).

---

## 8. Synchronizer Token Assessment

A repository-wide search across `src/` confirmed **zero** occurrences of `IAntiforgery`, `AddAntiforgery`, antiforgery token generation/validation, or a CSRF bootstrap endpoint.

- **Classification:** Verified architectural absence — **not** a backend security defect.
- **Rationale:** Under a strict same-origin SPA model with no credentialed CORS, `__Host-` `HttpOnly` `SameSite=Lax` cookies combined with a required non-safelisted custom header (`X-CSRF: 1`), `Sec-Fetch-Site`, and `Origin`/`Referer` verification provides equivalent CSRF protection without extra token-bootstrap round-trips or token-desynchronization complexity.
- **When a Synchronizer Token would become warranted (Optional Future Enhancement):** Only if deployment shifts to a cross-origin SPA, credentialed CORS is enabled, or a formal threat-model update requires per-request cryptographic tokens.

---

## 9. React API Client Integration Contract

*(Historical scope note: this document defines the session/CSRF contract for `WP-FE-SEC-01`; it does not assert that the repository has no React source. `web/` is present in the 2026-12-09 source archive, but end-to-end browser verification of the live Product Host contract remains a separate gate.)*

1. **Centralized API Client:** All HTTP calls from the SPA must go through one centralized fetch wrapper rather than ad-hoc `fetch` calls.
2. **Request Credentials:** Use **`credentials: 'same-origin'`** as the mandatory default. Do **not** use `credentials: 'include'` as a blanket policy when no cross-origin credentialed API exists.
3. **Controlled Destinations:** Only allow relative same-origin paths (e.g., `/api/...`); reject absolute external or protocol-relative URLs.
4. **Centralized Method Classification & CSRF Policy:**
   - Safe methods (`GET`, `HEAD`, `OPTIONS`): `credentials: 'same-origin'`, no `X-CSRF` header required.
   - Unsafe methods (`POST`, `PUT`, `PATCH`, `DELETE`): `credentials: 'same-origin'`, automatically attach `X-CSRF: 1`.
   - Never set `Origin`, `Referer`, or `Sec-Fetch-Site` manually.
5. **Cancellation & Redirects:** Pass `AbortSignal` for query/navigation cancellation; do not silently follow unexpected external redirects (`redirect: 'error'` or explicit status inspection where appropriate).
6. **Error Normalization & Non-Idempotent Retries:** Normalize `ProblemDetails` (`status`, `code`, `title`, `detail`, `errors`). **Never** automatically retry non-idempotent mutations (`POST` without idempotency guarantees, `PUT`/`DELETE` side effects) on `403`, `409`, `412`, or `5xx`.
7. **Typed Contracts:** Align TypeScript DTOs with `src/RetailFlow.Application/` contracts (e.g., `AuthenticatedUserDto`, `ProblemDetails`).

### Client-Side CSRF Controls (Mandatory per OWASP)
Per OWASP's Cross-Site Request Forgery Prevention Cheat Sheet (`REF-B-06`), custom-header and `SameSite` defenses can still be undermined if client-side routing or fetch helpers allow attacker-controlled URLs or methods to reach the authenticated transport wrapper. Therefore, the React API client **MUST** enforce:
1. **Fixed API Endpoint Definitions:** Define API endpoints in a typed, static endpoint registry/builder rather than concatenating arbitrary strings.
2. **Allowed Route Construction:** Validate dynamic path segments (such as `slug` or resource IDs) so they cannot inject path traversals (`..`), query strings, or scheme/authority overrides.
3. **Method Restrictions:** Bind each operation to an explicit, fixed HTTP method (`GET`, `POST`, `PUT`, `PATCH`, `DELETE`); never derive HTTP methods from URL parameters, query strings, or `postMessage` payloads.
4. **Strict Same-Origin URL Allowlisting:** Enforce that the authenticated transport accepts only first-party `/api/...` relative paths on the current origin; reject any absolute URL (`https://...`, `http://...`), protocol-relative URL (`//...`), or non-`/api/` path.
5. **Zero `fetch(userProvidedUrl)` Through Authenticated Transport:** Never pass user-supplied, query-string, hash-fragment, or `postMessage`-sourced URLs into the authenticated API client.
6. **No Untrusted State-Changing Request Construction:** Never construct or trigger state-changing requests (`POST`, `PUT`, `PATCH`, `DELETE`) directly from untrusted URL query parameters, hash fragments, or `postMessage` events without explicit user intent and typed validation.
7. **Separate Policies for External Resources vs First-Party `/api/*`:** Any external asset/resource fetch (if ever permitted by CSP) **MUST** use an unauthenticated, cookie-free helper (`credentials: 'omit'`, no `X-CSRF` header) completely separate from the first-party `/api/*` client.

---

## 10. Authentication and Error Handling

| Response / Event | Required Frontend Behavior |
|---|---|
| **`401 Unauthorized`** | Treat as unauthenticated or expired/revoked session; clear client identity & private store-scoped cache; transition to login route (preserving only a validated local return path) |
| **`403` Authorization failure** | Display access-denied feedback; **do not** automatically log out or clear the entire session |
| **`403` CSRF failure** (`title === "CSRF Validation Failed"`) | Treat as a request security validation failure; surface recoverable error and log/investigate request context; **do not** automatically retry or silently clear session |
| **Network failure / `503`** (`rate_limit_unavailable` / `password_screening_unavailable`) | Show recoverable communication/service-unavailable message (respecting `Retry-After` guidance where present) |
| **Successful login** | Refresh authoritative identity via `GET /api/stores/{slug}/auth/me` (or `GET /api/platform/auth/me`) and re-scope client cache |
| **Logout (`POST .../auth/logout`)** | Send with `X-CSRF: 1`; clear user-scoped and store-scoped client cache regardless of `204` or terminal `401` |
| **Session expiration** | Cancel in-flight private requests, purge sensitive cached state, and transition to unauthenticated state |

---

## 11. Tenant Cache Interaction

Verified backend identity bootstrap endpoints (`AuthEndpoints.cs`):
- `GET /api/stores/{slug}/auth/me` (`GetCurrentUserAsync`, protected by `RequireAuthorization()`, `StoreResolutionEndpointFilter`, and `TenantClaimMatchEndpointFilter`) returns `{ UserId, StoreId, Email, DisplayName, Role }`. It does **not** return `MfaRequiredForPlatformAccess`.
- `GET /api/platform/auth/me` (`GetCurrentPlatformAdminAsync`, protected by `RequireAuthorization("PlatformAdminEnrollment")`) returns `{ UserId, Email, DisplayName, Role, MfaEnrolled }` (where `MfaEnrolled` is the `"mfa_enrolled"` claim string). It does **not** return `StoreId` or `MfaRequiredForPlatformAccess`.
- `POST /api/stores/{slug}/auth/login` and `POST /api/platform/auth/login` return `AuthenticatedUserDto(Guid UserId, Guid? StoreId, string Email, string DisplayName, AppRole Role, bool MfaRequiredForPlatformAccess = false)` (and return `409 Conflict` `"Active session exists"` if an authenticated session is already active).
- Note: No separate opaque `SessionId` is returned on `/auth/me` (`UserSessionDto.SessionId` is exposed only on `/auth/sessions`); `UserId` + `StoreId` + `Role` (store) or `UserId` + `Role` + `MfaEnrolled` (platform) form the authoritative client identity context.

```mermaid
sequenceDiagram
  participant B as "Browser (React SPA)"
  participant API as "RetailFlow.Api"
  participant C as "Client Query Cache"
  B->>API: "GET /api/stores/{slug}/auth/me (credentials: same-origin)"
  API-->>B: "200 { UserId, StoreId, Email, DisplayName, Role } or 401/403"
  B->>C: "Public: ['store-public', normalizedSlug, ...]; Private: ['store-private', StoreId, UserId, ...]"
  B->>API: "POST/PUT/DELETE + cookie + X-CSRF: 1"
  alt "401 / Session Expired or Logout"
    B->>C: "Cancel in-flight requests and purge private/store-scoped cache"
  else "403 Authorization or CSRF Failure"
    B->>B: "Show scoped error; retain valid same-store session; never confuse 403 body with audit code"
  else "Store Switch (slug A -> slug B) or Identity Change"
    B->>C: "Cancel old-context fetches and remove previous store-private queries before rendering"
  end
```

### Mandatory Tenant Cache Invariants
1. Use `['store-public', normalizedStoreSlug, resource, params]` for anonymous storefront queries (`PublicStoreIdentityDto` does not expose `StoreId`).
2. Use `['store-private', confirmedStoreId, userId, resource, params]` only after `GET /api/stores/{slug}/auth/me` confirms `StoreId` and `UserId`, and `['platform-private', userId, resource, params]` after `GET /api/platform/auth/me` confirms `UserId`.
3. Never treat `{slug}` or cached `StoreId` as authorization.
4. On store transition (`Store A -> Store B`), logout, `401`, or identity change: cancel in-flight requests (`AbortController`) and remove previous-context private cache entries so late responses cannot repopulate stale UI.
5. Do not persist sensitive tenant caches to `localStorage`/`sessionStorage`.

---

## 12. Frontend Test Requirements

*Current verification boundary: React client unit/component tests exist under `web/src/**/*.test.*`; end-to-end tests against the actual Product Host remain conditional and have not been run against this archive.*

| Category | Scenario | Backend Integration Test | Browser / Playwright E2E (Current React Client) |
|---|---|---|---|
| **Cookie & Session** | Authenticated request with valid `__Host-RetailFlow.Session` | Covered (`EndToEndCommerceAuthIntegrationTests`, `CookieSecurityHardeningTests`) | Required with SPA fetch client |
| **Cookie & Session** | Unauthenticated / missing cookie / invalid cookie -> `401` | Covered (`CheckoutLeaseAndCookieScopeTests`, `Sec06...`) | Required: verify redirect-free `401` handling & UI state |
| **Cookie & Session** | Expired session (`Absolute` / `Idle`) & Logout (`204`) | Covered (`SessionLifetimeHardeningTests`, `CookieSecurityHardeningTests`) | Required: verify cache purge & login transition |
| **CSRF** | Authenticated `POST` / `DELETE` with `X-CSRF: 1` | Covered across integration suites | Required via Vite/Product Host same-origin proxy |
| **CSRF** | Authenticated `POST` without `X-CSRF` or incorrect value (`"0"`) -> `403` | Covered (`EndToEndCommerceAuthIntegrationTests`) | Required: verify no auto-logout & no auto-retry |
| **CSRF** | `Sec-Fetch-Site: cross-site` / mismatched `Origin` / mismatched `Referer` -> `403` | Partially covered in `EndToEndCommerceAuthIntegrationTests` (expand direct matrix) | Required: cross-origin form/fetch rejection test |
| **CSRF** | Missing `Origin` and `Referer` with valid `X-CSRF: 1` | Verified in code (`IsSameOriginIfPresent`); add dedicated integration test | N/A (browser sends `Origin`/`Sec-Fetch-Site`) |
| **CSRF** | Anonymous auth mutations (`/login`, `/register`, `/forgot-password`, `/reset-password`) | Covered (`D03D04...`, `AuthAccountEnumerationHardeningTests`) | Required from SPA forms |
| **Tenant Cache** | Store A -> Store B transition clears private Store A data | Server isolation covered (`AuthorizationAndTenantIsolationTests`) | Required: Playwright cross-store switch & late-response cancellation |
| **Tenant Cache** | Logout / `401` with cached data vs normal `403` retention | N/A (client-side behavior) | Required: Playwright cache-isolation suite |

---

## 13. Official References

| Reference | URL | Applicable Guidance |
|---|---|---|
| **OWASP CSRF Prevention Cheat Sheet** | https://cheatsheetseries.owasp.org/cheatsheets/Cross-Site_Request_Forgery_Prevention_Cheat_Sheet.html | Custom request headers, Fetch Metadata, `Origin`/`Referer` verification, `SameSite`, and synchronizer-token alternatives |
| **OWASP Session Management Cheat Sheet** | https://cheatsheetseries.owasp.org/cheatsheets/Session_Management_Cheat_Sheet.html | Server-side sessions, `__Host-` / `HttpOnly` / `Secure` / `SameSite` cookie attributes, and logout invalidation |
| **OWASP XSS Prevention Cheat Sheet** | https://cheatsheetseries.owasp.org/cheatsheets/Cross_Site_Scripting_Prevention_Cheat_Sheet.html | Why CSRF defenses do not mitigate XSS; output encoding & CSP |
| **Microsoft ASP.NET Core Antiforgery Guidance** | https://learn.microsoft.com/en-us/aspnet/core/security/anti-request-forgery?view=aspnetcore-10.0 | Cookie-authenticated SPA CSRF considerations and `SameSite` defense-in-depth limits |
| **MDN `Request.credentials`** | https://developer.mozilla.org/en-US/docs/Web/API/Request/credentials | `same-origin` vs `include` credential transmission semantics |
| **MDN CORS** | https://developer.mozilla.org/en-US/docs/Web/HTTP/Guides/CORS | Preflight behavior for non-safelisted custom headers (`X-CSRF`) |
| **MDN `Sec-Fetch-Site`** | https://developer.mozilla.org/en-US/docs/Web/HTTP/Reference/Headers/Sec-Fetch-Site | Browser-managed Fetch Metadata header (`same-origin`, `same-site`, `cross-site`, `none`) |
| **OWASP ASVS 5.0.0** | https://github.com/OWASP/ASVS/tree/v5.0.0 | Verification standard (`V3`, `V7`, `V14`); referenced for requirements alignment without claiming certification |

---

## 14. Limitations and Unresolved Questions

1. **Browser E2E is not an unconditional gate:** The React client is implemented and unit/component tests exist, but Product Host Playwright/Axe requires `PLAYWRIGHT_E2E_ENABLED=true`, a configured `PLAYWRIGHT_BASE_URL`, secure non-production test identities, and a staging-like API/database. Those browser checks were not run against this archive.
2. **Cross-origin / CORS expansion:** Any future move away from same-origin hosting (`ADR-007`) or introduction of credentialed CORS invalidates the custom-header-only assumption and requires a new threat assessment and owner decision (potentially adopting `IAntiforgery` synchronizer tokens).
3. **Auth/me session identifier & shape:** Store `/auth/me` returns `{ UserId, StoreId, Email, DisplayName, Role }` (no `MfaRequiredForPlatformAccess` or `SessionId`), and Platform `/auth/me` returns `{ UserId, Email, DisplayName, Role, MfaEnrolled }` (no `StoreId` or `SessionId`); frontend cache scoping uses confirmed `StoreId` + `UserId` for stores and `UserId` for PlatformAdmin.

---

## 15. Email Confirmation & Password Recovery Security Controls

Implemented across both Store (`/s/{slug}/confirm-email`, `/s/{slug}/reset-password`) and Platform (`/platform`, `/platform/confirm-email`, `/platform/reset-password`) flows:

1. **Platform Forgot Password Entry Point:** [`PlatformAdminPage.tsx`](../../web/src/pages/PlatformAdminPage.tsx) exposes a Forgot Password mode from the unauthenticated Platform Admin sign-in card calling `POST /api/platform/auth/forgot-password` (`platformApi.forgotPassword`) with `X-CSRF: 1`, client email validation, loading/disabled states, Arabic RTL / English LTR support, and a generic non-enumerating `202` confirmation message.
2. **Explicit Confirmation & Zero Auto-Session:** [`EmailConfirmationPage.tsx`](../../web/src/pages/EmailConfirmationPage.tsx) requires an explicit user button click before issuing `POST /api/.../auth/confirm-email` (`204 No Content`), preventing email link scanners from pre-consuming tokens. Neither confirmation nor [`PasswordResetPage.tsx`](../../web/src/pages/PasswordResetPage.tsx) establishes an authenticated session, and replayed/invalid tokens return `400 Bad Request` safely.
3. **Referrer-Policy Enforcement (`no-referrer`):** Both the ASP.NET Core host ([`ProductHostExtensions.cs`](../../src/RetailFlow.Api/Hosting/ProductHostExtensions.cs)) and the Vite dev/preview host ([`vite.config.ts`](../../web/vite.config.ts)) emit `Referrer-Policy: no-referrer` on `/platform/confirm-email`, `/platform/reset-password`, `/s/{slug}/confirm-email`, and `/s/{slug}/reset-password`, while preserving `Referrer-Policy: strict-origin-when-cross-origin` on all other routes without contradictory `<meta name="referrer">` overrides.
4. **In-Memory Token Handling & Scrubbing:** Both recovery pages scrub query parameters immediately on mount via `window.history.replaceState`, retain tokens strictly in component memory, never persist tokens in `localStorage` or `sessionStorage`, and load zero third-party scripts or trackers.
5. **Verified Evidence & Deployment Limitation:** Verified via Vitest unit tests (`recovery.test.tsx`, `PlatformAdminPage.test.tsx`, `Login.test.tsx`, `App.test.tsx`), ASP.NET Core integration tests (`OwaspApiSecurityIntegrationTests`, `D03D04EmailConfirmationAndEnumerationTests`), and live HTTPS Playwright + local SMTP capture E2E against a disposable SQL Server database. *Limitation:* If the built SPA is later fronted by an external static CDN or reverse proxy that bypasses `ProductHostExtensions`, that edge layer must emit `Referrer-Policy: no-referrer` on the four recovery/confirmation routes.
