# Frontend CI Quality Gates

> **تحديث أمني (2026-12-27):** يضاف إلى هذه البوابات **GitHub CodeQL Default Setup** (`javascript-typescript` وغيرها)، و`npm audit --audit-level=high`، وCycloneDX SBOM مبني على `web/package-lock.json` ضمن `.github/workflows/security-controls.yml` (بعد سحب الملف المكرر `security-supply-chain.yml`). نجاح هذه البوابات يُثبت بنتيجة GitHub Actions الفعلية لكل Commit/PR.

**Work Package:** `WP-FE-DOC-01` (Workstream H)
**Status (source archive 2026-12-09):** `Partially Implemented` — frontend build/typecheck/lint/Vitest gates are active in `ci.yml`; Product Host Browser E2E remains conditional on repository configuration.
**Source provenance:** `RetailFlow-Audit.zip` (no `.git`; branch/commit SHA not provable). Earlier baseline references below are historical.
**Official Sources:** [Frontend-Official-Documentation-Register.md](../11-references/Frontend-Official-Documentation-Register.md) (`REF-A-01`, `REF-A-02`, `REF-B-12`, `REF-B-16`, `REF-B-17`, `REF-B-18`)
**Traceability:** [Frontend-Standards-Traceability-Matrix.md](../09-traceability/Frontend-Standards-Traceability-Matrix.md) (`FE-REQ-01`..`FE-REQ-10`)
**Related Standards:** [Frontend-Accessibility-UX-and-Performance-Standards.md](../02-architecture/Frontend-Accessibility-UX-and-Performance-Standards.md)
**Related ADRs:** [ADR-FE-001](../02-architecture/adr/ADR-FE-001-React-Boundary-and-Same-Origin-Hosting.md), [ADR-FE-002](../02-architecture/adr/ADR-FE-002-API-Contract-Ownership-and-Type-Generation.md), [ADR-FE-003](../02-architecture/adr/ADR-FE-003-Browser-Session-and-CSRF-Integration.md), [ADR-FE-004](../02-architecture/adr/ADR-FE-004-Tenant-Context-and-Client-Cache-Isolation.md), [ADR-FE-005](../02-architecture/adr/ADR-FE-005-Routing-Error-Handling-and-SPA-Host-Contract.md), [ADR-FE-006](../02-architecture/adr/ADR-FE-006-Frontend-CI-and-Quality-Gates.md)

## 1. Current Repository Evidence — Source Archive `2026-12-09`

The earlier statement that no Product Host frontend CI existed is superseded. Current `.github/workflows/ci.yml` contains `frontend-quality-gates` for React/TypeScript: Node.js 24 setup, `npm ci`, TypeScript typecheck, ESLint, Vitest, and Vite production build. These checks run as a regular CI job on the workflow triggers.

`frontend-e2e` exists separately in `.github/workflows/ci.yml` and runs by default unless explicitly opted out (`if: ${{ vars.PLAYWRIGHT_E2E_ENABLED != 'false' }}`), provisioning an isolated ephemeral SQL Server 2022 + digest-pinned Redis 8 environment, ephemeral TLS/DataProtection cert and masked per-run secrets, `RetailFlow.E2E.Seeder` (`E2EDatabaseGuard`), and the published Product Host (`https://127.0.0.1:56062`). Locally (`WP-QA-01`, `2026-12-14`), the isolated suite passed `20/20` Playwright + Axe-Core checks alongside `182/182` Vitest tests, `10/10` `e2e-env.test.ts`, and `7/7` `E2EDatabaseGuard` self-tests; CI execution on GitHub Actions is pending PR/Push. The full workflow source is described in [CI-Pipeline.md](./CI-Pipeline.md).

---

## 2. Testing Boundaries (9 Layers)

Each testing boundary has a distinct purpose, runtime cost, and failure signal. Lower layers `MUST` remain fast and deterministic; higher layers `MUST NOT` be duplicated where a lower layer already proves the invariant.

