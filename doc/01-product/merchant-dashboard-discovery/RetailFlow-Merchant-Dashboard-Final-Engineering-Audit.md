# RetailFlow Merchant Dashboard — Final Engineering Audit & Release Sign-Off

**Date:** 2026-12-16  
**Branch:** `main`  
**HEAD:** `28d1a6743bd9fac1da158891a2dec5ad7b04cb5f`  
**Scope:** Consolidated validation and release-readiness sign-off across `WP-MD-00` through `WP-INV-01` (local workspace only; no remote GitHub operations performed).  
**Release Verdict:** **READY WITH DOCUMENTED LIMITATIONS**

---

## 1. Executive Summary

All planned Merchant Dashboard Work Packages (`WP-MD-00`, `WP-MD-09`, `WP-MD-10`, `WP-MD-11`, `WP-MD-12`, `WP-MD-13`, `WP-FIN-01`, `WP-RET-01`, `WP-INV-01`) are implemented and verified across backend unit tests, SQL Server integration/security tests, EF Core migrations, ESLint, Vitest, Vite production bundling, and the full **98-test Production-like Playwright E2E Release Gate**.

Two documented limitations prevent an unconditional release sign-off:
1. **Out-of-scope frontend `tsc -b` errors:** `npm run typecheck` (`tsc -b`) reports 5 TypeScript errors in out-of-scope storefront/header files (`src/app/hooks/useHeaderCommerceSummary.ts`, `src/features/storefront/pages/StoreCommercePages.tsx`, `src/features/storefront/state/saved-products.tsx`). Zero `tsc -b` errors were reported in `src/features/merchant/**`.
2. **Pending governance & manual checks:** Owner Decisions `DEC-008` through `DEC-014` remain `PENDING OWNER APPROVAL`, and manual screen-reader verification (NVDA / Windows Narrator) remains pending human execution.

---

## 2. Work Package Implementation & Verification Matrix

| Work Package | Scope | Key Backend / DB Artifacts | Key Frontend Artifacts | Verification Status |
|---|---|---|---|---|
| `WP-MD-00` | Baseline, CI & 9-Route E2E Release Gate | Production host + `RetailFlow.E2E.Seeder` | `web/e2e/merchant-operations.spec.ts` | **PASS** (90/90 matrix + 3 runtime/CSP/axe tests) |
| `WP-MD-09` | Workspace UX, Accessibility & Responsive Foundation | — | `MerchantPageHeader.tsx`, drawer, filter chips, `MerchantProductsSection.tsx` | **PASS** (Vitest + Playwright RTL/escape/empty-state + 768px overflow fix) |
| `WP-MD-10` | Advanced Orders Workbench (`ORD-014`, `ORD-015`, `ORD-016`, `ORD-017` sanitizer) | `MerchantEndpoints.cs`, `SavedOrderViews`, `AddMerchantSavedOrderViews` | `MerchantOrdersSection.tsx`, `MerchantSavedOrderViewsBar.tsx`, `MerchantOrderBatchPrintDialog.tsx` | **PASS** (`SavedOrderViewsSqlAndSecurityTests` 17/17, `MerchantSavedOrderViewsBar.test.tsx` 4/4, Playwright ORD-014/015/016) |
| `WP-MD-11` | Persistent Notification Center | `MerchantNotificationOutboxMessage`, `MerchantNotification`, `MerchantNotificationOutboxWriter`, `MerchantNotificationOutboxProcessor`, `MerchantNotificationOutboxBackgroundService`, `MerchantNotificationInboxService`, 4 `/notifications*` routes, `AddMerchantNotifications` | `useMerchantNotifications`, `MerchantNotificationBell`, `MerchantNotificationsSection` | **PASS** (`MerchantNotificationsSqlAndSecurityTests` 3/3, `MerchantNotificationCenter.test.tsx` 3/3, Playwright bell + inbox) |
| `WP-MD-12` | Operational Reports Center | `MerchantReportsContracts.cs`, `MerchantReportsService.cs`, 3 `/reports/sales|orders|inventory` routes | `MerchantReportsSection.tsx` | **PASS** (`ReportsAndCatalogProductivityTests`, `MerchantReportsAndCatalogProductivity.test.tsx`, Playwright Reports tabs) |
| `WP-MD-13` | Catalog Productivity (Bulk State & Safe CSV Export) | `POST /products/bulk-state` (`If-Match` partial success), `POST /products/export` (`CsvExportSanitizer` + UTF-8 BOM) | `MerchantProductsSection.tsx` | **PASS** (`ReportsAndCatalogProductivityTests`, `CsvExportSanitizerTests`, Playwright bulk + CSV export) |
| `WP-FIN-01` | Financial Operations & COD Reconciliation | `CodCollectionLedgerEntry`, `CashReconciliationSession`, `FinancialOperationsService`, atomic ledger append in `OrderService.CollectCodPaymentAsync`, 7 `/finance/*` routes, `AddFinancialLedgerAndSessions` | `MerchantFinanceSection.tsx` | **PASS** (`FinancialOperationsSqlAndSecurityTests`, `MerchantFinRetInvSections.test.tsx`, Playwright Finance) |
| `WP-RET-01` | Customer Returns & Refunds | `CustomerReturn`, `CustomerReturnItem`, `CustomerReturnService`, 8 `/returns*` routes, `AddReturnsAndRefunds` | `MerchantReturnsSection.tsx` | **PASS** (`ReturnsAndStockCountSqlAndSecurityTests`, `MerchantFinRetInvSections.test.tsx`, Playwright Returns) |
| `WP-INV-01` | Stock Counting & Reconciliation | `StockCountSession`, `StockCountLine`, `StockCountService`, 5 `/stock-counts*` routes, `AddStockCountSessions` | `MerchantStockCountsSection.tsx` | **PASS** (`ReturnsAndStockCountSqlAndSecurityTests`, `MerchantFinRetInvSections.test.tsx`, Playwright Stock Counts) |

