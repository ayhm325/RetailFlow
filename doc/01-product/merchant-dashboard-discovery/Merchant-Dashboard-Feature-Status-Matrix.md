# RetailFlow — Merchant Dashboard Feature Status Matrix

**Document type:** Feature Register & Status Classification Matrix  
**Date:** 16 December 2026  
**Repository:** `ayhm325/RetailFlow`  
**Branch / Local & Remote HEAD:** `feature/merchant-dashboard-completeness` @ `134f81509ea62e3eed70efbf1ae9d1324ac17703`  
**Companion canonical documents:**
- [Merchant-Dashboard-Product-Scope-and-Requirements-Baseline.md](./Merchant-Dashboard-Product-Scope-and-Requirements-Baseline.md)
- [Merchant-Dashboard-Owner-Decisions.md](./Merchant-Dashboard-Owner-Decisions.md)

---

## 1. Classification Taxonomy

Every feature is classified on four independent axes:
1. **Current Implementation Status:** `IMPLEMENTED — SOURCE VERIFIED` | `IMPLEMENTED — RUNTIME VERIFIED` | `PARTIALLY IMPLEMENTED` | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `LOCAL ONLY — NOT IN PUBLISHED COMMIT` | `UNVERIFIED`
2. **Product Requirement Class:** `MVP CORE` | `P1 — OPERATIONAL MATURITY` | `P2 — BUSINESS GROWTH` | `P3 — SCALE / ENTERPRISE` | `CONDITIONAL` | `DEFERRED / OUT OF SCOPE`
3. **Implementation Surface:** `FRONTEND` | `BACKEND` | `FULL STACK` | `INFRASTRUCTURE` | `EXTERNAL PROVIDER`
4. **Remaining Dependency:** `NONE — IMPLEMENTED` | `FRONTEND GAP` | `BACKEND/API GAP` | `DOMAIN/BUSINESS DECISION` | `DATABASE/MIGRATION REQUIRED` | `EXTERNAL PROVIDER/INFRASTRUCTURE` | `UNVERIFIED`

---

## 2. Feature Count Summary

| Domain | Prefix | Total IDs | MVP Core | P1 | P2 | P3 | Conditional / Deferred |
|---|---|---:|---:|---:|---:|---:|---:|
| Application Shell & Navigation | `SHL` | 12 | 8 | 0 | 0 | 0 | 4 |
| Overview / Command Center | `OVR` | 14 | 10 | 3 | 0 | 0 | 1 |
| Sales & Orders | `ORD` | 19 | 12 | 5 | 1 | 0 | 1 |
| Catalog (Products, Variants, Categories, Brands, Media) | `CAT` | 14 | 9 | 3 | 2 | 0 | 0 |
| Inventory (Approved Option A MVP) | `INV` | 9 | 6 | 0 | 1 | 1 | 1 |
| Customers (Registered Directory) | `CUS` | 8 | 4 | 0 | 3 | 0 | 1 |
| Fulfillment & Delivery Zones | `FUL` | 9 | 4 | 0 | 2 | 1 | 2 |
| Finance & COD Operations | `FIN` | 7 | 3 | 2 | 0 | 0 | 2 |
| Failed-Delivery Disposition & Customer Returns | `RET` | 5 | 1 | 0 | 4 | 0 | 0 |
| Analytics & Reports | `RPT` | 8 | 0 | 4 | 2 | 0 | 2 |
| Marketing & Promotions | `MKT` | 4 | 0 | 0 | 3 | 0 | 1 |
| Notifications & Operational Tasks | `NOT` | 4 | 1 | 3 | 0 | 0 | 0 |
| Activity & Audit History | `AUD` | 3 | 1 | 2 | 0 | 0 | 0 |
| Storefront & Store Settings | `SET` | 8 | 5 | 1 | 1 | 0 | 1 |
| Team, Roles & Security | `SEC` | 8 | 5 | 0 | 2 | 1 | 0 |
| **Total** | — | **132** | **69** | **23** | **21** | **3** | **16** |

---

## 3. Master Feature Status Register

### 3.1 Application Shell & Navigation (`SHL`)

