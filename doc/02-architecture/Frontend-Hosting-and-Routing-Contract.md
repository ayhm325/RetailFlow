# Frontend Hosting and Routing Contract

**Status:** Proposed contract consistent with `ADR-007` and `WP-FE-01A-R1`.
**Verified Host Evidence:** `MapProductHostEndpoints` (`MapFallback`), `UseDefaultFiles`, `UseStaticFiles`, `HostFilteringAllowedHostsValidator`, and `IsSameOriginIfPresent` in [ProductHostExtensions.cs](../../src/RetailFlow.Api/Hosting/ProductHostExtensions.cs); [launchSettings.json](../../src/RetailFlow.Api/Properties/launchSettings.json); [appsettings.Development.json](../../src/RetailFlow.Api/appsettings.Development.json).
**Official Sources:** [Frontend Official Documentation Register](../11-references/Frontend-Official-Documentation-Register.md)
**Traceability:** [Frontend Standards Traceability Matrix](../09-traceability/Frontend-Standards-Traceability-Matrix.md)

---

## 1. Production Same-Origin Hosting & Routing

In production, `RetailFlow.Api` serves built static assets from `wwwroot/` (`UseDefaultFiles()` + `UseStaticFiles()` at lines 465-466 of [ProductHostExtensions.cs](../../src/RetailFlow.Api/Hosting/ProductHostExtensions.cs#L465-L466)) and browser API calls use relative `/api/...` URLs per `ADR-007`.

`MapProductHostEndpoints` ([ProductHostExtensions.cs](../../src/RetailFlow.Api/Hosting/ProductHostExtensions.cs#L526-L580)) already enforces:
- `/api/*` and `/health/*` never fall back to `index.html`.
- Non-`GET`/`HEAD` requests and paths with file extensions return `404` rather than `index.html`.
- SPA fallback requires browser navigation intent (`Accept` negotiation with `Vary: Accept`) and an existing `wwwroot/index.html`.

| Route Class | Owner / Result |
|---|---|
| `/api/**`, `/health/**`, OpenAPI | Product Host; JSON/health semantics, never SPA fallback |
| Existing static asset with extension | Static-file middleware |
| Browser `GET`/`HEAD` navigation without extension | SPA after host fallback eligibility checks |
| Unknown SPA route | SPA route-level not-found view |
| Protected SPA route | Client guard for UX only; server remains authorization authority |
| API `401` | Clear identity/private cache; navigate to validated local login route |
| API `403` | Show access/CSRF-safe failure; do not silently redirect or retry mutation |

*(Router package selection is `DEFERRED` until owner approval. Redirect targets `MUST` be local, route-allowlisted paths.)*

---

## 2. Static Asset Delivery Evaluation (`UseStaticFiles` vs `MapStaticAssets`)

### Official Requirement
- **Reference:** `REF-B-04` (Microsoft ASP.NET Core 10 Static Files & `MapStaticAssets`), `FE-REQ-07`.
- ASP.NET Core 10 provides both runtime disk-based static file middleware (`UseStaticFiles()`) and build-time manifest-based endpoint routing (`MapStaticAssets()`).

### RetailFlow Evidence
- [ProductHostExtensions.cs](../../src/RetailFlow.Api/Hosting/ProductHostExtensions.cs#L464-L466) currently configures `app.UseDefaultFiles();` and `app.UseStaticFiles();`.
- `MapFallback` ([ProductHostExtensions.cs](../../src/RetailFlow.Api/Hosting/ProductHostExtensions.cs#L578)) resolves `index.html` via `app.Environment.WebRootFileProvider.GetFileInfo("index.html")`.
- No Vite `web/` project or `wwwroot/` build integration exists yet (`WP-00`).

### Engineering Interpretation

| Dimension | `UseStaticFiles()` (Current Host) | `MapStaticAssets()` (ASP.NET Core 10) |
|---|---|---|
| **Asset Discovery** | Runtime filesystem scan under `wwwroot/` | Build-time static web assets manifest generated during `dotnet build` / `dotnet publish` |
| **Vite Output Timing & Build Ordering** | Tolerates Vite building into `wwwroot/` before or after `dotnet build` | **Strict ordering required:** Vite build-to-`wwwroot/` `MUST` complete **before** `dotnet build` / `dotnet publish` runs, or hashed assets will be missing from the manifest and return `404` |
| **Fingerprinting** | Relies on Vite's content-hashed filenames (`assets/index-<hash>.js`) | Adds build-time framework fingerprinting and endpoint metadata on top of Vite's hashes |
| **`Cache-Control` & `ETags`** | Emits basic `ETag`; requires explicit `StaticFileOptions.OnPrepareResponse` to set `immutable` caching for `/assets/*` and `no-cache` for `index.html` | Automatically emits `ETag` and immutable caching headers for fingerprinted assets |
| **Gzip / Brotli Pre-compression** | Serves uncompressed files from disk unless response compression or custom pre-compressed middleware is added | Automatically discovers and serves build-time pre-compressed `.gz` / `.br` variants with `Content-Encoding` negotiation |
| **SPA Fallback Interaction** | Works directly with `UseDefaultFiles()` and `MapFallback` checking `WebRootFileProvider` | `MapFallback` still works for `index.html` navigation, but `index.html` itself `MUST` remain uncached (`no-cache`) across deployments |
| **Missing Assets** | Falls through to `MapFallback` (which returns `404` for paths with extensions) | Unmatched asset paths return `404` without hitting disk |
| **Default Document** | Handled by `app.UseDefaultFiles()` before `UseStaticFiles()` | Requires explicit default route or `MapFallback` handling for `/` when `UseDefaultFiles()` is removed |
| **Production Publishing** | Copies `wwwroot/` contents during `dotnet publish` | Embeds manifest and compressed assets into publish output from build-time discovery |

### Proposed Decision
- `PROPOSED` (`ADR-FE-001`, `ADR-FE-005` / `FE-REQ-07`):
  - **Keep `UseStaticFiles()`** (with explicit `Cache-Control` differentiation: `no-cache` for `index.html`, `public, max-age=31536000, immutable` for Vite-hashed `/assets/*`) if frontend and backend builds remain decoupled; **OR**
  - **Adopt `MapStaticAssets()` ONLY IF** the build pipeline (`MSBuild` target or CI job) guarantees that `npm run build` outputs to `wwwroot/` **before** `dotnet build` / `dotnet publish` executes, so the build-time manifest captures 100% of Vite's hashed assets.

### Verification
- Production-like `dotnet publish` + host integration tests verifying: `GET /` serves `index.html` (`no-cache`), hashed JS/CSS assets return `200` with expected `Cache-Control`/`ETag` (and `Content-Encoding` if `MapStaticAssets` is chosen), missing `.js`/`.css` assets return `404` (never `index.html`), and `/api/*` misses return `404`.

---

## 3. Vite Development Security & Proxy Contract

### Official Requirement
- **Reference:** `REF-B-12` (Vite Server Options), `REF-B-03` / `REF-B-06` (CSRF & Origin validation), `REF-A-01` (ASVS 5.0.0), `FE-REQ-04`, `FE-REQ-07`.
- Because `RetailFlow.Api` enforces `CookieSecurePolicy.Always` and `IsSameOriginIfPresent` in [ProductHostExtensions.cs](../../src/RetailFlow.Api/Hosting/ProductHostExtensions.cs#L659-L689), the local Vite development server and proxy **must** satisfy the exact server security contract without disabling CSRF, weakening middleware, or opening broad CORS.

### RetailFlow Evidence
- `launchSettings.json` binds `RetailFlow.Api` Development HTTPS to `https://localhost:56062`.
- `appsettings.Development.json` sets `"AllowedHosts": "localhost;127.0.0.1"`.
- `HostFilteringAllowedHostsValidator` ([ProductHostExtensions.cs](../../src/RetailFlow.Api/Hosting/ProductHostExtensions.cs#L615-L657)) skips strict `AllowedHosts` startup validation only in `Development`, while `IsSameOriginIfPresent` compares `Origin` / `Referer` scheme, host, and port against `HttpRequest.Scheme` + `HttpRequest.Host`.

### Engineering Interpretation

| Parameter | Required Development Configuration | Rationale (Verified in Code & Official Docs) |
|---|---|---|
| **`server.host`** | **`'localhost'` (or `'127.0.0.1'`) — loopback only** | `MUST NOT` set `server.host: true` or `'0.0.0.0'` by default; exposing the unauthenticated dev server on LAN/public interfaces increases local-network attack surface |
| **`server.https`** | **Enabled (`https://localhost:5173`)** | `CookieSecurePolicy.Always` requires HTTPS for `__Host-RetailFlow.Session` transmission |
| **Backend Target** | `https://localhost:56062` (from `launchSettings.json`) | Matches `RetailFlow.Api` Development HTTPS profile |
| **`server.proxy` (`changeOrigin`)** | **`changeOrigin: false` (Preserve browser `Host`)** | `IsSameOriginIfPresent` compares `Origin` (`https://localhost:5173`) against `HttpRequest.Scheme` + `HttpRequest.Host`. Setting `changeOrigin: true` rewrites `Host` to `localhost:56062`, causing a port mismatch (`5173 != 56062`) and `403 CSRF Validation Failed` |
| **`Origin` / `Referer` / `Sec-Fetch-Site`** | Forwarded unchanged by proxy; browser sets `Sec-Fetch-Site: same-origin` | Browser sends same-origin requests to Vite (`5173`); Vite forwards them to Kestrel with matching `Host: localhost:5173` |
| **`server.allowedHosts`** | Explicitly aware of HTTPS limitation (`localhost` / `127.0.0.1` only) | Per Vite official docs (`REF-B-12`), **`server.allowedHosts` checking is skipped when HTTPS is used** (`server.https` enabled). Therefore, `allowedHosts` is **NOT** a complete host-header security barrier under HTTPS; loopback binding (`server.host: 'localhost'`) and backend `AllowedHosts` (`appsettings.Development.json`) remain essential |
| **Local TLS Certificates** | `dotnet dev-certs https --trust` + trusted local Vite TLS cert | Required so browser and Node/Vite proxy establish TLS without insecure `rejectUnauthorized: false` or browser cert bypasses in automated tests |
| **Prohibited Workarounds** | Never disable CSRF middleware, never set `AllowAnyOrigin`, never downgrade `CookieSecurePolicy.Always` | Preserves production security parity in local development |

### Proposed Decision
- `PROPOSED` (`ADR-FE-001`, `ADR-FE-003` / `FE-REQ-07`): Mandate loopback-only `server.host`, local HTTPS, and `server.proxy` with `changeOrigin: false` in `web/vite.config.ts`.

### Verification: 8-Point Proxy Verification Test Design (`WP-FE-01B`)
Before approving any Vite configuration for active development, a reproducible Playwright browser test running against `https://localhost:5173` -> Vite proxy -> `https://localhost:56062` `MUST` prove all 8 points:
1. **`Host` preserved:** Backend observes `Host: localhost:5173` (`changeOrigin: false`).
2. **`Origin` preserved:** Backend observes `Origin: https://localhost:5173` matching `Host`.
3. **`Scheme` preserved:** Backend observes `HttpRequest.Scheme == "https"`.
4. **Session cookie (`__Host-RetailFlow.Session`):** `POST /api/stores/{slug}/auth/login` sets `__Host-RetailFlow.Session` with `Secure`, `HttpOnly`, `SameSite=Lax`, and subsequent proxied requests transmit it.
5. **`Sec-Fetch-Site`:** Browser sends and proxy forwards `Sec-Fetch-Site: same-origin` on same-origin API calls.
6. **`X-CSRF: 1` header:** Frontend transport attaches and proxy forwards `X-CSRF: 1` on unsafe methods (`POST`/`PUT`/`PATCH`/`DELETE`).
7. **Authenticated mutation succeeds:** Authenticated `POST`/`PUT`/`DELETE` through the proxy with `X-CSRF: 1` returns `200`/`201`/`204`.
8. **Rejection without CSRF marker:** Authenticated `POST` through the proxy without `X-CSRF: 1` is rejected with `403 CSRF Validation Failed`.
