# ADR-FE-001: React Boundary and Same-Origin Hosting

**Status:** Accepted — Owner Approved (2026-12-13); WP-HOST-01 implementation verified by local tests and post-sync GitHub CI  
**Date:** 2026-12-13  
**Owner / Approver:** Project Owner  
**Baseline:** `main` @ `b99b7f96c2f09b0fa2fd86bdf20185de28d27862`; implementation verified on `feature/wp-host-01-react-publish-artifact` @ `b15fa46db6898122cc3c7f97a42ddf466245e01e`  
**Related:** [ADR-007](./ADR-007-Commercial-MVP-Same-Origin-React-and-COD.md), [WP-HOST-01](../WP-HOST-01-React-Production-Hosting-Integration.md), [Frontend Hosting and Routing Contract](../Frontend-Hosting-and-Routing-Contract.md)

## Context

RetailFlow contains an implemented React / TypeScript / Vite client under `web/`. The ASP.NET Core 10 Product Host already contains a static-file pipeline and a guarded SPA fallback, but the current CI path does not assemble the Vite production output into a Product Host publish artifact.

The architectural direction is not new: **ADR-007**, accepted on 2026-11-26, selects Same-Origin React hosting as the production target. The unresolved work is the reproducible build/publish integration and its verification.

### Current repository evidence at this baseline

- `web/package.json` defines `npm run build` as `tsc -b && vite build`.
- `web/.nvmrc` pins the developer Node version to `24.22.1`; the current frontend CI job uses Node.js 24.
- `web/vite.config.ts` configures a loopback HTTPS development server and an `/api` proxy with `changeOrigin: false`.
- `src/RetailFlow.Api/Hosting/ProductHostExtensions.cs` configures `UseDefaultFiles()`, `UseStaticFiles()`, and a guarded `MapFallback`. The fallback serves `index.html` only when it exists in the configured `WebRootFileProvider`.
- `.github/workflows/ci.yml` runs frontend typecheck, ESLint, Vitest, and Vite production build, but does not assemble the Vite output into a .NET publish artifact.
- `global.json` selects .NET SDK `10.0.404` with `rollForward: latestPatch`.

### Runtime evidence supplied by the project owner

A local read-only HTTP check on 2026-12-13 returned:

| Request | Vite `https://localhost:5173` | Product Host `https://localhost:56062` |
|---|---:|---:|
| `GET /` | `200` | `404` |
| `GET /brand/nexacore/logo-compact.svg` | `200` | `404` |

This confirms that Vite served its development page and public asset, while the local Product Host did not have those files in its runtime web root during the check. The CSP header on the Product Host's `404` response is not evidence that the SPA was served: the security-header middleware runs before static-file and fallback handling.

## Decision Drivers

1. Preserve ADR-007's Same-Origin production topology and the existing cookie/CSRF assumptions.
2. Keep authored React source separate from generated frontend output.
3. Keep ordinary .NET build/test workflows independent of Node.js unless a publish operation explicitly requests the combined product artifact.
4. Use the existing Product Host static-file and fallback behavior instead of replacing working middleware without evidence.
5. Make the publish path reproducible on Windows PowerShell 5.1 and GitHub Actions PowerShell 7+.
6. Keep production deployment approval separate from artifact creation.

## Options Considered

### Option A — Dedicated publish orchestration script (Selected)

Use `scripts/publish-product.ps1` to run the frontend production build, run `dotnet publish`, then assemble the Vite `dist/` contents into the publish output's `wwwroot/`.

**Advantages**
- Keeps routine `dotnet build` and `dotnet test` independent of npm.
- Gives local development and CI one repeatable release-artifact path.
- Copies only Vite's production output, not `web/` source or `node_modules/`.
- Works with the current runtime `UseStaticFiles()` pipeline because files are present in the publish directory when the application starts.

**Costs**
- Requires an explicit orchestration step and an artifact-verification gate.
- The script must check native-command exit codes and protect its generated output directory from unsafe cleanup.

### Option B — Put generated Vite output in source `src/RetailFlow.Api/wwwroot`

Not selected. It mixes generated frontend output with backend source, creates working-tree noise, and makes clean/reproducible builds harder to reason about.

### Option C — Invoke npm from the normal .NET project build

Not selected for this work package. It couples ordinary .NET builds to Node/npm availability and introduces build-target ordering and incremental-build concerns. An MSBuild integration can be reconsidered only if a measured need justifies it and target ordering is tested.

### Option D — Use `MapStaticAssets()` with post-publish copying

Not selected. ASP.NET Core's manifest-based static asset endpoints discover assets at build time. Copying Vite output after `dotnet publish` means those copied files are not represented in the generated static-asset manifest. The existing runtime `UseStaticFiles()` middleware is the correct fit for the selected copy-after-publish sequence.

### Option E — Host the production SPA on a separate origin/CDN

Not selected for the current product topology. It conflicts with ADR-007's accepted Same-Origin direction and would require a separate CORS, cookie, CSRF, CSP, and deployment threat assessment.

## Decision

