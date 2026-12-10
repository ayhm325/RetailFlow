# WP-00 — Frontend Deep Audit

> **Historical snapshot — 2026-12-05; reconciled against source archive 2026-12-09:** The detailed sections below preserve evidence from the pre-frontend checkout at `2c014d8` only. They are **not** the current state. The current archive contains React/TypeScript/Vite under `web/`, Vitest tests, and active frontend build/typecheck/lint gates in CI. Product Host browser E2E remains conditional and deployment of built assets into Production `wwwroot/` is not proven. Re-run the component, accessibility, browser, and ASVS assessments against `web/` before making a conformance claim.

- **Status:** Historical pre-implementation baseline — superseded for current source inventory
- **Audit date:** 2026-12-05
- **Repository evidence:** `main` at `2c014d80092560b6f7960c52a1e8961866b55e24`
- **Scope:** documentation-only audit of the frontend currently present in this repository, its intended host boundary, and the API/security contracts a future SPA must consume.
- **Non-scope:** no application, dependency, CI, or configuration changes; no claim of production readiness, ASVS conformance, WCAG conformance, or measured browser performance.

## Current source-archive reconciliation — 2026-12-09

- Frontend source is present under `web/` (React, TypeScript, Vite, CSS/Tailwind and shared components/pages); `ClientApp/` is not the current project path.
- `web/src/api/client.ts` centralizes same-origin credentials and `X-CSRF: 1` for unsafe requests. Unit/component tests exist under `web/src/**/*.test.*`.
- `.github/workflows/ci.yml` runs Node 24 `npm ci`, typecheck, ESLint, Vitest, and Vite build. Product Host Playwright/Axe E2E remains conditional on `PLAYWRIGHT_E2E_ENABLED` and configured staging credentials/URL.
- `ProductHostExtensions` only serves the SPA when built assets are available under `wwwroot/`; the archive alone does not prove the Production deployment/publish pipeline copies `web/dist` to that location.
- Security status, changes, and unresolved production gates are tracked in [Security-Implementation-Update-2026-12-09.md](../06-security/Security-Implementation-Update-2026-12-09.md). The remainder of this file is retained as a historical pre-implementation assessment and must not be treated as current frontend findings.

## Executive summary

There is **no implemented RetailFlow frontend** in this checkout. `ClientApp/`, `package.json`, TypeScript/JavaScript/TSX source, Vite/Tailwind/ESLint configuration, frontend lockfiles, design-system components, and Product Host frontend tests were not found in tracked source. This agrees with the current implementation in `src/RetailFlow.Api/Program.cs` and the accepted target in [ADR-007](./adr/ADR-007-Commercial-MVP-Same-Origin-React-and-COD.md): a same-origin React SPA is planned, not implemented.

The backend is not a blank starting point. It already provides store-scoped public-catalog, customer, merchant, auth, and platform-admin APIs; cookie authentication; a CSRF marker plus Origin/Referer check; tenant endpoint filters; API-only CSP; static-file middleware; and a guarded SPA fallback. Those are **backend capabilities**, not evidence of a browser client consuming them.

The decisive readiness issue is therefore implementation absence, not a defect in React code. Product UX/IA and visual-direction discovery can proceed as design work, provided they treat all frontend behavior as proposed. React implementation must wait for an approved delivery work package that fixes the frontend contract, generated/owned client types, CSRF bootstrap convention, quality gates, and tenant-cache rules.

## 1. Repository baseline and evidence method

| Item | Observed fact |
|---|---|
| Branch / commit | `main` / `2c014d80092560b6f7960c52a1e8961866b55e24` |
| Working tree before audit output | clean (`git status --short` produced no entries) |
| Product runtime | ASP.NET Core Minimal API, .NET `net10.0`; four Product Host projects under `src/` |
| Frontend project discovery | No `ClientApp/`; no tracked React/TypeScript/Vite/Tailwind/package manifest or frontend lockfile. Generated JavaScript under experimental Playwright artifacts is excluded from Product Host evidence. |
| Documentation alignment | Reconciled with `main @ 2c014d80092560b6f7960c52a1e8961866b55e24`; `doc/README.md` updated accordingly (historical `1a20b7a` records preserved where applicable). |
| Governing decisions | ADR-007 is **Accepted** and makes same-origin React a target architecture. ADR-001–006 have mixed inferred/pending statuses in `doc/02-architecture/adr/README.md`; this audit makes no new decision. |

Sources inspected include `doc/README.md`, `doc/00-governance/Repository-Baseline.md`, `doc/10-open-items/Production-Gaps-and-Decision-Backlog.md`, `doc/01-product/Implemented-Capabilities-and-Scope.md`, architecture/security documentation, ADR-007, endpoint source, and `.github/workflows/ci.yml`.