| Feature ID | Name | Implementation Status | Requirement Class | Implementation Surface | Remaining Dependency | Primary Evidence | Target WP |
|---|---|---|---|---|---|---|---|
| `SHL-001` | MerchantOwner Role Gate | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantDashboardPage.tsx`, `MerchantEndpoints.cs` | `WP-MD-00` |
| `SHL-002` | Mandatory Merchant TOTP MFA Gate | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantDashboardPage.tsx`, `MerchantMfaFlow.test.tsx`, `MerchantMfaEndToEndTests.cs` | `WP-MD-00` |
| `SHL-003` | Unauthenticated & 403 Forbidden States | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantDashboardPage.tsx`, `MerchantDashboardPage.test.tsx`, `AuthorizationAndTenantIsolationTests.cs` | `WP-MD-00` |
| `SHL-004` | Store-Scoped Shell & Tenant Isolation | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `router.tsx`, `StoreResolutionEndpointFilter`, `TenantClaimMatchEndpointFilter` | `WP-MD-00` |
| `SHL-005` | Grouped 9-Route Sidebar & Mobile Drawer | `IMPLEMENTED — RUNTIME VERIFIED` | `MVP CORE` | `FRONTEND` | `NONE — IMPLEMENTED` | `MerchantSidebar.tsx` (`dir={dir}` on portaled drawer + scrollable drawer), `MerchantSidebar.test.tsx`, `merchant-operations.spec.ts` (mobile drawer RTL/Escape/focus/navigation) | `WP-MD-09` |
| `SHL-006` | Breadcrumbs & Unknown-Route Empty State | `IMPLEMENTED — RUNTIME VERIFIED` | `MVP CORE` | `FRONTEND` | `NONE — IMPLEMENTED` | `MerchantDashboardPage.tsx` (`resolveMerchantSection`, responsive breadcrumb), `MerchantDashboardPage.test.tsx`, `merchant-operations.spec.ts` | `WP-MD-09` |
| `SHL-007` | Arabic RTL / English LTR Directionality | `IMPLEMENTED — RUNTIME VERIFIED` | `MVP CORE` | `FRONTEND` | `NONE — IMPLEMENTED` | `Direction.Provider` in `MerchantDashboardPage.tsx`, `MerchantSidebar.tsx`, 90-case E2E matrix (`ar` RTL / `en` LTR) in `merchant-operations.spec.ts` | `WP-MD-09` / `WP-MD-00` |
| `SHL-008` | Responsive Shell (Desktop / Tablet / Mobile) | `IMPLEMENTED — RUNTIME VERIFIED` | `MVP CORE` | `FRONTEND` | `NONE — IMPLEMENTED` | `MerchantSidebar.css`, `use-compact-viewport.ts`, 5-viewport E2E matrix (`1440×900`, `1024×768`, `768×1024`, `390×844`, `360×800`) in `merchant-operations.spec.ts` | `WP-MD-09` / `WP-MD-00` |
| `SHL-009` | Global Cross-Entity Merchant Search | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `CONDITIONAL` | `FULL STACK` | `BACKEND/API GAP` | Absent in `MerchantEndpoints.cs` | Future WP |
| `SHL-010` | Multi-Store Switcher | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `CONDITIONAL` | `FULL STACK` | `DOMAIN/BUSINESS DECISION` | Single-slug session model (`DEC-017`) | Future WP |
| `SHL-011` | Merchant Account Profile Menu | `PARTIALLY IMPLEMENTED` | `DEFERRED / OUT OF SCOPE` | `FULL STACK` | `DOMAIN/BUSINESS DECISION` | Sign-out & store identity exist; no standalone profile preferences | Future WP |
| `SHL-012` | External Integrations & Header Navigation | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `DEFERRED / OUT OF SCOPE` | `EXTERNAL PROVIDER` | `DOMAIN/BUSINESS DECISION` | Absent in `MerchantEndpoints.cs` (`DEC-023`) | Future WP |

### 3.2 Overview / Command Center (`OVR`)

| Feature ID | Name | Implementation Status | Requirement Class | Implementation Surface | Remaining Dependency | Primary Evidence | Target WP |
|---|---|---|---|---|---|---|---|
| `OVR-001` | Store Context & Readiness Header | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantOverviewSection.tsx`, `PublicStoreIdentityDto` | `WP-MD-00` |
| `OVR-002` | Period Presets (`today`, `yesterday`, `7d`, `30d`, `90d`) & Custom Range | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantOverviewSection.tsx`, `MerchantOverviewService.cs`, `MerchantOverviewSqlIntegrationTests.cs` | `WP-MD-00` |
| `OVR-003` | Previous-Period Comparison & Baseline Guard | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantSalesKpisDto` (`Has*Baseline`), `MerchantOverviewSection.tsx` | `WP-MD-00` |
| `OVR-004` | Confirmed Product Sales KPI | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantOverviewService.cs`, `MerchantOverviewSection.tsx`, `MerchantOverviewTests.cs` | `WP-MD-00` |
| `OVR-005` | Confirmed Orders & Units in Confirmed Orders KPIs | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantSalesKpisDto`, `MerchantOverviewSection.tsx` | `WP-MD-00` |
| `OVR-006` | Average Order Value (AOV) KPI with Zero-Denominator Guard | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantOverviewSection.tsx` (`—` when `confirmedOrders === 0`), `MerchantOverviewSection.test.tsx` | `WP-MD-00` |
| `OVR-007` | Sales & Orders Trend Chart + Accessible Data Table | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantSalesAreaChart.tsx`, `DailySalesPointDto` | `WP-MD-00` |
| `OVR-008` | 3-Dimensional Order Pipeline (Commercial / Fulfillment / Payment) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantOrderPipelineCard.tsx`, `MerchantOrderPipelineDto` | `WP-MD-00` |
| `OVR-009` | Action Center Operational Queue | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantActionCenterCard.tsx`, `MerchantActionCenterItemDto`, `MerchantOverviewSection.test.tsx` | `WP-MD-00` |
| `OVR-010` | Aggregate Inventory Snapshot & Recent Physical Movements | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantInventoryAndMovementsCards.tsx`, `MerchantInventorySnapshotDto` | `WP-MD-00` |
| `OVR-011` | Top Performing Products (By Units / By Value) | `IMPLEMENTED — SOURCE VERIFIED` | `P1 — OPERATIONAL MATURITY` | `FULL STACK` | `NONE — IMPLEMENTED` | `TopSellingProductDto`, `MerchantOverviewSection.tsx` | `WP-MD-00` |
| `OVR-012` | Recent Orders Quick Access | `IMPLEMENTED — SOURCE VERIFIED` | `P1 — OPERATIONAL MATURITY` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantOverviewSection.tsx`, `MerchantOverviewSection.test.tsx` | `WP-MD-00` |
| `OVR-013` | Overview Error-State Truthfulness (`—` instead of `0` on failure) | `IMPLEMENTED — SOURCE VERIFIED` | `P1 — OPERATIONAL MATURITY` | `FRONTEND` | `NONE — IMPLEMENTED` | `MerchantOverviewSection.tsx`, `MerchantOverviewSection.test.tsx` (`134f815`) | `WP-MD-00` |
| `OVR-014` | Accounting `Net Sales` (After Refunds & Discounts) | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `CONDITIONAL` | `FULL STACK` | `DOMAIN/BUSINESS DECISION` | Requires `DEC-010`, `WP-FIN-01`, `WP-RET-01` | `WP-FIN-01` |

### 3.3 Sales & Orders (`ORD`)