---

## 3. Cross-Package Integrity & Security Audit Summary

1. **Financial & COD Integrity (`WP-FIN-01`):**
   - `OrderService.CollectCodPaymentAsync` atomically appends to `CodCollectionLedgerEntries`; adjustments preserve original entries; reversals remain traceable; session closing is concurrency-safe; expected sales (`ConfirmedProductSales` excluding `DeliveryFee` for `Confirmed`/`Completed` orders) remain separated from actual collected cash.
2. **Returns & Refunds (`WP-RET-01`):**
   - Enforces over-return quantity guards, restocks inventory only for `Restockable` condition items, and writes idempotent `Reversal` entries to `CodCollectionLedgerEntries` via `RecordManualCodRefundAsync`.
3. **Stock Counting (`WP-INV-01`):**
   - Applies physical count variance relative to live `OnHand` while preserving `Reserved` quantities and logging `InventoryAdjustment` movements.
4. **API Error Handling Hardening (`MerchantEndpoints.cs`):**
   - `POST /finance/ledger/adjustments` and `/returns/{id}/approve|reject|receive|inspect` map `KeyNotFoundException` to HTTP `404` and `InvalidOperationException` to HTTP `400 ValidationProblem`.
5. **Database Migrations:**
   - All **40/40 EF Core migrations** (including the 5 new migrations: `20261216161717_AddMerchantSavedOrderViews`, `20261216164850_AddMerchantNotifications`, `20261216171139_AddFinancialLedgerAndSessions`, `20261216171419_AddReturnsAndRefunds`, `20261216171534_AddStockCountSessions`) applied cleanly against two disposable LocalDB databases, which were subsequently dropped cleanly.

---

## 4. Defects Discovered & Remediated During Final Gate

1. **UTF-8 Mojibake in E2E Spec (`web/e2e/merchant-operations.spec.ts`):**
   - **Defect:** 17 lines containing Arabic regexes/labels were double-encoded as CP1252/UTF-8 mojibake.
   - **Remediation:** Decoded all 17 lines back to clean UTF-8 without BOM (`0` remaining mojibake matches).
2. **Playwright Language Toggle & Heading Locator (`web/e2e/merchant-operations.spec.ts`):**
   - **Defect:** `ORD-015` and `WP-MD-11..WP-INV-01` blindly clicked `#btnLang` after `page.goto`, toggling already-English sessions back to Arabic; Notification Center check asserted a `heading` role where non-heading text was rendered.
   - **Remediation:** Added `ensureEnglish(page)` checking `html[dir] !== 'ltr'` before toggling and updated Notification Center verification to check URL `/merchant/notifications` and `Notification Center` text.