## 2. Technology and dependency inventory

| Category | Current/implemented evidence | Audit result |
|---|---|---|
| Framework / language | No React, TypeScript, or browser application source | Missing |
| Build / styling / UI | No npm manifest, Vite, Tailwind, Radix, CVA, Lucide, Motion, Storybook, or CSS entry point | Missing |
| Browser state / forms / API cache | No browser-side state, query cache, form library, schema, or generated client | Missing |
| Backend host | `src/RetailFlow.Api/Program.cs`; `ProductHostExtensions` | Implemented host boundary |
| Auth transport | `__Host-RetailFlow.Session`, HttpOnly, Secure, `SameSite=Lax`, `/` path in `AddProductHostInfrastructure` | Implemented server configuration |
| API contract | Minimal API endpoint groups and Development-only OpenAPI; narrative inventory in `doc/04-api/API-Reference.md` | Implemented, but no checked-in OpenAPI artifact or frontend client |
| Test/quality tooling | .NET/xUnit integration and domain tests; Playwright is confined to `experiments/SessionTransportSpike` | No Product Host frontend quality tooling |

No frontend dependency is installed, so there is no version, duplication, licence, abandonment, or vulnerability conclusion to make about frontend packages.

## 3. Architecture map

```mermaid
flowchart LR
  B["Browser client (Not implemented)"] -. "target only" .-> SPA["React SPA (Not implemented)"]
  SPA -. "same-origin target" .-> H["RetailFlow.Api Product Host"]
  H --> MW["ProductHostExtensions (security, auth, CSRF, static files)"]
  H --> EP["Endpoint groups (public / auth / customer / merchant / platform)"]
  EP --> APP["Application contracts"]
  H --> INF["Infrastructure"]
  APP --> DOM["Domain"]
  INF --> DB[("SQL Server")]
  H -. "conditional static serving/fallback" .-> WWW["wwwroot/index.html (Not present)"]
```

`Program.cs` composes the Host and maps `MapAuthEndpoints`, `MapPublicCatalogEndpoints`, `MapMerchantEndpoints`, `MapCustomerOrderEndpoints`, `MapPlatformAdminEndpoints`, and `MapProductHostEndpoints`. No frontend entry point, provider, router, layout, feature module, shared component, client state, or API client relationship is present to map. `UseDefaultFiles`, `UseStaticFiles`, and `MapFallback` are conditional hosting support only: `MapProductHostEndpoints` returns 404 unless `wwwroot/index.html` exists and the navigation request qualifies.

## 4. Route, page, and journey inventory

There are **zero discovered browser routes/pages**. The table below is a contract inventory for future design and implementation; it does not assert a page, loading state, responsive behavior, or frontend test.

| Experience | Verified API capability | Auth | Future UI status |
|---|---|---|---|
| Public storefront | store identity, delivery zones, category/product list and product detail under `/api/stores/{slug}` | Public | APIs implemented; all storefront pages missing |
| Customer | cart mutation, checkout, orders and cancellation in `CustomerOrderEndpoints` | `Customer` + tenant claim match | APIs implemented; account/cart/checkout/confirmation UI missing |
| Merchant | branding, fulfillment, catalog, inventory, images and order lifecycle in `MerchantEndpoints` | `MerchantOwner` + tenant claim match | APIs implemented; merchant workspace UI missing |
| Platform | store lifecycle and user deactivation in `PlatformAdminEndpoints` | `PlatformAdmin` | APIs implemented; admin UI missing |
| Auth/account | registration, login, password reset, confirmation, session and TOTP endpoints in `AuthEndpoints` | endpoint-dependent | APIs implemented; auth/account UI missing |

The API documents pagination/filter/sort for public products (`page`, `pageSize`, `search`, category, sort), but no client data-loading, cancellation, invalidation, responsive behavior, or error display exists. A code-backed end-to-end journey cannot be verified until a browser application exists.

## 5. UI, accessibility, and RTL/LTR assessment

No `ClientApp/src/components/ui/`, CSS, tokens, typography, components, images, layout, or rendered semantic HTML exists. Accordingly, Button/Input/Dialog/etc. have no Reuse/Improve/Replace score and there is no auditable visual identity.