| Feature ID | Name | Implementation Status | Requirement Class | Implementation Surface | Remaining Dependency | Primary Evidence | Target WP |
|---|---|---|---|---|---|---|---|
| `ORD-001` | Paginated Orders List (`pageSize=20`, `MaxPageSize=50`) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantOrdersSection.tsx`, `OrderService.cs`, `MerchantFiltersSqlIntegrationTests.cs` | `WP-MD-00` |
| `ORD-002` | Phone-Capable Free-Text Search (`POST /orders/search`) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `merchant.api.ts`, `MerchantEndpoints.cs`, `MerchantFiltersSqlIntegrationTests.cs` | `WP-MD-00` |
| `ORD-003` | Transient Search Privacy & Legacy `?q=` `replaceState` Sanitization | `IMPLEMENTED — RUNTIME VERIFIED` | `MVP CORE` | `FRONTEND` | `NONE — IMPLEMENTED` | `merchant-filters.ts` (`replaceState` + `#hash` preservation), `MerchantOrdersSection.tsx` (mount & `popstate` `?q=` sanitization), `MerchantOrdersSection.test.tsx`, `merchant-operations.spec.ts` | `WP-MD-10` |
| `ORD-004` | Multi-Dimension Status Filters (Order / Fulfillment / Mode / Payment / Disposition) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantOrdersSection.tsx`, `merchant-filters.ts`, `MerchantFiltersSqlIntegrationTests.cs` | `WP-MD-00` |
| `ORD-005` | Store-Timezone Order Created Date Range Filter | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `localDateRangeToUtcParams`, `MerchantOrdersSection.tsx`, `merchant-filters.test.tsx` | `WP-MD-00` |
| `ORD-006` | Active Filter Chips & Clear All | `IMPLEMENTED — RUNTIME VERIFIED` | `MVP CORE` | `FRONTEND` | `NONE — IMPLEMENTED` | `MerchantActiveFilterChips.tsx`, `MerchantOrdersSection.tsx`, `merchant-filters.ts` (Orders `q` URL PII privacy fix), `merchant-filters.test.tsx`, `merchant-operations.spec.ts` | `WP-MD-09` |
| `ORD-007` | Order Details Dialog & Authoritative Totals | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantOrderDetailDialog.tsx`, `MerchantOrderDetailDialog.test.tsx`, `MerchantOrderDetailsAndHistorySqlIntegrationTests.cs` | `WP-MD-00` |
| `ORD-008` | Persisted Order Status/History Timeline | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `GET /orders/{id}/history`, `MerchantOrderDetailDialog.tsx`, `MerchantOrderDetailDialog.test.tsx` | `WP-MD-00` |
| `ORD-009` | Confirm / Reject Pending Order (`If-Match`) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantOrderActions.tsx`, `MerchantOrderMutationDialogs.tsx`, `CartAndOrderValidationTests.cs` | `WP-MD-00` |
| `ORD-010` | Fulfillment Progression (Preparing / Out for Delivery / Ready for Pickup / Delivered / Picked Up) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `POST /orders/{id}/fulfillment`, `merchant-order-rules.ts`, `merchant-order-rules.test.ts` | `WP-MD-00` |
| `ORD-011` | Failed-Delivery Marking, Destination Correction, Idempotent Retry & Cancel | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantOrderRecoveryPanel.tsx`, `MerchantOrderRecoveryPanel.test.tsx`, `FailedDeliveryApiAndServiceTests.cs` | `WP-MD-00` |
| `ORD-012` | Failed-Delivery Per-Item Inventory Disposition | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `POST /inventory-disposition/resolve`, `MerchantOrderRecoveryPanel.tsx`, `FailedDeliveryApiAndServiceTests.cs` | `WP-MD-00` |
| `ORD-013` | Printable Packing Slip | `IMPLEMENTED — SOURCE VERIFIED` | `P1 — OPERATIONAL MATURITY` | `FRONTEND` | `NONE — IMPLEMENTED` | `MerchantOrderPackingSlip.tsx`, `MerchantOrderDetailDialog.test.tsx` | `WP-MD-00` |
| `ORD-014` | Server-Side Deterministic Order Sorting | `IMPLEMENTED — RUNTIME VERIFIED` | `P1 — OPERATIONAL MATURITY` | `FULL STACK` | `NONE — IMPLEMENTED` | `OrderContracts.cs`, `OrderService.cs`, `MerchantEndpoints.cs`, `MerchantOrdersSection.tsx`; `UNIT TESTED`, `SQL INTEGRATION TESTED` (`MerchantFiltersSqlIntegrationTests.cs`), `RUNTIME VERIFIED` (Playwright 6 fields + asc/desc + 400 validation) | `WP-MD-10` |
| `ORD-015` | Store-Scoped Saved Order Views | `IMPLEMENTED — SOURCE & INTEGRATION TESTED` | `P1 — OPERATIONAL MATURITY` | `FULL STACK` | `OWNER APPROVAL PENDING (DEC-011)` | `MerchantSavedOrderView.cs`, `AddMerchantSavedOrderViews`, `MerchantSavedOrderViewService.cs`, `MerchantEndpoints.cs`, `MerchantSavedOrderViewsBar.tsx`; `UNIT TESTED` (`SavedOrderViewsSqlAndSecurityTests` + `MerchantSavedOrderViewsBar.test.tsx`), `SQL & API SECURITY TESTED` (17/17 pass); Playwright E2E test written in `merchant-operations.spec.ts` (live E2E run skipped per user) | `WP-MD-10` |
| `ORD-016` | Non-Mutating Bulk Order Selection (Export / Batch Print) | `PARTIALLY IMPLEMENTED` | `P1 — OPERATIONAL MATURITY` | `FULL STACK` | `DOMAIN/BUSINESS DECISION` | Multi-order selection, indeterminate state, filter/store invalidation, stale-order sync & `MerchantOrderBatchPrintDialog` `UNIT TESTED` + `RUNTIME VERIFIED` (Playwright desktop/mobile + non-mutation); selected-order CSV export `BLOCKED BY OWNER DECISION` (`DEC-012`) | `WP-MD-10` |
| `ORD-017` | Safe Orders CSV Export | `PARTIALLY IMPLEMENTED` | `P1 — OPERATIONAL MATURITY` | `FULL STACK` | `BACKEND/API GAP` | `CsvExportSanitizer.cs` + `CsvExportSanitizerTests.cs` (`UNIT TESTED` `16/16` OWASP formula-injection/full-width Unicode/`FormatNumericCell`/UTF-8 BOM); export endpoint, approved fields & max size/sync-vs-async policy `BLOCKED BY OWNER DECISION` (`DEC-010`/`DEC-012`) | `WP-MD-10` / `WP-MD-12` |
| `ORD-018` | State-Changing Bulk Order Mutations (Per-Order Outcome) | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `P2 — BUSINESS GROWTH` | `FULL STACK` | `BACKEND/API GAP` | Requires `DEC-012` Option B & per-order concurrency/idempotency | `WP-MD-10` |
| `ORD-019` | Merchant-Customer Order Messaging | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `DEFERRED / OUT OF SCOPE` | `FULL STACK` | `DOMAIN/BUSINESS DECISION` | No messaging domain/channel | Future WP |

