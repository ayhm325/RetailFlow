# Frontend Hosting and Routing Contract

**Status:** Proposed contract consistent with `ADR-007` and `WP-FE-01A-R1`.
**Verified Host Evidence:** `MapProductHostEndpoints` (`MapFallback`), `HostFilteringAllowedHostsValidator`, and `IsSameOriginIfPresent` in [ProductHostExtensions.cs](../../src/RetailFlow.Api/Hosting/ProductHostExtensions.cs); [launchSettings.json](../../src/RetailFlow.Api/Properties/launchSettings.json); [appsettings.Development.json](../../src/RetailFlow.Api/appsettings.Development.json).

---

## 1. Production Same-Origin Hosting & Routing

In production, `RetailFlow.Api` serves built static assets from `wwwroot/` (`UseDefaultFiles()` + `UseStaticFiles()`) and browser API calls use relative `/api/...` URLs.

`MapProductHostEndpoints` already enforces:
- `/api/*` and `/health/*` never fall back to `index.html`.
- Non-`GET`/`HEAD` requests and paths with file extensions return `404` rather than `index.html`.
- SPA fallback requires browser navigation intent (`Accept` negotiation) and an existing `wwwroot/index.html`.

| Route Class | Owner / Result |
|---|---|
| `/api/**`, `/health/**`, OpenAPI | Product Host; JSON/health semantics, never SPA fallback |
| Existing static asset with extension | Static-file middleware |
| Browser `GET`/`HEAD` navigation without extension | SPA after host fallback eligibility checks |
| Unknown SPA route | SPA route-level not-found view |
| Protected SPA route | Client guard for UX only; server remains authorization authority |
| API `401` | Clear identity/private cache; navigate to validated local login route |
| API `403` | Show access/CSRF-safe failure; do not silently redirect or retry mutation |

*(Router package selection is deferred until owner approval. Redirect targets must be local, route-allowlisted paths.)*

---

## 2. Vite Development Proxy Security Contract

Because the backend enforces `CookieSecurePolicy.Always` and `IsSameOriginIfPresent` in [ProductHostExtensions.cs](../../src/RetailFlow.Api/Hosting/ProductHostExtensions.cs#L659-L689), the local Vite development proxy **must** satisfy the exact server security contract without disabling CSRF, weakening middleware, or opening broad CORS:

| Parameter | Required Development Configuration | Rationale (Verified in Code) |
|---|---|---|
| **Browser-visible Vite Origin** | `https://localhost:5173` (local HTTPS) | `CookieSecurePolicy.Always` requires HTTPS for `__Host-RetailFlow.Session` transmission |
| **Backend Target** | `https://localhost:56062` (from `launchSettings.json`) | Matches `RetailFlow.Api` Development HTTPS profile |
| **Upstream `Host` Header** | **Preserve browser host (`changeOrigin: false`)** | `IsSameOriginIfPresent` compares `Origin` (`https://localhost:5173`) against `HttpRequest.Scheme` + `HttpRequest.Host`! Setting `changeOrigin: true` (rewriting `Host` to `localhost:56062`) causes a port mismatch (`5173 != 56062`) and triggers `403 CSRF Validation Failed` |
| **`Origin` / `Referer` / `Sec-Fetch-Site`** | Forwarded unchanged by proxy; browser sets `Sec-Fetch-Site: same-origin` | Browser sends same-origin requests to Vite (`5173`); Vite forwards them to Kestrel with matching `Host: localhost:5173` |
| **Allowed Local Hostnames & `AllowedHosts`** | `localhost` / `127.0.0.1` (`appsettings.Development.json`: `"AllowedHosts": "localhost;127.0.0.1"`) | `HostFilteringAllowedHostsValidator` skips strict checks only in `Development`, while `AllowedHosts` already permits `localhost` and `127.0.0.1` |
| **Local HTTPS / Certificates** | `dotnet dev-certs https --trust` + Vite local TLS cert (or trusted dev cert plugin) | Required so browser and Node/Vite proxy establish TLS without insecure workarounds in browser tests |
| **Prohibited Workarounds** | Never disable CSRF middleware, never set `AllowAnyOrigin`, never downgrade `CookieSecurePolicy.Always` | Preserves production security parity in local development |

### Required Future Proxy Verification Test (`WP-FE-01B`)
Before approving any Vite configuration for active development, a reproducible browser test (Playwright) running against `https://localhost:5173` -> Vite proxy -> `https://localhost:56062` must prove:
1. `POST /api/stores/{slug}/auth/login` sets `__Host-RetailFlow.Session` (`Secure`, `HttpOnly`, `SameSite=Lax`).
2. Authenticated `POST`/`PUT`/`DELETE` through the proxy with `X-CSRF: 1` succeeds (`200`/`201`/`204`), confirming `Host`, `Origin`, `Sec-Fetch-Site: same-origin`, and `Scheme` match on the backend.
3. Authenticated `POST` without `X-CSRF: 1` returns `403 CSRF Validation Failed`.
