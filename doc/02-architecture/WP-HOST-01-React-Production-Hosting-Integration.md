# WP-HOST-01 — React Production Hosting Integration

**Status:** Verified (post-sync local verification, successful GitHub CI, uploaded publish artifact, and independent diff review)  
**Date:** 2026-12-13  
**Owner / Approver:** Project Owner (architecture and specification approved)  
**Baseline:** `main` @ `b99b7f96c2f09b0fa2fd86bdf20185de28d27862`; verified implementation head `feature/wp-host-01-react-publish-artifact` @ `b15fa46db6898122cc3c7f97a42ddf466245e01e`  
**Related ADRs:** [ADR-007](./adr/ADR-007-Commercial-MVP-Same-Origin-React-and-COD.md), [ADR-FE-001](./adr/ADR-FE-001-React-Boundary-and-Same-Origin-Hosting.md)  
**Related Contract:** [Frontend Hosting and Routing Contract](./Frontend-Hosting-and-Routing-Contract.md)  
**Engineering Methodology:** RetailFlow Engineering Methodology v1.5

> **تحديث الحالة (2026-12-13 — `Verified`):** تم تنفيذ مسار النشر والتحقق محلياً بعد دمج `main`، ثم نجح `RetailFlow CI` على commit النهائي `b15fa46db6898122cc3c7f97a42ddf466245e01e` في Push Run `49120550361` وPR Run `49120553963`. نجحت وظائف Windows PowerShell 5.1 وSQL Integration Shards الثلاثة وFrontend Quality Gates وتجميع Product Host artifact واختباره. تم رفع artifact باسم `retailflow-product-host-publish-b15fa46db6898122cc3c7f97a42ddf466245e01e` (30,965,965 bytes؛ SHA-256 `bdb9021ec75185b15dc33600e486390f1ed02ffa4fff71e707208d0d99f0487f`). وظيفة Frontend Browser E2E & Axe-Core كانت `Skipped` بسبب شرط تفعيل المتغير في GitHub؛ ويظل دليل WP-HOST-01 الخاص بتشغيل الـ publish output مغطى باختبار Playwright المحلي المسجل أدناه. لا يتضمن هذا الإغلاق نشر التطبيق إلى Production أو إغلاق Gate E.

## 1. Objective

Connect the existing React/TypeScript/Vite application under `web/` to the ASP.NET Core 10 Product Host by producing one reproducible publish artifact containing:

- The ASP.NET Core Product Host and its dependencies.
- The Vite production `index.html`.
- Vite-generated hashed JavaScript/CSS assets.
- Public frontend assets copied by Vite from `web/public/`.

The browser must receive the SPA and its `/api/**` requests from the same production origin in accordance with accepted ADR-007.

## 2. Baseline and Verified Current State

### 2.1 Repository and toolchain

| Item | Verified state at baseline |
|---|---|
| Product Host | ASP.NET Core `net10.0` |
| .NET SDK | `global.json`: `10.0.404`, `rollForward: latestPatch` |
| Frontend | React 19 / TypeScript / Vite under `web/` |
| Developer Node version | `web/.nvmrc`: `24.22.1` |
| CI Node version | Node.js 24 |
| Frontend build | `npm run build` = `tsc -b && vite build` |
| Vite output | Default `dist/`; no custom `outDir` or `base` configured in `vite.config.ts` |
| Product Host static pipeline | `UseDefaultFiles()` + `UseStaticFiles()` |
| SPA fallback | Requires an existing `wwwroot/index.html`; excludes API/health routes, file-extension paths, and non-browser-navigation requests |
| Current CI | Frontend typecheck, ESLint, Vitest and Vite production build; no assembled Product Host publish artifact |

### 2.2 Runtime evidence supplied by the project owner

Local HTTPS GET checks on 2026-12-13 produced:

| Request | `https://localhost:5173` (Vite) | `https://localhost:56062` (Product Host) |
|---|---:|---:|
| `GET /` | 200 | 404 |
| `GET /brand/nexacore/logo-compact.svg` | 200 | 404 |

The result proves that the Vite development host served its page and public asset. It also proves that the local Product Host did not have those files in its web root during the check. The CSP response header on the Product Host 404 is produced by earlier response-header middleware; it does not mean that the SPA page or asset was served.

### 2.3 Existing code and tests

- `CODE:` `web/package.json` — frontend scripts and lockfile-managed dependencies.
- `CODE:` `web/.nvmrc` — developer Node version.
- `CODE:` `web/vite.config.ts` — loopback development server, HTTPS, `/api` proxy, and `changeOrigin: false`.
- `CODE:` `web/index.html` — SPA entry point.
- `CODE:` `src/RetailFlow.Api/Hosting/ProductHostExtensions.cs` — security headers, static-file middleware, guarded SPA fallback, and no-store index response.
- `CODE:` `src/RetailFlow.Api/Program.cs` — Product Host composition.
- `CI:` `.github/workflows/ci.yml` — current build/test/frontend gates.
- `TEST:` `tests/RetailFlow.Api.IntegrationTests/ProductHostIntegrationTests.cs` — existing static-file and SPA-fallback tests use a controlled web root; extend this verification pattern for the real publish output.

### 2.4 CI evidence boundary

The initial investigation used the earlier `main` baseline at `db51cc985b2d8e2005aa33350a1f25cd01b3375b`, so older CI runs were not treated as proof for this work package. After reconciling the feature branch with `main` at `b99b7f96c2f09b0fa2fd86bdf20185de28d27862`, post-sync CI completed successfully on final commit `b15fa46db6898122cc3c7f97a42ddf466245e01e` (Push Run `49120550361`; PR Run `49120553963`) and uploaded the publish artifact.

## 3. Approved Architecture