### 3.4 Catalog — Products, Variants, Categories, Brands & Media (`CAT`)

| Feature ID | Name | Implementation Status | Requirement Class | Implementation Surface | Remaining Dependency | Primary Evidence | Target WP |
|---|---|---|---|---|---|---|---|
| `CAT-001` | Paginated Product Catalog & Filters (Status, Availability, Category, Brand, Reservations, Query) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantProductsSection.tsx`, `merchant-filters.test.tsx`, `MerchantFiltersSqlIntegrationTests.cs` | `WP-MD-00` |
| `CAT-002` | Product Create & Edit (Pricing, Compare-At, Specs, Warranty, Featured) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantProductFormDialog.tsx`, `merchant-product-form.utils.test.ts`, `MerchantCatalogAndZonesSqlIntegrationTests.cs` | `WP-MD-00` |
| `CAT-003` | Product Publication Lifecycle (Publish / Move to Draft / Archive with `If-Match`) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantProductActions.tsx`, `MerchantProductInventoryAndArchiveDialogs.tsx`, `MerchantCatalogConcurrencyTests.cs` | `WP-MD-00` |
| `CAT-004` | Product Options, Variants & Unique SKU Matrix | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantProductVariantsDialog.tsx`, `MerchantProductVariantsDialog.test.tsx`, `MerchantProductVariantsSqlIntegrationTests.cs` | `WP-MD-00` |
| `CAT-005` | Product Media URL Management (Add / Remove / Order / Alt) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `ProductMediaDialog.tsx`, `MerchantSettingsAndMedia.test.tsx` | `WP-MD-00` |
| `CAT-006` | Category Hierarchy CRUD & Usage-Guarded Delete | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantCategoriesSection.tsx`, `MerchantCatalogAndZones.test.tsx` | `WP-MD-00` |
| `CAT-007` | Brand Directory CRUD & Usage-Guarded Delete | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantBrandsSection.tsx`, `MerchantCatalogAndZones.test.tsx` | `WP-MD-00` |
| `CAT-008` | Product-Level Stock Display (`OnHand`, `Reserved`, `Available`) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantProductsSection.tsx`, `MerchantProductDto` | `WP-MD-00` |
| `CAT-009` | Dedicated `MerchantProductsSection` Component Test Suite | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FRONTEND` | `NONE — IMPLEMENTED` | Standalone `MerchantProductsSection.test.tsx` (`3/3` integration tests: loading/error/retry/empty, 6 filters + clear, CRUD/publish/draft/archive/inventory/media/variants + 412 conflict) | `WP-MD-09` |
| `CAT-010` | Direct Binary Image File Upload & Storage | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `P1 — OPERATIONAL MATURITY` | `EXTERNAL PROVIDER` | `EXTERNAL PROVIDER/INFRASTRUCTURE` | URL-only today (`DEC-006`, `DEC-013`) | `WP-MD-13` |
| `CAT-011` | Bulk Catalog State Operations (Publish / Draft / Archive) | `IMPLEMENTED — SOURCE & INTEGRATION TESTED` | `P1 — OPERATIONAL MATURITY` | `FULL STACK` | `NONE — IMPLEMENTED` | `POST /products/bulk-state`, `MerchantCatalogService.BulkUpdateProductStateAsync` (per-item `If-Match` & partial success), `MerchantProductsSection.tsx`, `ReportsAndCatalogProductivityTests`, `MerchantReportsAndCatalogProductivity.test.tsx` | `WP-MD-13` |
| `CAT-012` | Product CSV Import (Dry-Run Preview, Variant-Safe, Idempotent) & CSV Export | `PARTIALLY IMPLEMENTED` | `P1 — OPERATIONAL MATURITY` | `FULL STACK` | `BACKEND/API GAP` | Safe filtered CSV export (`POST /products/export`, `CsvExportSanitizer`, UTF-8 BOM, 1000-row cap) implemented & tested; CSV Import remains deferred | `WP-MD-13` |
| `CAT-013` | Product SEO Metadata Editor | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `P2 — BUSINESS GROWTH` | `FULL STACK` | `DOMAIN/BUSINESS DECISION` | Not in `MerchantProductDto` | Future WP |
| `CAT-014` | Bulk Category / Brand Operations | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `P2 — BUSINESS GROWTH` | `FULL STACK` | `BACKEND/API GAP` | Single-item endpoints only | Future WP |

### 3.5 Inventory (`INV` — Option A Approved MVP)