| # | Testing Boundary | Scope & Ownership | Candidate Tooling | Primary Invariants Verified |
|---|---|---|---|---|
| 1 | **Unit Tests** | Pure TypeScript modules: transport `ProblemDetails` normalizer, URL allowlist, `Intl` currency/date formatters (`JOD` 3 decimals), query-key builders, state reducers | Vitest | Deterministic logic, error-code mapping, tenant cache-key structure, zero `any` leaks |
| 2 | **Component Tests** | Isolated React components & WAI-ARIA APG primitives (forms, modals, tabs, menus, error summaries) | Vitest + React Testing Library | DOM semantics, keyboard bindings, `aria-invalid`/`aria-describedby`, `dir="rtl"`/`"ltr"` behavior |
| 3 | **Integration Tests** | Multi-component flows with mocked/intercepted HTTP transport or local Vite proxy against `RetailFlow.Api` | Vitest + MSW / ASP.NET Core TestHost | TanStack Query `AbortSignal` cancellation, `401`/`403` state transitions, store-switch cache purge |
| 4 | **Browser E2E Tests** | Full browser against real `RetailFlow.Api` + SQL Server (or Vite dev proxy in `WP-FE-01B`) | Playwright (`REF-B-17`) | `__Host-RetailFlow.Session` cookie behavior, `X-CSRF: 1` enforcement, deep links, `/api/*` 404, Store A -> Store B isolation |
| 5 | **Visual Regression** | Pixel/layout snapshots of stable UI states across `ltr` (`en`) and `rtl` (`ar`) and mobile/desktop viewports | Playwright `toHaveScreenshot` / Storybook visual runner | Layout regressions, RTL mirroring, overflow/clipping, font/spacing drift |
| 6 | **Accessibility Automation** | Automated DOM rule checks on Storybook stories and rendered Playwright pages | `@storybook/addon-a11y` / `@axe-core/playwright` | Color contrast (`1.4.3`), missing labels (`4.1.2`), duplicate IDs, landmark/heading structure |
| 7 | **Manual Accessibility** | Human keyboard-only & screen-reader walkthroughs (`NVDA`, `VoiceOver`) | Manual QA checklist (`WP-FE-03`) | Logical `2.4.3` focus order, `2.4.11` focus-not-obscured, `3.3.3` helpful error suggestions, RTL arrow reversal |
| 8 | **Contract Tests** | OpenAPI 3.1 schema generation + `openapi-typescript` regeneration drift check | ASP.NET Core `AddOpenApi()` + `openapi-typescript` + `git diff` | Secret-free/SQL-free OpenAPI build, `ProblemDetails` extensions (`code`, `traceId`), zero schema drift |
| 9 | **Build Validation** | Clean lockfile install, strict TypeScript check, ESLint boundary rules, Vite production bundle | `npm ci`, `tsc --noEmit`, ESLint, `vite build` | Reproducible dependencies, zero TS/lint errors, valid `wwwroot/` production assets |

---

## 3. Playwright Best Practices & Test Isolation

Per official Playwright guidance (`REF-B-17`), RetailFlow's future Product Host E2E suite `MUST` follow strict isolation and reliability rules (distinct from the existing `experiments/` PoC):

1. **User-Facing Locators:**
   - `MUST` locate elements by accessible role, label, placeholder, or text (`getByRole`, `getByLabel`, `getByText`) rather than brittle CSS selectors or XPath.
   - Use `data-testid` only where accessible role/name is genuinely ambiguous.
2. **Web-First Assertions:**
   - `MUST` use auto-retrying web-first assertions (`await expect(locator).toBeVisible()`, `toHaveURL()`, `toHaveText()`) instead of manual `waitForTimeout()` sleeps.
3. **Isolated Browser Contexts:**
   - Every test `MUST` run in a fresh Playwright `BrowserContext` (clean cookies, `sessionStorage`, `localStorage`, and cache) so Store A sessions or CSRF cookies never leak into Store B tests.
4. **Auth Fixtures & Deterministic Setup:**
   - `SHOULD` encapsulate login/session setup in reusable Playwright fixtures (`storeCustomerAuth`, `merchantAuth`) backed by seeded deterministic test tenants and idempotent API/DB setup.
   - Security-boundary tests (login, logout, CSRF failure, Option A/B session transition) `MUST` test the real UI/API auth flow directly rather than bypassing it.