~~~text
Repository
  web/                              authored React + TypeScript source
    public/                         stable-name public assets
    src/                            authored application code
    package-lock.json               dependency lock
      |
      | npm ci
      | npm run build
      v
  web/dist/                         Vite production output
      |
      | dotnet restore (locked mode)
      | dotnet publish
      | copy dist contents after publish
      v
  artifacts/publish/RetailFlow.Api/
    RetailFlow.Api.dll
    *.deps.json / *.runtimeconfig.json / dependencies
    wwwroot/
      index.html
      assets/                       hashed JS/CSS and imported assets
      brand/                        public files copied by Vite
      ...
      |
      v
  ASP.NET Core Product Host
    React SPA + /api/** + auth/session/CSRF + tenant authorization
    served from one production origin
~~~

### 3.1 Publish orchestration

Create `scripts/publish-product.ps1`.

The script must be compatible with:
- Windows PowerShell 5.1 for the developer workstation.
- PowerShell 7+ (`pwsh`) for cross-platform GitHub Actions execution.

Keep the script within the shared syntax/API subset. Do not use PowerShell 7-only operators or cmdlets.

### 3.2 Required sequence

The orchestration script must execute and validate this sequence:

1. Resolve the repository root from `$PSScriptRoot`; do not depend on the caller's current directory.
2. Verify the required commands are available: Node/npm and the .NET SDK selected by `global.json`.
3. Run `npm ci` from `web/`. Do not run `npm install` or mutate the lockfile.
4. Run `npm run build` from `web/`. Stop immediately on a non-zero exit code.
5. Verify `web/dist/index.html` exists and the production HTML does not contain the Vite dev client/HMR entry.
6. Validate every local script/stylesheet reference in the generated HTML resolves to a file within `web/dist/`. Reject path traversal and missing local build outputs. External URLs must not be treated as local files.
7. Run `dotnet restore src/RetailFlow.Api/RetailFlow.Api.csproj --locked-mode` from the repository root.
8. Run `dotnet publish src/RetailFlow.Api/RetailFlow.Api.csproj --configuration Release --no-restore --output artifacts/publish/RetailFlow.Api` from the repository root.
9. Copy the **contents** of `web/dist/` into `artifacts/publish/RetailFlow.Api/wwwroot/` after `dotnet publish` completes. Preserve relative paths and overwrite only within this generated publish directory.
10. Verify the assembled output contains `wwwroot/index.html`, all referenced local assets, and the public assets required by the current frontend (including the NexaCore compact logo if it remains in the current public asset set).
11. Emit a deterministic summary of the output path, file count and total bytes. Do not print secrets, environment values, or configuration contents.
12. Return a non-zero exit code if any command or validation fails.

### 3.3 Output safety

- The default output is exactly `artifacts/publish/RetailFlow.Api/` under the repository root.
- Cleanup may remove only this exact generated output directory before rebuilding. It must not remove `artifacts/` wholesale, project source directories, or any user-configured deployment directory.
- Do not create or populate `src/RetailFlow.Api/wwwroot/` as part of this work package.
- Do not copy `web/src/`, `node_modules/`, `.env*`, local certificates/keys, test reports, coverage, or other repository content into `wwwroot/`.
- `wwwroot/` is public by design. Only files intended for unauthenticated browser delivery may be placed there.
- Check every native command's exit code explicitly; PowerShell's `$ErrorActionPreference = 'Stop'` alone is not sufficient for all native-command failures in Windows PowerShell 5.1.
- On Windows, command resolution must account for the Node/npm command shims; the script must work from Windows PowerShell 5.1 without requiring a change to the user's execution policy.

## 4. Product Host Runtime Decision

Keep the existing runtime middleware for this work package:

~~~csharp
app.UseDefaultFiles();
app.UseStaticFiles();
~~~

Keep the existing guarded `MapFallback` and `ServeSpaIndexHtmlAsync` behavior. Do not replace these with `MapStaticAssets()` in this package.

**Reason:** `UseStaticFiles()` serves from the runtime web root. The selected orchestration copies Vite output into the publish directory **after** `dotnet publish`. `MapStaticAssets()` uses build-time static-asset discovery and generated manifests; assets copied after publish are not part of that manifest. Adopting `MapStaticAssets()` would require a different build-order design and is explicitly out of scope.

The deployed process must run with a content root whose `wwwroot/` is the assembled publish directory. If the hosting platform changes the process working directory, `ContentRootPath`, or `WebRootPath`, that configuration must be validated rather than assumed.

## 5. Cache and Delivery Policy

1. Preserve the current SPA index behavior: `ServeSpaIndexHtmlAsync` returns `Cache-Control: no-store`. Do not weaken this during asset integration.
2. Verify static files return correct `Content-Type` and the validators supplied by the current static-file middleware (such as `ETag` / `Last-Modified` where applicable).
3. Vite-imported assets use content-hashed names and may be considered for long-lived immutable caching only after the built output confirms this property and the response policy is tested.
4. Files from Vite `public/` retain their names. Do not apply a blanket one-year immutable cache policy to stable-name public files unless a versioned naming or explicit revalidation strategy is introduced.
5. Bundle-size, transfer-size, compression, and cache-header changes beyond what is needed to serve the artifact are measured separately. Do not add a second compression layer without verifying the existing hosting/proxy behavior.

## 6. Security and Scope Boundaries

This work package must **not**:
- Change API routes, request/response DTOs, OpenAPI contracts, or error contracts.
- Change authentication, cookie attributes, server-side session storage, CSRF checks, Origin/Fetch Metadata validation, or authorization.
- Change tenant/store resolution or authorization boundaries.
- Change cart, checkout, order, inventory, or other business state transitions.
- Change database schema or add migrations.
- Widen CORS or change production origin topology.
- Modify CSP or add external image hosts. CSP/image-source policy is tracked separately as `WP-CSP-01`.
- Add a generic URL/media validator or change CodeQL alert dispositions.
- Deploy to a real production environment or consume production credentials.

### Known CSP boundary

The current Product Host HTML policy uses `default-src 'self'` and does not declare a separate `img-src`. Under CSP fallback rules, remote image URLs may therefore remain blocked in the Product Host even after the SPA bundle is served correctly. The Vite development server did not emit the Product Host CSP in the supplied local check.

Do not treat that as a hosting failure or silently broaden policy here. Decide whether RetailFlow needs remote image origins, a controlled media host, or another media-delivery model in `WP-CSP-01`, using actual product requirements and official CSP guidance.

## 7. CI Integration

Add a dedicated publish-artifact verification path to `.github/workflows/ci.yml` during the implementation phase.

Required behavior:

1. Run only after required Product Host build/integration gates and frontend quality gates have passed.
2. Use Node.js 24 (aligned with `web/.nvmrc` and the existing CI job) and the .NET SDK selected from `global.json`.
3. Execute the same `scripts/publish-product.ps1` used locally; do not duplicate publish/copy logic in YAML.
4. Execute the script with GitHub Actions `shell: pwsh`.
5. Verify the assembled artifact layout and upload `artifacts/publish/RetailFlow.Api/` as a CI artifact.
6. Keep artifact creation separate from deployment. Do not add deployment credentials, production environment approvals, or release promotion in this work package.
7. If a live HTTP smoke test is run, it must use a disposable/non-production test environment. It must not connect to `RetailFlowProduct` or a real tenant/customer database.

The first implementation may rebuild the frontend in the artifact job for a hermetic, single-command release path. If build duplication becomes material, optimize only after measuring and preserving the integrity link between the tested frontend output and uploaded publish artifact.

## 8. Test-Driven Implementation Plan

### RED — prove the missing integration

Add or extend tests so the publish-output verification fails before the integration exists. At minimum, tests must detect:
- Missing `wwwroot/index.html`.
- Missing referenced JS/CSS files.
- Missing public assets copied from Vite `public/`.
- An index that incorrectly points at the Vite development server.
- A missing static asset being returned as HTML.

### GREEN — smallest implementation

Implement the orchestration script and CI artifact path. Do not change runtime middleware unless publish-artifact tests prove a code defect in it.

### REFACTOR

Remove duplicated orchestration only where behavior remains identical. Keep the artifact path, copy boundary, and validation explicit.

## 9. Acceptance Criteria

| ID | Acceptance criterion | Evidence required |
|---|---|---|
| HOST-AC-01 | Clean lockfile install succeeds | `npm ci` exit code 0; no lockfile modification |
| HOST-AC-02 | Frontend production build succeeds | `npm run build` exit code 0 |
| HOST-AC-03 | Product Host publishes in Release | `dotnet publish` exit code 0 |
| HOST-AC-04 | Vite output is assembled under publish `wwwroot/` only | File manifest and no source-tree `wwwroot/` modifications |
| HOST-AC-05 | Every local file referenced by built `index.html` exists | Script validation / test |
| HOST-AC-06 | Required public assets are present in publish output | File manifest matches the current Vite public asset set |
| HOST-AC-07 | Product Host returns the SPA index for `GET /` and browser deep links | HTTP integration/smoke test: 200 + `text/html` |
| HOST-AC-08 | Hashed JS/CSS and public static assets are served | HTTP 200 + correct Content-Type |
| HOST-AC-09 | SPA index remains non-cacheable | `Cache-Control: no-store` |
| HOST-AC-10 | Missing JS/CSS/static assets return 404, not `index.html` | HTTP negative tests |
| HOST-AC-11 | Unknown `/api/**` and `/health/**` remain 404 and never receive SPA HTML | HTTP negative tests |
| HOST-AC-12 | Existing CSP nonce injection and security headers remain intact | Response-header and HTML assertions |
| HOST-AC-13 | Existing authentication, session, CSRF, and tenant-isolation tests remain unchanged and pass | Existing focused suites and CI |
| HOST-AC-14 | Publish artifact can be uploaded/retrieved from CI | GitHub Actions artifact evidence |
| HOST-AC-15 | No production deployment occurs | No deployment workflow/environment change in this WP |

## 10. Rollback

- Stop using the newly assembled artifact and retain the previous valid release artifact.
- Revert only the publish orchestration, publish-artifact CI integration, related tests, and documentation changes if they cause regressions.
- Do not delete or rewrite `web/` source, change runtime authentication/CSRF, or alter the database to roll back this work.
- A failed publish verification blocks artifact promotion; it must not be bypassed.

## 11. Required Deliverables

- `scripts/publish-product.ps1`.
- Focused publish-output validation and Product Host integration tests.
- A CI job that executes the same script and uploads the publish artifact.
- Updated ADR-FE-001, this specification, the hosting/routing contract, ADR index, and documentation index.
- Evidence report containing the final publish path, artifact manifest, test commands/results, CI run URL, and reviewed diff.

## 12. Official References

### Microsoft / .NET

1. **ASP.NET Core 10 — Static files:** the web root defaults to `{CONTENT ROOT}/wwwroot`; `UseStaticFiles()` serves files from the configured web root; manifest-based static assets have a build-time discovery model.  
   https://learn.microsoft.com/en-us/aspnet/core/fundamentals/static-files?view=aspnetcore-10.0
2. **.NET — dotnet publish:** creates deployment-ready application output and supports explicit output configuration.  
   https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-publish
3. **MSBuild — Target build order:** `DependsOnTargets`, `BeforeTargets`, and `AfterTargets` determine target execution order; XML element order alone does not.  
   https://learn.microsoft.com/en-us/visualstudio/msbuild/target-build-order

### Vite / GitHub / PowerShell

4. **Vite — Static Asset Handling:** `public/` assets are served at root during development and copied to the root of `dist/` as-is; imported assets are part of the build graph and receive hashed names.  
   https://vite.dev/guide/assets.html
5. **Vite — Build Options:** `build.outDir` defaults to `dist`; the asset directory defaults to `assets`.  
   https://vite.dev/config/build-options.html
6. **GitHub Actions — Workflow syntax:** `pwsh` is a supported shell on runner platforms.  
   https://docs.github.com/en/actions/reference/workflows-and-actions/workflow-syntax#jobsjob_idstepsshell
7. **Microsoft — PowerShell version differences:** identifies compatibility differences that the shared publish script must avoid.  
   https://learn.microsoft.com/en-us/powershell/scripting/whats-new/differences-from-windows-powershell?view=powershell-7.6

### Project decision source

- [ADR-007 — Same-Origin React Hosting](./adr/ADR-007-Commercial-MVP-Same-Origin-React-and-COD.md), accepted 2026-11-26.
- [ADR-FE-001 — React Boundary and Same-Origin Hosting](./adr/ADR-FE-001-React-Boundary-and-Same-Origin-Hosting.md), accepted 2026-12-13.

## 13. Open Items Not Closed by WP-HOST-01

| ID | Open item | Separate owner/work package |
|---|---|---|
| OPEN-HOST-01 | Select and verify the actual production hosting platform, process working directory, content root, reverse proxy / forwarded-header settings, and domain | Production deployment / Gate E |
| OPEN-CSP-01 | Decide whether external image sources are a product requirement and define the narrowest viable CSP/media policy | `WP-CSP-01` |
| OPEN-MEDIA-01 | Decide whether future production media should use merchant URLs, a controlled first-party media store, or an approved CDN | Media architecture decision |
| OPEN-PERF-01 | Establish production bundle/transfer-size and cache-performance baselines from the assembled artifact | Performance verification work package |

**Closure rule:** WP-HOST-01 is complete only after the publish script, artifact verification, Product Host HTTP tests, CI artifact, and independent diff review all pass. Merely creating `wwwroot/` or seeing `GET /` succeed on Vite does not close this package.

## 14. Post-Sync Verification Evidence (2026-12-13)

- **Pre-sync PR CI (`2b73f052aff58b3997bcfeb07ac287c2e96e8af6`):** `RetailFlow CI` Run [`49116285117`](https://github.com/ayhm325/RetailFlow/actions/runs/49116285117) passed (`windows-powershell-51-publish`, `publish-product-artifact`, `Build, SQL Integration & Playwright E2E`, `SQL Integration Shard 1/2/3`, `Frontend Quality Gates`, `CodeQL`). This run preceded the merge of `origin/main` (`b99b7f96c2f09b0fa2fd86bdf20185de28d27862`).
- **Post-sync local verification (after merge commit `f8b6b7d` on Windows PowerShell `5.1.29683.1000`, Node `v24.22.1`, npm `11.19.1`, .NET SDK `10.0.404`):**
  - `.\scripts\tests\Test-PublishProduct.ps1`: **9/9 passed** (including `javascript:` scheme and backslash path regression checks, plus isolated nested-junction `Remove-Item -Recurse` PoC).
  - `.\scripts\publish-product.ps1` (invoked from `$env:TEMP`): **succeeded** — `Frontend files: 60` (`2,055,558` bytes), `Publish files: 130` (`91,268,981` bytes) at `artifacts/publish/RetailFlow.Api/`.
  - `PublishedArtifactIntegrationTests`: **1/1 passed** against disposable `(localdb)\MSSQLLocalDB`.
  - Local Playwright smoke test against published `RetailFlow.Api.dll` (`http://127.0.0.1:56199`): `GET /` (`200`, `no-store`), `/s/nexacore` (`200`, `no-store`), `/brand/nexacore/logo-compact.svg` (`200`, `image/svg+xml`), and 23 hashed JS/CSS/brand asset requests (`200`), `pageErrors: []`, `failedRequests: []` (`503` API console logs from unseeded disposable DB).
- **Post-sync GitHub Actions CI:** Push Run [`49120550361`](https://github.com/ayhm325/RetailFlow/actions/runs/49120550361) and PR Run [`49120553963`](https://github.com/ayhm325/RetailFlow/actions/runs/49120553963) both completed with `success` for `b15fa46db6898122cc3c7f97a42ddf466245e01e`. The three SQL Integration Shards, Build/SQL Integration job, Frontend Quality Gates, Windows PowerShell 5.1 publish compatibility, and Product Host artifact assembly/HTTP verification all passed.
- **Uploaded artifact:** `retailflow-product-host-publish-b15fa46db6898122cc3c7f97a42ddf466245e01e`; 30,965,965 bytes (GitHub artifact archive); SHA-256 `bdb9021ec75185b15dc33600e486390f1ed02ffa4fff71e707208d0d99f0487f`. [Push run and artifact](https://github.com/ayhm325/RetailFlow/actions/runs/49120550361).
- **Browser E2E boundary:** `Frontend Browser E2E & Axe-Core (Playwright)` was skipped by its `PLAYWRIGHT_E2E_ENABLED` workflow condition. The local Playwright smoke test against the published `RetailFlow.Api.dll` passed for `/`, `/s/nexacore`, the public SVG, and 23 hashed JS/CSS/brand asset requests, with no page errors or failed asset requests. Its disposable database was intentionally unseeded, so API calls logged `503`; this smoke test is evidence for host/static-asset delivery, not business API behavior.
- **Independent diff review:** Reviewed all 12 changed files in PR #46. No blocking implementation defect was identified. The branch is 20 commits ahead of `main` and 0 behind, with GitHub reporting it mergeable. No unresolved review threads or issue comments were present; Copilot's review could not run because of quota limitations.
- **Closure:** HOST-AC-01 through HOST-AC-15 are supported by the local and CI evidence above. Production platform configuration, deployment, CSP/media policy, and performance work remain separate open items.