| Feature ID | Name | Implementation Status | Requirement Class | Implementation Surface | Remaining Dependency | Primary Evidence | Target WP |
|---|---|---|---|---|---|---|---|
| `INV-001` | Product-Level Manual Stock Adjustment (`PUT /products/{id}/inventory`, `If-Match`) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantProductInventoryAndArchiveDialogs.tsx`, `InventoryAdjustmentTests.cs` | `WP-MD-00` |
| `INV-002` | Variant-Level Manual Stock Adjustment (`PUT /products/{id}/variants/{variantId}/inventory`) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantProductVariantsDialog.tsx`, `MerchantProductVariantsSqlIntegrationTests.cs` | `WP-MD-00` |
| `INV-003` | Reservation Invariant Enforcement (`OnHand >= Reserved`, 409 Conflict UX) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `InventoryItem.cs`, `RetailFlowExceptionHandler.cs`, `InventoryAdjustmentTests.cs` | `WP-MD-00` |
| `INV-004` | Store Low-Stock Threshold Policy (`GET/PUT /inventory-policy`) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantSettingsSection.tsx`, `MerchantEndpoints.cs`, `MerchantStoreSettingsSqlIntegrationTests.cs` | `WP-MD-00` |
| `INV-005` | Inventory Movement Ledger (`GET /inventory/movements`) with Filters & Detail Dialog | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantInventoryMovementsSection.tsx`, `MerchantInventoryMovementsSection.test.tsx`, `MerchantInventoryMovementsSqlIntegrationTests.cs` | `WP-MD-00` |
| `INV-006` | Physical Stock (`OnHand`) vs Reservation (`Reserved`) Distinction | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantInventoryMovementsSection.tsx`, `MerchantInventoryAndMovementsCards.tsx` | `WP-MD-00` |
| `INV-007` | Physical Stock Counting & Variance Reconciliation Sessions | `IMPLEMENTED — SOURCE & INTEGRATION TESTED` | `P2 — BUSINESS GROWTH` | `FULL STACK` | `NONE — IMPLEMENTED` | `StockCountSession.cs`, `AddStockCountSessions`, `StockCountService.cs` (concurrency-safe live `OnHand` delta + `InventoryAdjustments` + `If-Match`), `MerchantStockCountsSection.tsx`, `ReturnsAndStockCountSqlAndSecurityTests` | `WP-INV-01` |
| `INV-008` | Multi-Location Warehouses, Transfers, Suppliers & Purchase Orders | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `P3 — SCALE / ENTERPRISE` | `FULL STACK` | `DATABASE/MIGRATION REQUIRED` | Single-location stock model (`WP-SCALE-01`) | `WP-SCALE-01` |
| `INV-009` | Dedicated Stock-Level Inventory List / Workspace | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `DEFERRED / OUT OF SCOPE` | `FULL STACK` | `DOMAIN/BUSINESS DECISION` | Excluded & deferred by `DEC-001` (`WP08-003` Option A) & `DEC-020` (separate from `WP-INV-01`) | Conditional `WP-INV-02` (`DEC-020`) |

### 3.6 Customers (`CUS`)

| Feature ID | Name | Implementation Status | Requirement Class | Implementation Surface | Remaining Dependency | Primary Evidence | Target WP |
|---|---|---|---|---|---|---|---|
| `CUS-001` | Read-Only Registered Customer Directory (`GET /customers`) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantCustomersSection.tsx`, `MerchantCustomersSection.test.tsx`, `MerchantCustomersSqlIntegrationTests.cs` | `WP-MD-00` |
| `CUS-002` | Transient PII Customer Search (`POST /customers/search`) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantCustomersSection.tsx`, `MerchantCustomersSection.test.tsx` (never in URL) | `WP-MD-00` |
| `CUS-003` | Registered Customer Profile & Activity Summary | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `GET /customers/{id}`, `MerchantCustomersSection.tsx`, `MerchantCustomersSqlIntegrationTests.cs` | `WP-MD-00` |
| `CUS-004` | Paginated Customer Order History & Order Detail Access | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `GET /customers/{id}/orders`, `MerchantCustomersSection.tsx` | `WP-MD-00` |
| `CUS-005` | Store-Scoped Customer Internal Notes & Tags | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `P2 — BUSINESS GROWTH` | `FULL STACK` | `DATABASE/MIGRATION REQUIRED` | No notes/tags entity/API | `WP-CUS-01` |
| `CUS-006` | Explainable Customer Segments (Repeat / First-Time / Inactive / High-Value) | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `P2 — BUSINESS GROWTH` | `BACKEND` | `BACKEND/API GAP` | No segment engine/API | `WP-CUS-01` |
| `CUS-007` | Permission-Scoped Customer CSV Export | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `P2 — BUSINESS GROWTH` | `FULL STACK` | `BACKEND/API GAP` | No export API/audit | `WP-CUS-01` |
| `CUS-008` | Guest Shopper Profiles & Marketing Consent | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `CONDITIONAL` | `FULL STACK` | `DOMAIN/BUSINESS DECISION` | Requires `DEC-019` | Future WP |

### 3.7 Fulfillment & Delivery (`FUL`)

| Feature ID | Name | Implementation Status | Requirement Class | Implementation Surface | Remaining Dependency | Primary Evidence | Target WP |
|---|---|---|---|---|---|---|---|
| `FUL-001` | Flat-Fee Delivery Zones List & Search/Status Filters | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantDeliveryZonesSection.tsx`, `MerchantCatalogAndZones.test.tsx` | `WP-MD-00` |
| `FUL-002` | Delivery Zone Create / Edit / Enable / Disable (`If-Match`) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantDeliveryZonesSection.tsx`, `MerchantEndpoints.cs`, `MerchantCatalogAndZonesSqlIntegrationTests.cs` | `WP-MD-00` |
| `FUL-003` | Usage-Guarded Delivery Zone Delete (`orderCount > 0`) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantDeliveryZonesSection.tsx`, `MerchantCatalogAndZones.test.tsx` | `WP-MD-00` |
| `FUL-004` | Store Delivery & Pickup Availability Toggles | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `PUT /fulfillment-options`, `MerchantSettingsSection.tsx` | `WP-MD-00` |
| `FUL-005` | Structured City/District Coverage Rules | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `P2 — BUSINESS GROWTH` | `FULL STACK` | `DATABASE/MIGRATION REQUIRED` | Requires `DEC-016` | `WP-DEL-01` |
| `FUL-006` | Minimum Order Value & Free-Delivery Threshold | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `P2 — BUSINESS GROWTH` | `FULL STACK` | `DOMAIN/BUSINESS DECISION` | Requires `DEC-016` & checkout parity | `WP-DEL-01` |
| `FUL-007` | Carrier / Driver Assignment & Live Tracking | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `P3 — SCALE / ENTERPRISE` | `EXTERNAL PROVIDER` | `EXTERNAL PROVIDER/INFRASTRUCTURE` | No carrier adapter (`WP-DEL-02`) | `WP-DEL-02` |
| `FUL-008` | Polygon / GIS Map Delivery Areas | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `DEFERRED / OUT OF SCOPE` | `FULL STACK` | `DOMAIN/BUSINESS DECISION` | Deferred until real GIS need (`DEC-016`) | Future WP |
| `FUL-009` | Delivery ETA / Time Windows | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `CONDITIONAL` | `FULL STACK` | `DOMAIN/BUSINESS DECISION` | Absent in flat-fee `DeliveryZone` contract (`DEC-021`) | `WP-DEL-01` |

