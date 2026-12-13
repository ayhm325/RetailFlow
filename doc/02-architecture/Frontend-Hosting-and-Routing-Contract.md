# Frontend Hosting and Routing Contract

**Status:** Approved Architecture Contract — WP-HOST-01 Verified (post-sync CI and publish artifact passed; Frontend Browser E2E/Axe-Core remains separately gated)  
**Date:** 2026-12-13  
**Baseline:** `main` @ `b99b7f96c2f09b0fa2fd86bdf20185de28d27862`; implementation verified on `feature/wp-host-01-react-publish-artifact` @ `b15fa46db6898122cc3c7f97a42ddf466245e01e`  
**Architecture authority:** [ADR-007](./adr/ADR-007-Commercial-MVP-Same-Origin-React-and-COD.md) and [ADR-FE-001](./adr/ADR-FE-001-React-Boundary-and-Same-Origin-Hosting.md)  
**Implementation specification:** [WP-HOST-01](./WP-HOST-01-React-Production-Hosting-Integration.md)

## 1. Hosting Model

RetailFlow's accepted production target is **Same-Origin Hosting**:

~~~text
Browser
  |
  | https://<retailflow-origin>/
  v
ASP.NET Core Product Host
  |-- React SPA (built static assets)
  |-- /api/** (Minimal API)
  |-- Authentication / Authorization
  |-- Session / CSRF / Tenant enforcement
  `-- Health and operational endpoints
~~~

React source remains under `web/`. Production build output is assembled into the Product Host publish artifact under `wwwroot/`. The source tree must not become the destination for generated production files.

**Implementation status:** Same-Origin remains the accepted architecture decision. The build/publish integration (`scripts/publish-product.ps1`, `PublishedArtifactIntegrationTests`, and `.github/workflows/ci.yml`) is implemented and verified locally and by post-sync GitHub CI on `b15fa46` (Push Run `49120550361`; PR Run `49120553963`). The publish artifact was uploaded successfully. The separate Frontend Browser E2E & Axe-Core job was skipped by its repository-variable condition; a local Playwright smoke test against the published Product Host passed.

## 2. Current Runtime Routing Contract

### 2.1 Existing Product Host behavior

`src/RetailFlow.Api/Hosting/ProductHostExtensions.cs` currently:

1. Adds security response headers before static-file and fallback handling.
2. Uses `UseDefaultFiles()` and `UseStaticFiles()`.
3. Maps a guarded SPA fallback that:
   - Never converts `/api/**` or `/health/**` misses into SPA HTML.
   - Accepts only `GET` / `HEAD`.
   - Rejects paths with file extensions.
   - Requires a browser-navigation `Accept: text/html` request with acceptable quality.
   - Requires `wwwroot/index.html` to exist.
4. Serves the SPA index through `ServeSpaIndexHtmlAsync`, which keeps `Cache-Control: no-store` and injects the per-response CSP nonce metadata.

The code can serve the SPA when a valid index and its static assets exist in the runtime web root. The project-owner's local check on 2026-12-13 returned 404 for Product Host `/` and the NexaCore SVG because the assembled frontend files were not present in that web root during the check.

### 2.2 Route ownership

| Route class | Owner / expected behavior |
|---|---|
| `/api/**` | Product Host API semantics; API misses remain 404/ProblemDetails and never become SPA HTML |
| `/health/**` | Product Host health semantics; misses remain 404 |
| Existing static asset path | Static-file middleware returns the asset |
| Missing path with file extension | 404; never `index.html` |
| Browser `GET` / `HEAD` navigation without file extension and `Accept: text/html` | Guarded SPA fallback serves `index.html` when it exists |
| Unknown client-side SPA route | React router owns the not-found UX after SPA fallback |
| Protected SPA view | Client guard is UX only; server-side authorization remains authoritative |
| API 401 | Frontend clears identity/private scoped cache and moves to a validated local login path |
| API 403 | Frontend surfaces authorization/CSRF failure; it must not silently log out or retry a mutation |

## 3. Production Build and Publish Contract

### 3.1 Source/build boundary

| Path | Ownership | Status |
|---|---|---|
| `web/src/**` | Authored React/TypeScript source | Tracked source |
| `web/public/**` | Authored public static assets | Tracked source |
| `web/package.json` / `package-lock.json` | Frontend scripts and locked dependency graph | Tracked source |
| `web/dist/**` | Generated Vite build output | Generated; not committed |
| `src/RetailFlow.Api/wwwroot/**` | Not the destination for this package | No new generated files |
| `artifacts/publish/RetailFlow.Api/**` | Generated assembled publish artifact | Generated; not committed |

### 3.2 Required publish sequence

The implemented canonical entry point is `scripts/publish-product.ps1`:

1. Run `npm ci` in `web/`.
2. Run `npm run build` in `web/`; output is `web/dist/`.
3. Run locked-mode `dotnet restore` for the Product Host project.
4. Run `dotnet publish` for `RetailFlow.Api.csproj` in Release configuration.
5. After `dotnet publish` completes, copy the contents of `web/dist/` to `<PublishDir>/wwwroot/`.
6. Verify the index, local build references, public static assets, and output manifest.
7. Publish/upload the assembled artifact only after required CI gates pass.

Default artifact path: `artifacts/publish/RetailFlow.Api/`.

No production deployment is performed by this process.

### 3.3 Static-file implementation choice

**Accepted for WP-HOST-01: keep `UseDefaultFiles()` + `UseStaticFiles()`.**

The files are copied into the runtime web root after `dotnet publish`. Runtime static-file middleware reads from the configured web root, which defaults to `{CONTENT ROOT}/wwwroot`.

Do not adopt `MapStaticAssets()` in this package. It uses build-time static-asset discovery and a generated manifest; files copied after `dotnet publish` are not represented in that manifest. Reconsider it only through a separate ADR if the pipeline changes to guarantee that Vite output is available before the .NET static-asset manifest is generated.

### 3.4 Content-root requirement

The deployed Product Host must run with a content root whose `wwwroot/` is the assembled publish directory. Any deployment service/container/reverse-proxy configuration that changes the process working directory, content root, or web root must be covered by deployment verification. Do not infer this from a successful local Vite request.

## 4. Asset Cache and Performance Contract

- Preserve `Cache-Control: no-store` on the SPA index.
- Confirm static-file responses have correct `Content-Type` and framework validators such as `ETag` / `Last-Modified` where applicable.
- Vite-imported assets are content-hashed. A long-lived `public, max-age=31536000, immutable` policy may be considered only for verified content-hashed paths.
- Vite `public/` assets are copied with their original names. Stable-name files must not receive blanket immutable caching unless the naming/versioning strategy guarantees cache busting.
- Compression, custom CDN caching, and Core Web Vitals budgets are not introduced by WP-HOST-01. They require measurement and a separate performance decision.

## 5. Development Vite Proxy Contract

The current `web/vite.config.ts` must retain:

| Setting | Required behavior |
|---|---|
| `server.host` | Loopback only (`127.0.0.1`) |
| `server.port` | `5173`, `strictPort: true` |
| `server.https` | Local HTTPS for normal Vite development; do not bypass certificate validation |
| `server.proxy['/api'].changeOrigin` | `false` |
| Backend development origin | `https://localhost:56062` by default |
| API destinations | Relative same-origin `/api/**` paths |

The current developer version is pinned by `web/.nvmrc` to Node.js `24.22.1`; CI uses Node.js 24. GitHub Actions can run the shared publish PowerShell script with `shell: pwsh`; keep the script syntax compatible with Windows PowerShell 5.1 so the developer can run it locally.

Reason: the Product Host checks incoming request origin/host context and uses `CookieSecurePolicy.Always`. Do not solve local proxy errors by disabling CSRF, weakening cookies, opening permissive CORS, or setting `changeOrigin: true`.

## 6. Security Boundaries

1. Same-Origin must remain aligned with ADR-007. Do not introduce cross-origin credentials or broad CORS as a hosting workaround.
2. Only Vite production output is copied under `wwwroot/`; everything there is publicly accessible.
3. Keep API authorization, tenant isolation, session validation, CSRF enforcement, and security response headers unchanged.
4. This contract does not authorize a CSP change. Current `default-src 'self'` behavior may block remote image URLs; review that separately in `WP-CSP-01`.
5. Vite development headers are not a substitute for Product Host production headers.
6. A 404 response carrying CSP headers does not prove that the SPA or its assets are being served.

## 7. Verification Contract

| Area | Required verification |
|---|---|
| Clean build | `npm ci`, typecheck, ESLint, Vitest, Vite build |
| .NET publish | `dotnet publish -c Release` using repository SDK selection |
| Artifact contents | `wwwroot/index.html`, all referenced JS/CSS, public SVG/image assets |
| Root | `GET /` returns 200 HTML with no-store |
| Deep link | Browser navigation to a valid SPA route returns the SPA index |
| Hashed assets | 200 with correct JavaScript/CSS Content-Type |
| Public asset | Public assets included by the Vite build return 200 |
| Missing asset | 404, never SPA index |
| API miss | 404 / API semantics, never SPA index |
| Health miss | 404 / health semantics, never SPA index |
| Security | CSP nonce, security headers, cookies, CSRF, and tenant isolation retain existing behavior |
| CI artifact | The same publish script creates the uploaded artifact after required gates pass |

The current `ProductHostIntegrationTests.StaticFilesAndSpaFallback_WorkWhenIndexExists_AndKeepApiRoutesAs404` is the existing test pattern. WP-HOST-01 must extend verification to the **actual publish output**, not only a hand-created temporary web root.

## 8. Explicitly Separate Work

| Topic | Status / owner |
|---|---|
| Same-Origin topology | Accepted — ADR-007 |
| React-to-Product-Host publish integration | Implemented and verified by WP-HOST-01; see final CI and artifact evidence in the work-package record |
| Remote image source policy / CSP `img-src` | Separate decision — WP-CSP-01 |
| Store Logo Domain validation | Separate decision — WP-LOGO-01 |
| CodeQL DOM alerts | Separate evidence-based investigation — WP-CODEQL-IMG-01 |
| Production platform, domain, reverse proxy, secrets, SQL/Redis/SMTP and rollout | Open operational decisions / Gate E |

## 9. Official References

- [Microsoft — Serve static files in ASP.NET Core 10](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/static-files?view=aspnetcore-10.0)
- [Microsoft — .NET dotnet publish](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-publish)
- [Microsoft — MSBuild target build order](https://learn.microsoft.com/en-us/visualstudio/msbuild/target-build-order)
- [Vite — Static Asset Handling](https://vite.dev/guide/assets.html)
- [Vite — Build Options](https://vite.dev/config/build-options.html)
- [GitHub Actions — Workflow syntax / shell](https://docs.github.com/en/actions/reference/workflows-and-actions/workflow-syntax#jobsjob_idstepsshell)
- [Microsoft — Differences between Windows PowerShell 5.1 and PowerShell 7](https://learn.microsoft.com/en-us/powershell/scripting/whats-new/differences-from-windows-powershell?view=powershell-7.6)