| Capability | Classification | Evidence / required follow-up |
|---|---|---|
| Existing component library | Missing | No frontend source directory or component files |
| Design tokens, typography, responsive styles | Missing | No CSS/Tailwind configuration or entry point |
| WCAG 2.2 AA evidence | Needs further investigation | No rendered pages or automated/manual accessibility tests. WCAG 2.2 is the relevant standard, not a certification ([W3C](https://www.w3.org/TR/WCAG22/)). |
| RTL/LTR support | Missing | No `dir`, logical CSS, locale formatting, or Arabic typography implementation found |
| Browser error/loading/focus states | Missing | API ProblemDetails exists server-side; no presentation layer consumes it |

## 6. API and security readiness assessment

### Confirmed strengths

- `ProductHostExtensions.AddProductHostInfrastructure` configures an HttpOnly, Secure, `SameSite=Lax`, `__Host-`-prefixed application cookie and server-side ticket store.
- Authenticated unsafe requests are rejected unless `X-CSRF: 1` is present and Origin/Referer is same-origin (`UseProductHostPipeline`). This aligns with the CSRF risk created by cookie-authenticated browsers; Microsoft notes SameSite is defense in depth, not a substitute for safe state-changing behavior ([Microsoft Learn](https://learn.microsoft.com/en-us/aspnet/core/security/anti-request-forgery?view=aspnetcore-10.0)).
- Store resolution plus tenant-claim endpoint filters are server-side; future UI must not treat `{slug}` or a stored ID as authorization.
- API/health responses receive a restrictive CSP; non-API responses receive `default-src 'self'; frame-ancestors 'none'; object-src 'none'; base-uri 'self'` plus related security headers.

### Gaps and decisions for the future SPA

- **CSRF convention:** the server currently expects only the marker `X-CSRF: 1` and a same-origin Origin/Referer check. There is no SPA token-bootstrap endpoint or `IAntiforgery` synchronizer-token implementation to consume. This historical audit observation is not a confirmed defect; WP-FE-SEC-01 verified it is non-blocking under ADR-007's same-origin model. Preserve the implemented contract unless an owner-approved security decision changes it; document fetch-wrapper behavior and test it before UI implementation.
- **Contract ownership:** Development-only `MapOpenApi()` has no checked-in OpenAPI artifact, and no TypeScript types/client exist. A future package must choose and approve a source of truth/generation or manual ownership, including error contracts and compatibility/versioning (the existing backlog identifies API versioning as open).
- **Tenant cache/session rules:** no browser cache exists. A future query cache must include store scope in every key, clear scoped data on logout/switch, and never use the route slug as an authorization control. This is a design control to verify, not a present defect.
- **Frontend ASVS scope:** no DOM/XSS sink, browser storage, source map, third-party-script, upload UI, or client-side logging evidence exists. OWASP ASVS 5.0.0 is the selected requirement framework; frontend compliance cannot be inferred from backend controls ([OWASP ASVS](https://asvs.owasp.org/)).

## 7. Performance and quality baseline

| Item | Result | Limitation |
|---|---|---|
| Production frontend bundle / assets | Not measured — no frontend build input/output | No bundle exists |
| LCP / INP / CLS | Not measured | No runnable page or deployed/field environment. Targets are LCP <=2.5s, INP <=200ms, CLS <=0.1 at p75 ([web.dev](https://web.dev/articles/vitals)). |
| React runtime/render/list analysis | Not applicable | No React components |
| Frontend unit/component/E2E/a11y/visual tests | Not found | Experimental Playwright tests do not prove Product Host UI coverage |
| Backend CI | Present | `.github/workflows/ci.yml` restores locked NuGet packages, builds/tests the host and experiments, runs a NuGet vulnerability scan, and runs experimental Playwright; it has no Node/frontend build, lint, type-check, a11y, visual-regression, or browser journey gate. |

No audit command that could produce frontend measurements was safe or applicable; no dependencies were installed.

## 8. Findings and risk register

| ID | Category / severity / confidence | Evidence | Impact | Standard | Corrective action / dependency / suggested WP |
|---|---|---|---|---|---|
| FE-001 | Delivery readiness — **High** — Confirmed | No Product Host frontend source/manifests/configs; ADR-007 calls React a target | No product UI, browser user journeys, or frontend quality/security evidence exists | ADR-007 | Approve a frontend foundation work package; it must preserve same-origin hosting and define an owned app boundary. **WP-FE-01** |
| FE-002 | Contract governance — **High** — Confirmed | `MapOpenApi()` is Development-only; no checked-in artifact/client; `GAP-013` remains open | UI can drift from API errors and DTOs | API-versioning backlog; ADR-007 | Owner decision on contract source/versioning, then generate or govern client types and contract tests. **WP-FE-01** |
| FE-003 | Browser security integration — **Medium** — Strong evidence | Cookie/CSRF pipeline exists, but no fetch wrapper or browser tests | A future SPA could omit CSRF header/origin assumptions or mishandle 401/403/logout | ASVS 5.0.0; Microsoft CSRF guidance | Specify and test same-origin credential, CSRF, session-expiry and cache-clear behavior; no backend change assumed. **WP-FE-02** |
| FE-004 | Tenant isolation UX — **Medium** — Strong evidence | Server tenant filters exist; no client cache/state exists | Future store switching could reveal stale scoped data if cache keys are unscoped | ADR-003; tenant model docs | Add store-keyed cache, logout/switch clearing and cross-store UI tests. **WP-FE-02** |
| FE-005 | Accessibility / localisation — **Medium** — Confirmed absence | No rendered UI, styles, tests, `dir`, or locale layer | WCAG 2.2 AA and Arabic/English support cannot be evaluated or assured | WCAG 2.2 | Establish semantic/component and RTL acceptance criteria before visual implementation; test keyboard/screen-reader/mobile flows. **WP-FE-03** |
| FE-006 | Performance / quality gates — **Medium** — Confirmed | CI has no Product Host frontend jobs; no bundle/runtime metrics | Regressions cannot be detected once a UI is added | Core Web Vitals | Add approved frontend build/type/lint/test/a11y and bundle/field-measurement gates after the app exists. **WP-FE-04** |

## 9. Dependency and reuse matrix

| Capability | Classification | Rationale |
|---|---|---|
| Same-origin host boundary and conditional static serving | Keep and improve | Accepted in ADR-007 and partially provisioned by `ProductHostExtensions`; prove it with SPA assets and tests later |
| Cookie, CSRF, tenant and CSP server controls | Keep | Implemented backend security boundary; frontend must integrate rather than replace it |
| Public/merchant/customer/platform API groups | Keep and improve | Broad API surface exists; contract versioning/types and UI error mapping are missing |
| React app, routing, layouts, shared components, tokens | Missing | No Product Host implementation exists |
| Client query/cache, mutation, forms and validation layer | Missing | No frontend state/code exists |
| Design system / Storybook | Missing | No components or stories found |
| Product Host frontend test stack | Missing | Experimental Playwright is not reusable proof without an approved migration/integration plan |
| API pagination/filtering semantics | Keep and improve | Public catalog endpoints expose these semantics; future UX must be designed and tested against them |

## 10. Traceability and next-phase readiness

| Requirement/control | Evidence | Verification for later work | Work package |
|---|---|---|---|
| Same-origin SPA | ADR-007; static/fallback support in `ProductHostExtensions` | Served production build, deep-link, cookie/CSRF E2E tests | WP-FE-01/02 |
| Store-scoped isolation | `StoreResolutionEndpointFilter`, `TenantClaimMatchEndpointFilter`; API integration tests | Cross-store switch, cache-clear and BOLA browser tests | WP-FE-02 |
| CSRF and cookie session | `UseProductHostPipeline`; `AuthEndpoints` | Positive/negative state-change browser tests and logout/session-expiry tests | WP-FE-02 |
| WCAG 2.2 AA / RTL | No implementation evidence | Manual keyboard/screen-reader/mobile/RTL plus targeted automation | WP-FE-03 |
| Core Web Vitals | No page/bundle measurement | Lab and field p75 measurement once deployed | WP-FE-04 |

### Readiness decision

| Proposed phase | Readiness | Condition |
|---|---|---|
| WP-01 Product UX & Information Architecture | **Conditionally ready** | May perform discovery and define journeys/information architecture from the verified API and product scope, but must label outputs Proposed and must not imply existing screens or user research. |
| WP-02 Creative Art Direction & Visual Identity | **Conditionally ready** | May define a visual direction and design-system brief, but cannot validate it in RetailFlow until frontend foundation and accessibility/RTL criteria are approved. |
| Frontend implementation | **Not ready** | Blocked on the absence of the application plus FE-002 through FE-006 foundations. |

## Recommendations requiring owner approval

1. Approve WP-FE-01 as the smallest foundation scope: React app location/hosting integration, version-pinned tooling, API contract ownership, routing boundary, and a non-production skeleton. Do not select libraries in this audit.
2. Before implementation, approve the SPA security integration contract (credentials, `X-CSRF`, same-origin handling, session expiry/logout, cache clearing) and the store-context/cache model.
3. Set baseline frontend quality gates only after the first runnable UI exists: type/lint, component and browser journeys, accessibility/RTL coverage, and bundle/Core Web Vitals measurement.

These are recommendations, not approved architecture decisions. They introduce no dependency and change no product source.

## Validation record

Read-only inspection: Git status/branch/HEAD/tree; tracked-file discovery for frontend manifests/configuration and source; endpoint and middleware source; documentation, ADRs, API reference, test projects and CI workflows. Official references checked: OWASP ASVS 5.0.0, W3C WCAG 2.2, Google web.dev Web Vitals, and Microsoft Learn CSRF guidance. No build, tests, linter, or browser audit ran because no Product Host frontend artifact exists; no existing command could validate absent frontend code.