### 3.8 Finance & COD Operations (`FIN`)

| Feature ID | Name | Implementation Status | Requirement Class | Implementation Surface | Remaining Dependency | Primary Evidence | Target WP |
|---|---|---|---|---|---|---|---|
| `FIN-001` | Independent `PaymentStatus` (`Pending`, `Collected`, `Voided`) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `OrderDto`, `MerchantStatusBadge.tsx` | `WP-MD-00` |
| `FIN-002` | Record COD Collection (`POST /orders/{id}/collect-payment`) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantOrderActions.tsx`, `OrderService.cs` | `WP-MD-00` |
| `FIN-003` | Operational COD Snapshot (Unpaid Exposure, Awaiting COD, Collected) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantOverviewSection.tsx`, `MerchantCodOperationalSnapshotDto`, `MerchantOverviewService.BuildOrderSnapshots` (3 distinct metrics: Unpaid Exposure, Awaiting Collection subset, Collected) | `WP-MD-00` |
| `FIN-004` | Immutable COD Collection Ledger & Correction Entries | `IMPLEMENTED — SOURCE & INTEGRATION TESTED` | `P1 — OPERATIONAL MATURITY` | `FULL STACK` | `OWNER APPROVAL PENDING (DEC-009)` | `CodCollectionLedgerEntry.cs`, `AddFinancialLedgerAndSessions`, `OrderService.CollectCodPaymentAsync` (atomic append), `FinancialOperationsService.cs`, `MerchantFinanceSection.tsx`, `FinancialOperationsSqlAndSecurityTests` | `WP-FIN-01` |
| `FIN-005` | Cash Session / Day-Close Reconciliation | `IMPLEMENTED — SOURCE & INTEGRATION TESTED` | `P1 — OPERATIONAL MATURITY` | `FULL STACK` | `OWNER APPROVAL PENDING (DEC-009)` | `CashReconciliationSession.cs`, `FinancialOperationsService` (expected vs counted, mandatory variance reason, `If-Match`), `MerchantFinanceSection.tsx`, `FinancialOperationsSqlAndSecurityTests` | `WP-FIN-01` |
| `FIN-006` | Online Payment Gateway & Provider Settlement | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `DEFERRED / OUT OF SCOPE` | `EXTERNAL PROVIDER` | `EXTERNAL PROVIDER/INFRASTRUCTURE` | Excluded by `DEC-002` (`ADR-007`) | Future WP |
| `FIN-007` | Tax / VAT Calculation & Statutory Invoicing | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `CONDITIONAL` | `FULL STACK` | `DOMAIN/BUSINESS DECISION` | Requires `DEC-018` | Future WP |

### 3.9 Failed-Delivery Disposition & Customer Returns (`RET`)

