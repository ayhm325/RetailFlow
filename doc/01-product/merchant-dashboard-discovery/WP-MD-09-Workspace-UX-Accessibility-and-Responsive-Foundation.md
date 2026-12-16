# WP-MD-09 — Workspace UX, Accessibility & Responsive Foundation

- **Work Package:** `WP-MD-09` (`P1`, Dependency: `WP-MD-00`, Scope: `MVP CORE`, Surface: `FRONTEND`)
- **Branch:** `feature/brevo-transactional-email-provider`
- **Starting / Current `HEAD`:** `8868e0b6a74275c77d7ba1280c570cbcb74ef8e9`
- **Date:** `2026-12-16`
- **Verdict:** **`IMPLEMENTED & LOCALLY VERIFIED`** *(All automated frontend quality gates, `56/56` Vitest files / `233/233` tests, `1.82s` Vite build, and `91/91` live Playwright E2E tests passed; manual human screen-reader check `WP08-004` remains `NOT PERFORMED`)*

---

## 1. Initial Git State & Preserved Work
- **Initial `git status --short`:**
  - `M web/src/styles/features/merchant-workspace.css` (`+6` lines from `WP-MD-00` `.text-destructive` WCAG AA fix)
  - `?? doc/01-product/merchant-dashboard-discovery/Merchant-Dashboard-Feature-Status-Matrix.md`
  - `?? doc/01-product/merchant-dashboard-discovery/Merchant-Dashboard-Owner-Decisions.md`
  - `?? doc/01-product/merchant-dashboard-discovery/Merchant-Dashboard-Product-Scope-and-Requirements-Baseline.md`
  - `?? doc/01-product/merchant-dashboard-discovery/WP-MD-00-Baseline-CI-and-9-Route-Release-Gate.md`
- **Preserved:** All existing `WP-MD-00` work, `merchant-workspace.css`, the 90-case Playwright matrix, and the three canonical discovery documents. No commits, pushes, branch switches, or backend/API/DB changes were made.

---

## 2. Files Modified & Added
### Modified
1. `web/src/features/merchant/components/navigation/MerchantSidebar.tsx` — Read `Direction.useDirection()` and pass `dir={dir}` to portaled `Dialog.Content` so `[dir="rtl"]` styling and directional layout propagate inside mobile drawer portals.
2. `web/src/features/merchant/components/navigation/MerchantSidebar.css` — Added `max-height: 100%; overflow-y: auto;` on `.rf-drawer-content .rf-sidebar` to prevent vertical clipping on short mobile viewports.
3. `web/src/features/merchant/pages/MerchantDashboardPage.tsx` — Added `min-w-0 max-w-full` and `min-w-0 break-words` on the breadcrumb `<nav>` and store link to prevent horizontal overflow from long store names on `360px` viewports.
4. `web/src/features/merchant/components/merchant-filters.ts` — Fixed `ORD-006` / `WP08-001` privacy defect: removed `q` from `serializeOrdersSearchParams` and `parseOrdersSearchParams` URL parsing so transient order search queries (which may contain customer PII) are never written to or restored from `window.location.search`.
5. `web/src/features/merchant/components/navigation/MerchantSidebar.test.tsx` — Added RTL `Direction.Provider` propagation, close-button focus restoration, and grouped section label assertions.
6. `web/src/features/merchant/pages/MerchantDashboardPage.test.tsx` — Added Arabic RTL & English LTR breadcrumb hierarchy, `aria-current="location"`, parent link navigation, normalized section (`'  CATEGORIES  '`), and empty-section (`'   '`) not-found tests.
7. `web/src/features/merchant/components/merchant-filters.test.tsx` — Added `ORD-006` test covering all 7 order filter chips (`q`, `orderStatus`, `fulfillmentStatus`, `fulfillmentMode`, `paymentStatus`, `hasPendingDisposition`, `dateRange`), individual chip removal without PII in URL, page reset, and `Clear all`.
8. `web/e2e/merchant-operations.spec.ts` — Appended `WP-MD-09 Workspace UX, Mobile Drawer, Unknown-Route & Filter Chips` E2E test (preserving all 90 matrix tests intact).
9. `doc/01-product/merchant-dashboard-discovery/Merchant-Dashboard-Feature-Status-Matrix.md` — Updated `SHL-005..008`, `ORD-006`, and `CAT-009` statuses and evidence.

### Added
1. `web/src/features/merchant/components/MerchantProductsSection.test.tsx` — Standalone `CAT-009` component integration suite (`3` comprehensive tests).
2. `doc/01-product/merchant-dashboard-discovery/WP-MD-09-Workspace-UX-Accessibility-and-Responsive-Foundation.md` — This report.

---