5. **Traces, Videos & Failure Artifacts:**
   - `SHOULD` configure `trace: 'on-first-retry'` (or `'retain-on-failure'`) and upload Playwright HTML reports/traces as CI artifacts on failure for fast root-cause diagnosis without logging secrets or session cookies.

---

## 4. Phased CI Gates (9 Stages)

This table is a target maturity model, not a status record. As of the current source archive, Foundation build/typecheck/lint/Vitest/build gates are implemented; API Integration and Auth/Security browser E2E are partially represented in Playwright but the Product Host E2E job remains conditional; Supply Chain npm audit/SBOM runs in `security-controls.yml` alongside GitHub CodeQL Default Setup (`security-supply-chain.yml` retired on `2026-12-27`). No gate is marked successful for this archive until an actual CI run is recorded.

| Phase | Gate Name | Enforceable Trigger | Blocking Checks |
|---|---|---|---|
| **1** | **Foundation** | Current `web/` app | **Implemented:** Node 24; `npm ci`; `npm run typecheck`; `npm run lint`; Vitest; `npm run build`. OpenAPI/type generation drift remains separately tracked. |
| **2** | **API Integration** | API-wired endpoints & transport layer | **Partial:** selected transport/component tests and SPA fallback tests exist; verify full live API contract and generated OpenAPI drift. |
| **3** | **Auth & Security** | Authenticated storefront/merchant routes | **Partial / conditional:** Playwright Product Host suite is behind `PLAYWRIGHT_E2E_ENABLED`; staging URL and secure test identities are required before it can become a blocking gate. |
| **4** | **Critical Journeys** | Storefront & merchant MVP flows (`WP-FE-02`/`03`) | Playwright E2E for catalog browse, cart, COD checkout idempotency (`ADR-005`), merchant order/product management |
| **5** | **Accessibility** | First UI components & pages (`WP-FE-03`) | Storybook `axe-core` + Playwright `axe` (`0` critical/serious violations) **plus** required manual keyboard/screen-reader/RTL sign-off (automation never claims WCAG conformance alone) |
| **6** | **Supply Chain** | `web/package-lock.json` exists | **Implemented in source:** `npm audit --audit-level=high`, web CycloneDX SBOM, CodeQL `javascript-typescript`, Gitleaks, dependency review. Workflow execution is pending verification on the exact archive commit. |
| **7** | **Visual Regression** | After design tokens & stable screens (`WP-FE-03`) | Playwright/Storybook visual diff across `en` (`ltr`) and `ar` (`rtl`) viewports |
| **8** | **Performance** | After stable pages & measured baseline (`WP-FE-04`) | Informational Vite bundle-size report first; enforce calibrated Lighthouse/bundle regression budgets **only after** a measured baseline exists (`REF-B-16`, `ADR-FE-006`) |
| **9** | **Production Release** | Release candidate / pre-deploy (`WP-FE-04`) | Full green CI + Security/ASVS verification (`REF-A-01`) + manual accessibility sign-off + release-readiness gate |

---

## 5. GitHub Actions Security Hardening

When adding frontend CI jobs to `.github/workflows/`, all new or updated jobs `MUST` comply with GitHub Actions security hardening (`REF-B-18`) and RetailFlow's existing supply-chain baseline:

- **Least-Privilege `permissions`:** Declare explicit minimal `permissions` at the workflow or job level (default `contents: read`; elevate `security-events: write` or `pull-requests: write` only on the specific job that requires it).
- **SHA-Pinned Actions:** Pin all third-party (and external) GitHub Actions to immutable full-length commit SHAs (e.g., `actions/checkout@<40-char-sha> # v4.x.y`), not mutable branch or major version tags.
- **Dependency Review & Lockfile Integrity:** Enforce `npm ci` (never `npm install`) in CI, cache using `package-lock.json` hash, and extend PR dependency review (`actions/dependency-review-action`) to `package-lock.json` to block known vulnerable or disallowed licenses.
- **Secret Hygiene & Untrusted Input:** Never expose production secrets or live DB credentials to OpenAPI generation or frontend build jobs; never interpolate untrusted PR titles, branch names, or commit messages directly into `run:` shell scripts.
- **Playwright Artifact Hygiene:** Ensure Playwright traces/screenshots uploaded on failure do not capture or persist sensitive production-like credentials.