| Feature ID | Name | Implementation Status | Requirement Class | Implementation Surface | Remaining Dependency | Primary Evidence | Target WP |
|---|---|---|---|---|---|---|---|
| `RET-001` | Failed-Delivery Inventory Disposition (Operational Recovery, not Customer Return) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantOrderRecoveryPanel.tsx`, `MerchantEndpoints.cs` (`POST /inventory-disposition/resolve`), `FailedDeliveryApiAndServiceTests.cs` | `WP-MD-00` |
| `RET-002` | Customer Return Request & Approval Lifecycle | `IMPLEMENTED — SOURCE & INTEGRATION TESTED` | `P2 — BUSINESS GROWTH` | `FULL STACK` | `OWNER APPROVAL PENDING (DEC-008)` | `CustomerReturn.cs`, `AddReturnsAndRefunds`, `CustomerReturnService` (over-return guard + `If-Match`), `MerchantReturnsSection.tsx`, `ReturnsAndStockCountSqlAndSecurityTests` | `WP-RET-01` |
| `RET-003` | Physical Return Receipt, Inspection & Condition-Based Restock | `IMPLEMENTED — SOURCE & INTEGRATION TESTED` | `P2 — BUSINESS GROWTH` | `FULL STACK` | `OWNER APPROVAL PENDING (DEC-008)` | `CustomerReturnService.InspectAsync` (only `Restockable` increments `OnHand` + logs `InventoryAdjustment`), `MerchantReturnsSection.tsx`, `ReturnsAndStockCountSqlAndSecurityTests` | `WP-RET-01` |
| `RET-004` | Return-Specific Refund Records & Manual COD Refund Evidence | `IMPLEMENTED — SOURCE & INTEGRATION TESTED` | `P2 — BUSINESS GROWTH` | `FULL STACK` | `OWNER APPROVAL PENDING (DEC-008)` | `CustomerReturnService.RecordManualCodRefundAsync` (idempotent manual COD refund + `CodCollectionLedgerEntry` `Reversal`; online refund blocked per `DEC-002`), `ReturnsAndStockCountSqlAndSecurityTests` | `WP-RET-01` |
| `RET-005` | Order Exchange / Replacement Workflow | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `P2 — BUSINESS GROWTH` | `FULL STACK` | `DATABASE/MIGRATION REQUIRED` | Requires `DEC-008` | `WP-RET-01` |

### 3.10 Analytics & Reports (`RPT`)

| Feature ID | Name | Implementation Status | Requirement Class | Implementation Surface | Remaining Dependency | Primary Evidence | Target WP |
|---|---|---|---|---|---|---|---|
| `RPT-001` | Operational Sales Report by Period, Category & Product | `IMPLEMENTED — SOURCE & INTEGRATION TESTED` | `P1 — OPERATIONAL MATURITY` | `FULL STACK` | `OWNER APPROVAL PENDING (DEC-010 FOR NET SALES)` | `MerchantReportsService.GetSalesReportAsync`, `GET /reports/sales`, `MerchantReportsSection.tsx` (`Confirmed Product Sales` excluding delivery fees; `Net Sales` deferred pending `DEC-010`) | `WP-MD-12 (Phase 1)` |
| `RPT-002` | Orders Report by Commercial / Fulfillment / Payment State | `IMPLEMENTED — SOURCE & INTEGRATION TESTED` | `P1 — OPERATIONAL MATURITY` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantReportsService.GetOrdersReportAsync`, `GET /reports/orders`, `MerchantReportsSection.tsx` (separates `COD Collected` vs `Confirmed Unpaid COD Exposure`) | `WP-MD-12 (Phase 1)` |
| `RPT-003` | Inventory Availability & Movement Summary Report | `IMPLEMENTED — SOURCE & INTEGRATION TESTED` | `P1 — OPERATIONAL MATURITY` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantReportsService.GetInventoryReportAsync`, `GET /reports/inventory`, `MerchantReportsSection.tsx` (variant-aware snapshot + `InventoryAdjustments` summary) | `WP-MD-12 (Phase 1)` |
| `RPT-004` | Secure CSV Export & Async Background Export Jobs | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `P1 — OPERATIONAL MATURITY` | `FULL STACK` | `BACKEND/API GAP` | No export job/download route (independent of `WP-FIN-01`) | `WP-MD-12 (Phase 1)` |
| `RPT-005` | COD Collection & Reconciliation Report (Presentation Surface) | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `P2 — BUSINESS GROWTH` | `FULL STACK` | `BACKEND/API GAP` | Separate reporting surface consuming `WP-FIN-01` data via `WP-MD-12` reporting framework (`DEC-009`, `DEC-010`) | `WP-MD-12 (Phase 2, post-WP-FIN-01)` |
| `RPT-006` | Customer Acquisition & Activity Report | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `P2 — BUSINESS GROWTH` | `FULL STACK` | `BACKEND/API GAP` | Optional `P2` scope in Phase 1 after `P1` reports (`RPT-001..004`); requires PII aggregation/privacy & authorization DoR (independent of `WP-FIN-01`) | `WP-MD-12 (Phase 1 — Optional P2)` |
| `RPT-007` | Profit & Cost-of-Goods Margin Analytics | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `CONDITIONAL` | `FULL STACK` | `DOMAIN/BUSINESS DECISION` | No COGS/cost model | Future WP |
| `RPT-008` | Server-Generated PDF Export (Operational/Business Reports only; not Tax Invoices) | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `CONDITIONAL` | `FULL STACK` | `DOMAIN/BUSINESS DECISION` | Unapproved future scope (`DEC-022`); distinct from statutory tax/VAT invoicing (`FIN-007`, `DEC-018`) | Future WP (`DEC-022`) |

### 3.11 Marketing & Promotions (`MKT`)

| Feature ID | Name | Implementation Status | Requirement Class | Implementation Surface | Remaining Dependency | Primary Evidence | Target WP |
|---|---|---|---|---|---|---|---|
| `MKT-001` | Discount Codes & Fixed/Percentage Rules | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `P2 — BUSINESS GROWTH` | `FULL STACK` | `DATABASE/MIGRATION REQUIRED` | Requires `DEC-015` | `WP-MKT-01` |
| `MKT-002` | Product / Category / Brand Eligibility & Usage Limits | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `P2 — BUSINESS GROWTH` | `FULL STACK` | `DATABASE/MIGRATION REQUIRED` | Requires `DEC-015` | `WP-MKT-01` |
| `MKT-003` | Free-Delivery Promotions | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `P2 — BUSINESS GROWTH` | `FULL STACK` | `DOMAIN/BUSINESS DECISION` | Requires `DEC-015` & `DEC-016` | `WP-MKT-01` |
| `MKT-004` | Loyalty Points, Gift Cards & Campaign Attribution | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `DEFERRED / OUT OF SCOPE` | `FULL STACK` | `DOMAIN/BUSINESS DECISION` | No validated requirement | Future WP |

### 3.12 Notifications & Operational Tasks (`NOT`)

| Feature ID | Name | Implementation Status | Requirement Class | Implementation Surface | Remaining Dependency | Primary Evidence | Target WP |
|---|---|---|---|---|---|---|---|
| `NOT-001` | Overview Action Center Queue | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantActionCenterCard.tsx`, `MerchantOverviewService.cs` | `WP-MD-00` |
| `NOT-002` | Persistent Store-Scoped Notification Inbox & Unread Count | `IMPLEMENTED — SOURCE & INTEGRATION TESTED` | `P1 — OPERATIONAL MATURITY` | `FULL STACK` | `OWNER APPROVAL PENDING (DEC-014)` | `MerchantNotification`, `AddMerchantNotifications`, `MerchantNotificationInboxService`, `MerchantEndpoints` (`/notifications*`), `MerchantNotificationBell`, `MerchantNotificationsSection`, `MerchantNotificationsSqlAndSecurityTests` (3/3), `MerchantNotificationCenter.test.tsx` (3/3); Playwright E2E deferred to consolidated validation | `WP-MD-11` |
| `NOT-003` | Transactional Event Outbox & Deduplicated Dispatch | `IMPLEMENTED — SOURCE & INTEGRATION TESTED` | `P1 — OPERATIONAL MATURITY` | `BACKEND` | `OWNER APPROVAL PENDING (DEC-014)` | `MerchantNotificationOutboxMessage`, `MerchantNotificationOutboxWriter` (`CheckoutService`, `OrderService`), `MerchantNotificationOutboxProcessor` (`sp_getapplock`, lease/retry/DLQ, unique inbox deduplication), `MerchantNotificationsSqlAndSecurityTests` | `WP-MD-11` |
| `NOT-004` | Notification Preferences & Real-Time Transport | `PARTIALLY IMPLEMENTED` | `P1 — OPERATIONAL MATURITY` | `FULL STACK` | `OWNER APPROVAL PENDING (DEC-014)` | Visibility-aware polling fallback (`useMerchantNotifications` 30s + auth-loss stop + dedupe) implemented; SignalR transport & notification channel preferences deferred pending `DEC-014` ratification | `WP-MD-11` |