1. Keep authored React/TypeScript/Vite source under `web/`.
2. Build the frontend using the repository lockfile and the existing `npm run build` script. Vite's production output remains `web/dist/`; do not move authored source into `wwwroot/`.
3. Add a PowerShell-compatible orchestration entry point at `scripts/publish-product.ps1`. Its implementation must be compatible with Windows PowerShell 5.1 and PowerShell 7+ / `pwsh`.
4. The publish sequence is:
   1. Run `npm ci` in `web/`.
   2. Run `npm run build` in `web/`.
   3. Run `dotnet restore` for the Product Host project in locked mode, using the SDK selected by `global.json`.
   4. Run `dotnet publish` for `src/RetailFlow.Api/RetailFlow.Api.csproj` in Release configuration.
   5. Copy the **contents** of `web/dist/` into `<PublishDir>/wwwroot/` after `dotnet publish` completes.
   6. Verify that the publish output contains `wwwroot/index.html`, all local files referenced by the built HTML, and the public assets required by the current frontend.
5. Use a repository-owned output directory such as `artifacts/publish/RetailFlow.Api/`. The script may clean only that exact generated output directory; it must not clean the repository, source `wwwroot/`, or an arbitrary caller-supplied path.
6. Keep the existing Product Host `UseDefaultFiles()`, `UseStaticFiles()`, `ServeSpaIndexHtmlAsync`, and guarded `MapFallback` behavior unless a separate code-level finding proves a change is required.
7. Keep browser API calls on relative `/api/...` paths and retain the current Vite development proxy's `changeOrigin: false`.
8. Add a CI artifact-verification job that runs the same publish orchestration after required build/test and frontend quality gates and uploads a publish artifact. Creating this artifact does **not** deploy it.
9. Keep CSP and external image-source policy outside this ADR. The current Product Host policy uses `default-src 'self'` without a separate `img-src`; remote-image policy must be decided in the separate media/CSP work package. Do not widen CSP as a side effect of hosting integration.
10. Production deployment, environment configuration, secrets, SQL/Redis/SMTP provisioning, and Gate E remain separate operational approvals.

## Consequences & Risks

### Positive
- Same-Origin keeps the browser/API topology aligned with ADR-007.
- The Product Host continues to own authentication, authorization, CSRF, tenant boundaries, API routes, and SPA fallback.
- Generated assets remain outside source-controlled application code.
- A single publish entry point can be used by developers and CI.

### Constraints and risks
- The running application must use a content root whose `wwwroot/` is the assembled publish directory. A deployment wrapper that changes the content root or web root must be explicitly verified.
- Files under `wwwroot/` are public static resources. Only distributable frontend build output may be copied there; never copy secrets, `.env` files, `node_modules/`, test output, or authored source.
- Vite-imported assets receive content-hashed names; files copied from Vite's `public/` directory retain their names. Long-lived immutable caching must only be applied to paths whose names are content-versioned. Do not apply a blanket one-year immutable policy to stable-name public files.
- The current SPA index response is deliberately `Cache-Control: no-store` in `ServeSpaIndexHtmlAsync`; preserve this unless a separately tested cache design is approved.
- The Vite development server did not emit the Product Host CSP during the supplied local test. Production browser behavior must be checked against Product Host response headers.
- External images can remain blocked by the current CSP even after the SPA is hosted correctly. This is not a reason to weaken CSP in this work package.

### Rollback

Discard the generated `artifacts/publish/RetailFlow.Api/` artifact and revert only publish-script/CI/documentation changes. No database migration, API contract change, application state change, or production deployment is part of this decision.

## Evidence & Verification

- `CODE:` `web/package.json`, `web/.nvmrc`, `web/vite.config.ts`, `web/index.html`.
- `CODE:` `src/RetailFlow.Api/Hosting/ProductHostExtensions.cs` (static files, guarded fallback, and no-store SPA index serving).
- `CODE:` `src/RetailFlow.Api/Program.cs`.
- `CI:` `.github/workflows/ci.yml` (frontend quality gates; no publish-artifact assembly at this baseline).
- `TEST:` `tests/RetailFlow.Api.IntegrationTests/ProductHostIntegrationTests.cs` — existing static-file / SPA-fallback behavior tests use a controlled temporary web root; extend this pattern to test the actual publish output.
- `RUNTIME:` project-owner local HTTP check on 2026-12-13: Vite root and NexaCore public SVG returned 200; Product Host root and SVG returned 404.
- `STANDARD:` Microsoft ASP.NET Core 10 static files, Vite static asset handling/build options, .NET `dotnet publish`, GitHub Actions PowerShell shell, and PowerShell 5.1/7 compatibility (direct references in WP-HOST-01).

## Approval Boundary

This ADR approves the hosting architecture and implementation direction. `WP-HOST-01` is implemented and verified locally and by post-sync GitHub CI on commit `b15fa46` (Push Run `49120550361`; PR Run `49120553963`), with the Product Host publish artifact uploaded successfully. The separate Frontend Browser E2E & Axe-Core CI job was skipped by its repository-variable condition; the local published-host Playwright smoke test passed. This ADR does **not** approve production deployment, approve a CSP change, or waive separate production-readiness gates.
