# ADR-FE-001: React Boundary and Same-Origin Hosting

**Status:** Proposed — Owner Approval Required
**Decision:** Put authored SPA source in `web/`; publish only production build assets to Product Host `wwwroot/`; use relative `/api/...` URLs and a local HTTPS Vite proxy configured with `changeOrigin: false` (preserving browser-visible `Host`, `Origin`, `Sec-Fetch-Site: same-origin`, and HTTPS scheme) so local development satisfies `CookieSecurePolicy.Always` and `IsSameOriginIfPresent` without weakening CSRF or opening CORS.
**Context/evidence:** `ADR-007`; `ProductHostExtensions` (`CookieSecurePolicy.Always`, `IsSameOriginIfPresent`, `UseDefaultFiles`, `UseStaticFiles`, guarded `MapFallback`); `launchSettings.json` (`https://localhost:56062`); `appsettings.Development.json` (`AllowedHosts: "localhost;127.0.0.1"`); and [Frontend-Hosting-and-Routing-Contract.md](../Frontend-Hosting-and-Routing-Contract.md).
**Alternatives rejected:** Source directly in `wwwroot/` (mixes authored/generated files); separate production origin (conflicts with `ADR-007` and broadens CORS/cookie risk); Vite `changeOrigin: true` or disabling CSRF in Development (breaks same-origin security parity).
**Consequences:** Requires approved build orchestration, local HTTPS dev cert setup, and reproducible Vite-proxy + production deep-link/static/API-miss tests (`WP-FE-01B`); no backend change proposed.