## 3. Feature-by-Feature Implementation Status & Root-Cause Fixes
| Feature ID | Feature | Prior Status | Updated Status | Root Causes & Evidence |
|---|---|---|---|---|
| `SHL-005` | Grouped 9-Route Sidebar & Mobile Drawer | `IMPLEMENTED — SOURCE VERIFIED` | `IMPLEMENTED — RUNTIME VERIFIED` | Portaled `Dialog.Content` lacked `dir={dir}` and `.rf-drawer-content .rf-sidebar` lacked `overflow-y: auto`. Fixed in `MerchantSidebar.tsx`/`.css`; verified in `MerchantSidebar.test.tsx` (`5/5`) and live E2E at `390×844` (RTL drawer open, `Escape` focus restore, navigation). |
| `SHL-006` | Breadcrumbs & Unknown-Route Empty State | `IMPLEMENTED — SOURCE VERIFIED` | `IMPLEMENTED — RUNTIME VERIFIED` | Added `min-w-0 max-w-full` / `break-words` for long store names on `360px`. Verified in `MerchantDashboardPage.test.tsx` and live E2E (`/unknown-route-check` -> `Back to Overview`). |
| `SHL-007` | Arabic RTL / English LTR Directionality | `UNVERIFIED` | `IMPLEMENTED — RUNTIME VERIFIED` | Verified `Direction.Provider` propagation to sidebar portal (`dir="rtl"`), logical CSS properties, and `90/90` live Playwright matrix (`ar` RTL / `en` LTR). |
| `SHL-008` | Responsive Shell (Desktop / Tablet / Mobile) | `UNVERIFIED` | `IMPLEMENTED — RUNTIME VERIFIED` | Verified zero horizontal overflow and Axe `wcag2a/aa`, `wcag21a/aa`, `wcag22aa` compliance across `1440×900`, `1024×768`, `768×1024`, `390×844`, `360×800` (`90/90` live E2E). |
| `ORD-006` | Active Filter Chips & Clear All | `IMPLEMENTED — SOURCE VERIFIED` | `IMPLEMENTED — RUNTIME VERIFIED` | **Defect found & fixed:** `serializeOrdersSearchParams` was writing transient order `q` into `window.location.search`. Removed `q` URL serialization/parsing in `merchant-filters.ts`; verified all 7 chips + `Clear all` in `merchant-filters.test.tsx` (`5/5`) and live E2E. |
| `CAT-009` | Dedicated `MerchantProductsSection` Component Test Suite | `PARTIALLY IMPLEMENTED` | `IMPLEMENTED — SOURCE VERIFIED` | Created `MerchantProductsSection.test.tsx` (`3/3` passing): loading, initial 503 error + retry, populated table metrics (`OnHand`/`Reserved`/`Available`/price/status/category), empty state, 6 filters + clear, create/edit/publish/draft/archive, inventory/media/variants dialogs, and `412` conflict banner. |

---

## 4. Quality Gates & Live Verification Results
- `npm run typecheck` (`tsc -b`): **PASS** (exit `0`)
- `npm run lint` (`eslint .`): **PASS** (exit `0`)
- `npm run test` (`vitest run`): **PASS** — **`56` files passed, `233` tests passed** (`0` failed, `0` skipped)
- `npm run build` (`tsc -b && vite build`): **PASS** (exit `0`, `1.82s`)
- **Playwright Live E2E (`Production` Product Host over HTTPS `127.0.0.1:56072`, ephemeral TLS SQL Server 2022 + `retailflow-redis`):**
  - `npx playwright test e2e/merchant-operations.spec.ts --grep "Merchant Dashboard 9-Route|WP-MD-09 Workspace UX" --workers=1 --reporter=list`: **PASS** — **`91/91` passed** (`1.6m`: `1` `WP-MD-09` interaction test + `90` matrix tests)
  - Ephemeral SQL container (`retailflow-wp-md-09-sql`), temporary TLS directory, and cookie cache cleaned up in `finally`.

---

## 5. Manual Screen-Reader Checklist (`WP08-004` — **`NOT PERFORMED`**)
Automated Axe-Core (`wcag2a/aa`, `wcag21a/aa`, `wcag22aa`) cannot replace a human screen-reader audit. Before production release sign-off, perform the following with **NVDA** or **Windows Narrator** on Arabic RTL and English LTR:
1. [ ] **Mobile Drawer (`390×844`):** Verify `#mobileSidebarTrigger` announces expanded/collapsed state, drawer announces navigation landmark, `Escape` closes and returns focus to `#mobileSidebarTrigger`.
2. [ ] **Sidebar Landmarks & Active Route:** Verify `aria-current="page"` is announced on the active route and section labels read in logical RTL/LTR order.
3. [ ] **Breadcrumbs & Unknown Route:** Verify breadcrumb links and `aria-current="location"` announce clearly, and unknown-route `MerchantEmptyState` announces heading, description, and `Back to Overview` action.
4. [ ] **Active Filter Chips (`ORD-006`):** Verify `Active filters` region and per-chip `Remove filter <label>: <value>` buttons announce meaningful labels and focus moves cleanly on removal.
5. [ ] **Products Table & Dialogs (`CAT-009`):** Verify table headers associate with stock/price cells and Create/Edit/Inventory/Archive/Variants/Media dialogs trap and restore focus properly.

---

## 6. Acceptance Criteria Matrix
| ID | Requirement | Status |
|---|---|---|
| AC-01..AC-14, AC-16 | Sidebar, Drawer, Breadcrumbs, Unknown Routes, RTL/LTR, 5 Viewports, Overflow, `ORD-006`, `CAT-009`, States, A11y, Protected Boundaries, 90-Case E2E, Quality Gates, Matrix, Local-Only | **PASS** |
| AC-15 | Manual screen-reader status remains truthful | **PASS** (`NOT PERFORMED` — human gate documented) |