3. **Tablet (`768x1024`) Horizontal Overflow on `/merchant/products` (`MerchantPageHeader.tsx`, `MerchantProductsSection.tsx`):**
   - **Defect:** `products` overflowed horizontally by `82px` at `768x1024` (both `ar/rtl` and `en/ltr`) because `MerchantPageHeader.tsx` applied `sm:shrink-0` to the `actions` container, preventing the 4 action controls (`Select`, `Refresh`, `Export CSV`, `New Product`) from wrapping at `768px`.
   - **Remediation:** Replaced `sm:shrink-0` with `min-w-0 max-w-full` in `web/src/features/merchant/components/shared/MerchantPageHeader.tsx` and added `w-full min-w-0 overflow-x-auto` to the desktop table wrapper in `MerchantProductsSection.tsx`. Verified `0` horizontal overflow across all 90 matrix cases.

---

## 5. Verification Evidence Ledger

| Check | Command / Target | Result | Notes |
|---|---|---|---|
| .NET Release Build | `dotnet build RetailFlow.slnx --configuration Release` | **PASS** | `0 Warning(s)`, `0 Error(s)` |
| Domain Unit Tests | `RetailFlow.Domain.UnitTests` | **PASS** | `72/72` passed |
| SQL Integration & Security Tests | `RetailFlow.Api.IntegrationTests` (7 suites) | **PASS** | `45/45` passed |
| EF Core Migrations | All 40 migrations on disposable LocalDB | **PASS** | `40/40` applied cleanly (`MIGRATION_VERIFICATION_OK`) |
| ESLint | `cd web && npm run lint` | **PASS** | `0` errors, `0` warnings |
| Vitest Suite | `cd web && npm run test` | **PASS** | `61` test files / `254` tests passed |
| Vite Production Bundle | `cd web && npx vite build` | **PASS** | Built cleanly in `2.17s` |
| TypeScript (`tsc -b`) | `cd web && npm run typecheck` | **FAIL (Out-of-Scope)** | `5` errors in storefront/header files (`useHeaderCommerceSummary.ts`, `StoreCommercePages.tsx`, `saved-products.tsx`); `0` errors in `src/features/merchant/**` |
| Playwright E2E Release Gate | `e2e/merchant-operations.spec.ts` (`--workers=1`) against ephemeral Production Product Host (TLS SQL Server 2022 + Redis 8 + CSP nonce + MFA) | **PASS** | **98/98 passed** (`3.4m`): 3 runtime/CSP/axe tests, 5 WP functional tests (`WP-MD-09`, `ORD-014`, `ORD-016`, `ORD-015`, `WP-MD-11..WP-INV-01`), and 90/90 9-route x 2-locale x 5-viewport matrix cases |

---

## 6. Pending Governance & Manual Sign-Off Items

1. **Owner Decisions (`DEC-008` through `DEC-014`):** Remain `PENDING OWNER APPROVAL` and must not be marked approved without explicit Product Owner authorization.
2. **Storefront `tsc -b` Errors:** Resolve the 5 TypeScript errors in `useHeaderCommerceSummary.ts`, `StoreCommercePages.tsx`, and `saved-products.tsx` before CI full-repo `npm run build` / `npm run typecheck` gates.
3. **Manual Accessibility Audit:** Execute manual NVDA / Windows Narrator screen-reader walkthroughs across Merchant Dashboard workflows.

---

## 7. Addendum (2026-12-17) — Data Integrity, Analytics Accuracy & Functional Completeness Audit

See [Merchant-Dashboard-Data-Integrity-and-Functional-Audit.md](./Merchant-Dashboard-Data-Integrity-and-Functional-Audit.md) for the full 14-route lineage, disconnected-endpoint register, and `DEF-01`..`DEF-10` remediations (`MerchantAnimatedCounter` stagger fix, `useMerchantOverviewData` `settledContextKey` isolation, `ExportProductsCsvAsync` 50-row cap fix, `MerchantReportsService` archived-product alignment, `OnlineOnly` pickup guard, Returns/Stock Counts/Brands/Notifications/Orders/Customers/Inventory Movements fixes).  
Post-remediation sandbox checks: `npm --prefix web run typecheck` (`0` errors), `npm --prefix web run lint` (`0` errors), and `RetailFlow.Domain.UnitTests` (`72/72` passed). Full SQL integration, Vitest, Vite build, and Playwright E2E require execution outside the Windows sandbox.
