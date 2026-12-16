# WP-MD-00 — Baseline, CI & 9-Route E2E Release Gate

- **Work Package:** `WP-MD-00` (`P0`, Tier 3)
- **Branch:** `feature/brevo-transactional-email-provider`
- **HEAD Commit SHA (Initial / Final Observed):** `f75752523488496a7fd0dc004f5e0b04049e3967` / `8868e0b6a74275c77d7ba1280c570cbcb74ef8e9`
- **Date:** `2026-12-16`
- **Verdict:** **`PASS (Local Release Gate Verified)`** *(Frontend `typecheck` + `lint`, Vitest `55/55` (`227/227`), Vite build, `Domain.UnitTests` `72/72`, `Category=LiveRedis` `7/7` against TLS-trusted SQL Server + Redis, and all `93/93` tests in `web/e2e/merchant-operations.spec.ts` (`90/90` 9-route × 2-locale × 5-viewport matrix + `3/3` runtime/CSP/tenant-mismatch/a11y tests) passed locally against `Production` Product Host over HTTPS; manual screen-reader verification `WP08-004` remains human-only)*

---

## 1. Newly Implemented Changes vs. Preserved Local Work
- **Newly Implemented (`web/e2e/merchant-operations.spec.ts`):** Refactored the 9-route loop into **90 independently registered, independently rerunnable Playwright tests** (`route=<section> | locale=<ar|en> | dir=<rtl|ltr> | viewport=<w>x<h>`) with `ensureMerchantSession`, localized `<h1>` assertions, `html[dir]`, zero horizontal overflow, Axe-Core (`wcag2a/aa`, `wcag21a/aa`, `wcag22aa`), `Tab`/`Shift+Tab` keyboard reachability, `reducedMotion: 'reduce'`, and console/page/CSP monitors.
- **WCAG AA Contrast Fix (`web/src/styles/features/merchant-workspace.css`):** Scoped `.text-destructive` inside `.rf-merchant-shell`, `.rf-merchant-portal`, and merchant dialogs to `color: var(--merchant-danger)` (`#e16c6c`) after the live `products | en | ltr | 1440x900` Axe check caught `2.82:1` contrast on the `Archive` ghost button against `#212a26`, while preserving `--destructive` for solid buttons.
- **Preserved Existing User & Discovery Work:** Commits `2c6c873`, `e93a9f6`, `7d751bd`, and `8868e0b` on `feature/brevo-transactional-email-provider`, plus the three canonical discovery documents in `doc/01-product/merchant-dashboard-discovery/` (`Merchant-Dashboard-Product-Scope-and-Requirements-Baseline.md`, `Merchant-Dashboard-Feature-Status-Matrix.md`, `Merchant-Dashboard-Owner-Decisions.md`).

## 2. Historical `customer-and-a11y.spec.ts:173` Root Cause
- Verified via `git show a31435c -- web/e2e/customer-and-a11y.spec.ts`: the historical timeout was caused by a **test expectation mismatch** (`line 197` waited only for `PUT /cart/items`, while add-to-cart sends `POST /cart/items/add`). Commit `a31435c` fixed it to match `(POST /cart/items/add || PUT /cart/items)`.

## 3. Local Validation & Environment Evidence
- `npm run typecheck` (`tsc -b`) + `npm run lint` (`eslint .`): **PASS** (exit `0`)
- `npm run test` (`vitest run`): **PASS** — `55` files, `227` tests passed, `0` failed, `0` skipped
- `npm run build` (`tsc -b && vite build`): **PASS** (exit `0`, `2.30s`)
- `npx playwright test --list` (with non-secret placeholders): **PASS** — **`109` tests in `5` files** (`90` independent matrix cases + `19` existing tests)
- `dotnet build RetailFlow.slnx --configuration Release --no-restore`: **PASS** (`0` warnings, `0` errors)
- `dotnet test tests/RetailFlow.Domain.UnitTests/RetailFlow.Domain.UnitTests.csproj --configuration Release --no-build`: **PASS** (`72/72`)
- `dotnet test ... --filter "FullyQualifiedName~MerchantOverviewCalculationTests"`: **PASS** (`5/5`)
- `dotnet run --project tests/RetailFlow.E2E.Seeder/RetailFlow.E2E.Seeder.csproj --configuration Release -- --self-test`: **PASS** (`7/7`)
- `dotnet test ...` Merchant SQL integration (`MerchantOverviewSqlIntegrationTests`, `MerchantFiltersSqlIntegrationTests`, `MerchantCustomersSqlIntegrationTests`, `MerchantInventoryMovementsSqlIntegrationTests`) on `(localdb)\MSSQLLocalDB`: **PASS** (`8/8`)
- `dotnet test tests/RetailFlow.Api.IntegrationTests/RetailFlow.Api.IntegrationTests.csproj --configuration Release --no-build --filter "Category=LiveRedis"` against `retailflow-redis` (`127.0.0.1:6379`) + ephemeral TLS-trusted SQL Server 2022 (`Encrypt=True;TrustServerCertificate=False`): **PASS** — **`7/7` passed** (`0` failed, `0` skipped, `20s`).
- **Live 90-Case E2E Matrix (`Production` Product Host over HTTPS, ephemeral TLS-trusted SQL Server + `retailflow-redis`):** **PASS** — **`90/90` passed** (`1.6m`, `--workers=1`, all 9 routes × 2 locales (`ar` RTL / `en` LTR) × 5 viewports (`1440×900`, `1024×768`, `768×1024`, `390×844`, `360×800`)).
- **Remaining `merchant-operations.spec.ts` Runtime/CSP/Tenant-Mismatch/A11y Tests:** **PASS** — **`3/3` passed** (`47.7s`, `--workers=1`; CSP nonce, Radix Dialog/Select, tenant-mismatch recovery banner, Storefront/Store Auth/Platform Console Axe checks).
- **Ephemeral Test Infrastructure Cleanup:** Removed temporary SQL Server container `retailflow-wp-md-00-sql`, temporary TLS certificate directory, and temporary cookie cache; left `retailflow-redis` untouched.

## 4. `WP-MD-08` Boundary & CI Verification
- `.github/workflows/ci.yml` (`push` on `main` & `feature/**`, `pull_request` on `main`) and `security-supply-chain.yml` verified accurate with no changes needed.
- `WP08-001` (Orders search privacy), `WP08-002` (9-route E2E, expanded here to 90 independent tests), `WP08-003` (Inventory Option A), `WP08-004` (manual screen-reader check remains human-only), and `WP08-006` (traceability) preserved intact.