### 3.13 Activity & Audit History (`AUD`)

| Feature ID | Name | Implementation Status | Requirement Class | Implementation Surface | Remaining Dependency | Primary Evidence | Target WP |
|---|---|---|---|---|---|---|---|
| `AUD-001` | Structured Backend Merchant Audit Logging (`RetailFlow.Audit.Merchant`) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `BACKEND` | `NONE — IMPLEMENTED` | `MerchantEndpoints.cs`, `MerchantAuditLoggingTests.cs` | `WP-MD-00` |
| `AUD-002` | Durable Store-Scoped Merchant Activity Ledger | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `P1 — OPERATIONAL MATURITY` | `BACKEND` | `DATABASE/MIGRATION REQUIRED` | Logs exist, no durable queryable entity | `WP-OPS-01` |
| `AUD-003` | Merchant-Facing Activity History Viewer & Filters | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `P1 — OPERATIONAL MATURITY` | `FULL STACK` | `BACKEND/API GAP` | No UI/API route | `WP-OPS-01` |

### 3.14 Storefront & Store Settings (`SET`)

| Feature ID | Name | Implementation Status | Requirement Class | Implementation Surface | Remaining Dependency | Primary Evidence | Target WP |
|---|---|---|---|---|---|---|---|
| `SET-001` | Store Settings Read (`GET /settings`, ETag) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `MerchantSettingsSection.tsx`, `MerchantSettingsAndMedia.test.tsx`, `MerchantStoreSettingsSqlIntegrationTests.cs` | `WP-MD-00` |
| `SET-002` | Store Branding (Name, Logo URL, Contact Email/Phone) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `PUT /branding`, `MerchantSettingsSection.tsx` | `WP-MD-00` |
| `SET-003` | Public & Internal Fulfillment Addresses | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `PUT /addresses`, `MerchantSettingsSection.tsx` | `WP-MD-00` |
| `SET-004` | Product Badge Policy (New Days, Min Discount %) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `PUT /badge-policy`, `MerchantSettingsSection.tsx` | `WP-MD-00` |
| `SET-005` | Store Setup Readiness Checklist | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FRONTEND` | `NONE — IMPLEMENTED` | `MerchantSettingsSection.tsx`, `MerchantSettingsAndMedia.test.tsx` | `WP-MD-00` |
| `SET-006` | Live Storefront Link | `IMPLEMENTED — SOURCE VERIFIED` | `P1 — OPERATIONAL MATURITY` | `FRONTEND` | `NONE — IMPLEMENTED` | `MerchantDashboardPage.tsx` (public storefront link, not draft preview) | `WP-MD-00` |
| `SET-007` | Storefront Navigation / Menu & SEO Editor | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `P2 — BUSINESS GROWTH` | `FULL STACK` | `BACKEND/API GAP` | Not in `MerchantStoreSettingsDto` | Future WP |
| `SET-008` | Full Storefront Theme / Page Builder | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `DEFERRED / OUT OF SCOPE` | `FULL STACK` | `DOMAIN/BUSINESS DECISION` | Template-based storefront today | Future WP |

### 3.15 Team, Roles & Security (`SEC`)

| Feature ID | Name | Implementation Status | Requirement Class | Implementation Surface | Remaining Dependency | Primary Evidence | Target WP |
|---|---|---|---|---|---|---|---|
| `SEC-001` | Backend `MerchantOwner` Authorization Policy | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `BACKEND` | `NONE — IMPLEMENTED` | `MerchantEndpoints.cs`, `AuthorizationAndTenantIsolationTests.cs` | `WP-MD-00` |
| `SEC-002` | Store Resolution & Tenant Claim Match Filters | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `BACKEND` | `NONE — IMPLEMENTED` | `StoreResolutionEndpointFilter`, `TenantClaimMatchEndpointFilter`, `AuthorizationAndTenantIsolationTests.cs` | `WP-MD-00` |
| `SEC-003` | Same-Origin CSRF (`X-CSRF: 1` + `Origin`) & `no-store` Caching | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `apiRequest` (`web/src/api/client.ts`), `ProductHostExtensions.cs`, `EndToEndCommerceAuthIntegrationTests.cs` | `WP-MD-00` |
| `SEC-004` | Mandatory TOTP MFA Enforcement for `MerchantOwner` | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `PlatformSecurityOptions`, `MerchantMfaFlow.test.tsx`, `MerchantMfaEndToEndTests.cs` | `WP-MD-00` |
| `SEC-005` | Optimistic Concurrency (`If-Match` / `RowVersion`) on Mutations | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | `FULL STACK` | `NONE — IMPLEMENTED` | `IfMatchHeaderParser`, `MerchantEndpoints.cs`, `MerchantCatalogConcurrencyTests.cs` | `WP-MD-00` |
| `SEC-006` | Merchant Staff Invitations, MFA & Revocation | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `P2 — BUSINESS GROWTH` | `FULL STACK` | `DATABASE/MIGRATION REQUIRED` | Requires `DEC-017` | `WP-SEC-01` |
| `SEC-007` | Granular Store RBAC Role/Permission Matrix | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `P2 — BUSINESS GROWTH` | `FULL STACK` | `BACKEND/API GAP` | Requires `DEC-017` | `WP-SEC-01` |
| `SEC-008` | Staff Session Viewer & Sensitive-Action Approvals | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `P3 — SCALE / ENTERPRISE` | `FULL STACK` | `BACKEND/API GAP` | Requires `DEC-017` | Future WP |
