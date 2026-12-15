# RetailFlow — Full Merchant Dashboard Audit & Recovery Plan (`WP-OV-11`)

- **Branch:** `feature/wp-qa-01g-and-storefront-updates`
- **HEAD Commit SHA:** `7bc42b3a96a8f4eaaf09a30e72cbd179cb35a20d`
- **Audit Date:** `2026-12-15`
- **Phase Type:** Read-Only Engineering Audit & Recovery Planning (`WP-OV-11`)
- **Governing Methodology:** RetailFlow Engineering Methodology v1.5 (evidence-based baseline inspection; no application code, schema, contract, or test modifications)

---

## 1. Executive Summary

The RetailFlow Merchant Dashboard currently provides **7 navigable pages** under `/s/{slug}/merchant/{section}` backed by **41 Minimal API endpoints** in `src/RetailFlow.Api/Merchant/MerchantEndpoints.cs` (all protected by `MerchantOwner` authorization, TOTP MFA enforcement, `StoreResolutionEndpointFilter`, `TenantClaimMatchEndpointFilter`, `SensitiveNoStoreCacheControl`, and same-origin CSRF).

Following `WP-OV-01` through `WP-OV-10.10`, the **Overview** command center, **Orders** (including failed-delivery recovery and COD collection), and **Inventory Ledger** atomicity have strong backend and SQL Server integration coverage (`25/25` SQL integration/migration tests + `71/71` Domain unit tests + `47/47` Merchant Vitest tests). However, the full-workspace audit identified **key functional gaps, orphaned backend capabilities, missing operational workflows, and a regression**:

1. **Historical Regression:** The **Registered Customers** KPI was removed from `MerchantOverviewSection.tsx` during the Overview redesign, leaving `GET /api/stores/{slug}/merchant/customers/count` orphaned with zero UI anywhere in the dashboard.
2. **Backend Capabilities Not Exposed in UI:**
   - `MerchantProductsSection.tsx` does not expose `brandId` or `hasReservations` filters even though `GET /merchant/products` and `merchant.api.ts` already support them.
   - `MerchantOrdersSection.tsx` does not expose `fromUtc` / `toUtc` date-range filtering even though `GET /merchant/orders`, `POST /merchant/orders/search`, and `merchant.api.ts` already support them.
   - `GET /merchant/categories/{categoryId}` and `GET /merchant/delivery-zones/{zoneId}` have no frontend callers.
3. **Store Settings Blind Spot & Missing Concurrency (`P1`):** `MerchantSettingsSection.tsx` initializes `fulfillmentAddress` to `''` because `PublicStoreIdentityDto` intentionally omits `FulfillmentAddress` (`GAP-017`) and no authenticated `GET /merchant/settings` endpoint exists. In addition, the 5 `PUT` settings endpoints lack `If-Match` / `StoreSettings.RowVersion` concurrency checks.
4. **Missing Core Merchant Workflows:** No **Customers** directory/profile page, no full **Inventory Movement History** view (beyond the 5-item Overview snippet), no **Order/Product Delete** or **Bulk Actions / CSV Export**, no **Category/Brand/Zone Delete**, no **Product Variants**, no **Order Packing Slip / Print** or **Order History timeline** in `MerchantOrderDetailDialog`, and no **Store Staff RBAC** (`AppRole` only supports `MerchantOwner`).
5. **Unresolved External Blockers (`WP-OV-10.10`):** `InventoryAdjustmentTests.Test4` (Production-host TLS on LocalDB) and live authenticated **Playwright E2E** across the 6 planned viewports remain `BLOCKED` due to environment constraints.

---

## 2. Repository Baseline

Verified via read-only Git commands at audit start:

- **Current Branch:** `feature/wp-qa-01g-and-storefront-updates`
- **HEAD SHA:** `7bc42b3a96a8f4eaaf09a30e72cbd179cb35a20d`
- **Staged Changes (`git diff --cached --stat`):** None (clean index)
- **Unstaged Working Tree:** 43 modified tracked files (`3,818` insertions, `1,408` deletions) + 11 untracked files/directories from `WP-OV-01`–`WP-OV-10.10` and `doc/01-product/merchant-dashboard-discovery/`.
- **Scope Rule Compliance:** Zero application source files, schemas, migrations, contracts, or tests were modified during `WP-OV-11`.

---

## 3. Complete Dashboard Architecture

- **SPA Router (`web/src/app/router.tsx:L94-L96`):** Matches `/s/{slug}/merchant` and `/s/{slug}/merchant/{section}` (defaults to `overview`).
- **Page Shell (`web/src/features/merchant/pages/MerchantDashboardPage.tsx:L33-L370`):**
  - Enforces client-side session/role/MFA gates (`mfa-enrollment-required`, `mfa-verification-required`, unauthenticated, non-`MerchantOwner` 403).
  - Normalizes `section` against `VALID_SECTIONS = {'overview', 'orders', 'products', 'categories', 'brands', 'zones', 'settings'}`; unknown sections silently fall back to `'overview'`.
  - Wraps content in Radix `Direction.Provider` (`rtl` / `ltr`) with `MerchantSidebar.tsx` (collapsible desktop rail + mobile drawer) and section-scoped rendering.
- **API Client (`web/src/api/endpoints/merchant.api.ts:L69-L465`):** Typed wrapper over `/api/stores/{slug}/merchant/*` using `apiRequest` (same-origin cookies + `X-CSRF: 1` + `If-Match` ETags where supported).
- **Backend Route Group (`src/RetailFlow.Api/Merchant/MerchantEndpoints.cs:L42-L47`):**
  - Group prefix: `/api/stores/{slug}/merchant`
  - `.RequireAuthorization("MerchantOwner")`
  - `.WithSensitiveNoStoreCacheControl()`
  - `.AddEndpointFilter<StoreResolutionEndpointFilter>()`
  - `.AddEndpointFilter<TenantClaimMatchEndpointFilter>()`

---

## 4. Matrix A — Complete Page Inventory

| Page | Route | Exists | Main Components | Backend Integration | Overall Status |
|---|---|---|---|---|---|
| **Overview** | `/s/{slug}/merchant/overview` | Yes | `MerchantOverviewSection`, `MerchantKpiCard`, `MerchantActionCenterCard`, `MerchantSalesAreaChart`, `MerchantOrderPipelineCard`, `MerchantInventoryAndMovementsCards` | `GET /overview/summary`, `GET /orders/{id}` | `PARTIALLY_VERIFIED` *(SQL + Vitest verified; Playwright E2E `BLOCKED`)* |
| **Orders** | `/s/{slug}/merchant/orders` | Yes | `MerchantOrdersSection`, `MerchantOrderActions`, `MerchantOrderDetailDialog`, `MerchantOrderMutationDialogs`, `MerchantOrderRecoveryPanel` | `GET /orders`, `POST /orders/search`, `GET /orders/{id}`, `POST confirm/reject/fulfillment/collect-payment/cancel`, `PUT/POST delivery/*`, `POST inventory-disposition/resolve` | `PARTIALLY_VERIFIED` *(missing date filter, URL sync, order history UI, print)* |
| **Products** | `/s/{slug}/merchant/products` | Yes | `MerchantProductsSection`, `MerchantProductActions`, `MerchantProductFormDialog`, `MerchantProductInventoryAndArchiveDialogs`, `ProductMediaDialog` | `GET/POST/PUT /products`, `POST publish/archive/move-to-draft`, `PUT /inventory`, `GET/POST/DELETE /images`, `GET /categories`, `GET/POST /brands` | `PARTIALLY_IMPLEMENTED` *(missing brand/reservation filters, variants, bulk ops, stock history)* |
| **Categories** | `/s/{slug}/merchant/categories` | Yes | `MerchantCategoriesSection` | `GET /categories`, `POST /categories`, `PUT /categories/{id}` | `PARTIALLY_IMPLEMENTED` *(flat table ignores parent hierarchy UI, no delete, no product counts)* |
| **Brands** | `/s/{slug}/merchant/brands` | Yes | `MerchantBrandsSection` | `GET /brands`, `POST /brands`, `PUT /brands/{id}` | `PARTIALLY_IMPLEMENTED` *(no delete, no file upload, no product counts)* |
| **Delivery Zones** | `/s/{slug}/merchant/zones` | Yes | `MerchantDeliveryZonesSection` | `GET /delivery-zones`, `POST /delivery-zones`, `PUT /delivery-zones/{id}` | `PARTIALLY_IMPLEMENTED` *(no delete, no geo/area rules, no search/pagination)* |
| **Store Settings** | `/s/{slug}/merchant/settings` | Yes | `MerchantSettingsSection` | `PUT /branding`, `PUT /addresses`, `PUT /fulfillment-options`, `PUT /badge-policy`, `GET/PUT /inventory-policy`, `GET /delivery-zones`, `GET /products` | `PARTIALLY_IMPLEMENTED` *(missing `GET /merchant/settings` -> blank `fulfillmentAddress`; no `If-Match`)* |

---

## 5. Individual Audit for Every Page

### Page A — Overview (`MerchantOverviewSection.tsx`, `useMerchantOverviewData.ts`)
- **Implemented:** 4 Sales KPIs (`ConfirmedProductSales`, `ConfirmedOrders`, `AverageOrderValue`, `UnitsInConfirmedOrders`) with period presets (`today`, `yesterday`, `last7`, `last30`, `last90`, `custom`) and `previous_period` / `none` comparison; `MerchantSalesAreaChart` (Sales vs Orders toggle, comparison series, keyboard nav, data-table alternative); `MerchantActionCenterCard` (7 operational queues sorted by severity + age); `MerchantOrderPipelineCard` (3 independent dimensions); `MerchantInventoryAndMovementsCards` (Inventory Snapshot + latest 5 physical stock movements); `CodOperationalSnapshot` (separated from Product Sales); Top Products (`units` / `value`); Recent Orders (direct `MerchantOrderDetailDialog` integration).
- **Evidence:** Confirmed by source (`MerchantOverviewService.cs`, `MerchantOverviewSection.tsx`), SQL Server integration (`MerchantOverviewSqlIntegrationTests` `5/5` pass), calculation unit tests (`5/5` pass), and Vitest (`MerchantOverviewSection.test.tsx` `3/3` pass).
- **Remaining Gaps:**
  1. `DelayedFulfillment` query in `MerchantOverviewService.cs:L454-L473` loads in-flight confirmed orders and applies 24h/48h SLA filtering in C#.
  2. `RecentStockMovements` uses correlated subqueries.
  3. `PendingInventoryDisposition` links to `/orders` unfiltered when both `Failed` and `Cancelled` orders have pending dispositions (no `hasPendingDisposition` query parameter exists on `GET /orders`).
  4. **WP-OV-10.10 Blockers:** `InventoryAdjustmentTests.Test4` (Production TLS on LocalDB) and live authenticated **Playwright E2E** remain `BLOCKED`.

### Page B — Orders (`MerchantOrdersSection.tsx`, `MerchantOrderDetailDialog.tsx`, `MerchantOrderRecoveryPanel.tsx`)
- **Implemented:** Server-side paginated listing (`pageSize = 20`), search (`POST /orders/search`), filters (`orderStatus`, `fulfillmentStatus`, `fulfillmentMode`, `paymentStatus`), full order lifecycle actions (`Confirm`, `Reject` with mandatory reason, `Preparing`, `OutForDelivery` / `ReadyForPickup`, `Delivered` / `PickedUp`, `Mark Failed`, `Collect COD`), failed-delivery recovery (`UpdateDeliveryDestination`, `ResolveDeliveryCorrection`, `RetryDelivery` with `Idempotency-Key`, `CancelByMerchant`, `ResolveInventoryDisposition`), and `If-Match` optimistic concurrency.
- **Gaps & Defects:**
  - `fromUtc` / `toUtc` date-range filters exist in `MerchantEndpoints.cs:L663-L664` and `merchant.api.ts:L56-L57`, **not exposed in UI**.
  - URL query params are read only on initial mount (`MerchantOrdersSection.tsx:L72-L86`), never written back when filters change (breaking shareable URLs and browser back/forward).
  - `MerchantOrderDetailDialog.tsx:L67-L70` shows raw `Customer ID` GUID; no customer name/email in `OrderDto`.
  - `Order.History` state transition timeline is not rendered in `MerchantOrderDetailDialog.tsx`.
  - No sorting, bulk actions, CSV export, or print packing slip/invoice.

### Page C — Products (`MerchantProductsSection.tsx`, `MerchantProductFormDialog.tsx`, `ProductMediaDialog.tsx`)
- **Implemented:** Server-side paginated listing (`pageSize = 20`), status filter (`Draft`, `Published`, `Archived`), availability filter (`InStock`, `LowStock`, `OutOfStock`), category filter, search (`q`), create/edit product (`Name`, `SKU`, `Category`, `Brand` + inline brand creation, `Price`, `CompareAtPrice`, `Description`, `Warranty`, `Specifications`, `IsFeatured`, `InitialOnHand`), lifecycle transitions (`Publish`, `MoveToDraft`, `Archive`), `SetInventoryOnHand` (`If-Match` guarded, writes `InventoryAdjustment`), and `ProductMediaDialog` (external URL images with `sortOrder` and `altText`).
- **Gaps & Defects:**
  - `brandId` and `hasReservations` filters exist in `MerchantEndpoints.cs:L489, L492` and `merchant.api.ts:L44, L46`, **not exposed in UI**.
  - URL filter params read on mount only (`MerchantProductsSection.tsx:L85-L97`), not synchronized back to URL.
  - No product variants/options (`Product.cs` is single-SKU only).
  - No per-product Stock Movement History drawer (despite `InventoryAdjustment` ledger existing in DB).
  - No sorting, bulk publish/archive/price-update, CSV import/export, product duplication, or image file upload (external URL only).

### Page D — Categories (`MerchantCategoriesSection.tsx`)
- **Implemented:** Full list load (`GET /categories`), client-side search, create & edit modal (`name`, `nameAr`, `slug`, `iconKey`, `sortOrder`, `isActive`, `parentCategoryId`, `description`, `imageUrl`), `If-Match` concurrency.
- **Gaps & Defects:**
  - **Flat Table Presentation (`L448-L471`):** Although `parentCategoryId` is editable in the form (`L625`), the table does not display parent category, indentation, or hierarchy tree.
  - No **Delete / Archive** endpoint or UI.
  - `GET /categories/{categoryId}` backend endpoint (`MerchantEndpoints.cs:L286`) has no UI caller.
  - No product count per category or link to filter Products by category.

### Page E — Brands (`MerchantBrandsSection.tsx`)
- **Implemented:** Full list load (`GET /brands`), client-side search, client-side pagination (`24`/page), create & edit modal (`name`, `slug`, `logoUrl`, `description`, `sortOrder`, `isActive`), `If-Match` concurrency.
- **Gaps & Defects:**
  - No **Delete / Archive** endpoint or UI.
  - No logo file upload (external HTTP/HTTPS URL only).
  - No product count per brand or link to filter Products by brand.

### Page F — Delivery Zones (`MerchantDeliveryZonesSection.tsx`)
- **Implemented:** Full list load (`GET /delivery-zones`), create & edit modal (`name`, `flatFee`, `isEnabled`), quick Enable/Disable toggle with `If-Match` concurrency. Verified that `CheckoutService.cs:L162-L166` actively queries enabled `DeliveryZones` for checkout validation and fee calculation.
- **Gaps & Defects:**
  - No **Delete** endpoint or UI.
  - `GET /delivery-zones/{zoneId}` backend endpoint (`MerchantEndpoints.cs:L220`) has no UI caller.
  - Flat fee per zone name only: no geographic boundaries (cities/districts/postcodes), free-delivery threshold, minimum order amount, or delivery ETA/capacity.

### Page G — Store Settings (`MerchantSettingsSection.tsx`, `MerchantStoreService.cs`)
- **Implemented:** Store readiness checklist, Branding (`storeName`, `logoUrl`, `contactEmail`, `contactPhone`), Addresses (`publicAddress`, `fulfillmentAddress`), Fulfillment Options (`deliveryEnabled`, `pickupEnabled`), Badge Policy (`newProductBadgeDays`, `minDiscountBadgePercent` `0..90`), Inventory Policy (`lowStockThreshold` `0..1000` via `GET/PUT /inventory-policy`).
- **Gaps & Defects:**
  - **Blank `FulfillmentAddress` on Load (`L73`):** `MerchantSettingsSection` initializes `fulfillmentAddress` to `''` because `PublicStoreIdentityDto` excludes `FulfillmentAddress` (`GAP-017`) and there is **no authenticated `GET /merchant/settings` endpoint**! Saving Addresses without re-typing `fulfillmentAddress` risks clearing or confusing the stored fulfillment address.
  - **Missing Optimistic Concurrency:** `PUT /branding`, `PUT /addresses`, `PUT /fulfillment-options`, `PUT /badge-policy`, and `PUT /inventory-policy` do not enforce `If-Match` / `StoreSettings.RowVersion`.
  - **Read-Only/Unexposed Settings:** `StoreSettings.CurrencyCode` and `StoreSettings.TimeZoneId` (`StoreSettings.cs:L20, L22`) are not displayed or configurable in Store Settings.

---

## 6. Matrix B — Feature-Level Status

| Page | Feature | Current Status | Evidence | Impact | Priority | Recommended Action |
|---|---|---|---|---|---|---|
| Overview | 4 Sales KPIs & Date Range (`WP-OV-01`) | `WORKING_VERIFIED` | `MerchantOverviewService.cs`, `MerchantOverviewSqlIntegrationTests`, `MerchantOverviewSection.test.tsx` | High | P2 | Keep; monitor Playwright E2E when unblocked |
| Overview | Action Center & 3D Order Pipeline | `WORKING_VERIFIED` | `MerchantOverviewService.cs`, `MerchantActionCenterCard.tsx`, `MerchantOrderPipelineCard.tsx` | High | P2 | Add `hasPendingDisposition` filter to Orders |
| Overview | Inventory Snapshot & Recent 5 Movements | `WORKING_VERIFIED` | `MerchantOverviewSqlIntegrationTests`, `MerchantInventoryAndMovementsCards.tsx` | High | P1 | Add full Stock Movement History view |
| Overview | Registered Customers KPI | `HISTORICAL_REGRESSION` | Removed in `MerchantOverviewSection.tsx` diff vs `HEAD`; `GET /customers/count` orphaned | Medium | P2 | Recover in dedicated Customers page / KPI |
| Overview | Production-host `Test4` & Playwright E2E | `IMPLEMENTED_UNVERIFIED` | `InventoryAdjustmentTests.Test4` (`BLOCKED` TLS), `web/e2e/` (`BLOCKED` env) | High | P1 | Run in CI SQL 2022 + authenticated E2E |
| Orders | Core Lifecycle & Failed-Delivery Recovery | `WORKING_VERIFIED` | `OrderService.cs`, `FailedDeliveryPersistenceAndMigrationTests` (`15/15`), `MerchantDashboardPage.test.tsx` | Critical | P2 | Maintain |
| Orders | Date Range Filter (`fromUtc`/`toUtc`) | `PARTIALLY_IMPLEMENTED` | Backend `MerchantEndpoints.cs:L663-L664` + `merchant.api.ts:L56-L57`; no UI control | Medium | P2 | Wire date-range inputs in `MerchantOrdersSection` |
| Orders | Filter URL Synchronization | `PARTIALLY_IMPLEMENTED` | `MerchantOrdersSection.tsx:L72-L86` reads on mount only; never updates URL | Medium | P2 | Sync active filters to `window.history.replaceState` |
| Orders | Order History Timeline & Print Slip | `MISSING` | `MerchantOrderDetailDialog.tsx` omits `History` and print action | Medium | P2 | Render `OrderHistory` + add print slip |
| Products | CRUD, Lifecycle, Media, `SetInventory` | `WORKING_VERIFIED` | `MerchantCatalogService.cs`, `InventoryAdjustmentTests` (`4/5`), `MerchantDashboardPage.test.tsx` | Critical | P2 | Maintain |
| Products | Brand & `hasReservations` Filters | `PARTIALLY_IMPLEMENTED` | `MerchantEndpoints.cs:L489, L492` + `merchant.api.ts`; missing in `MerchantProductsSection.tsx` | Medium | P2 | Add Brand & Reserved Stock filters to UI |
| Products | Stock Movement History per Product | `MISSING` | `InventoryAdjustment` table exists; no per-product history endpoint/UI | High | P1 | Add `GET /inventory/movements` + UI drawer/page |
| Products | Variants, Bulk Actions, CSV Import/Export | `MISSING` | `Product.cs` single-SKU; no bulk endpoints/UI | High | P2 | Evaluate in `WP-MD-05` / `WP-MD-06` |
| Categories | Parent Hierarchy Display & Delete | `PARTIALLY_IMPLEMENTED` | `MerchantCategoriesSection.tsx:L448-L471` flat table; no `DELETE` | Medium | P2 | Show parent/tree in table; add safe archive/delete |
| Brands | Delete Brand & Product Count | `PARTIALLY_IMPLEMENTED` | `MerchantBrandsSection.tsx`; no `DELETE`, no product count | Low | P3 | Add safe delete/archive & product counts |
| Zones | Delete Zone & Geo/Threshold Rules | `PARTIALLY_IMPLEMENTED` | `MerchantDeliveryZonesSection.tsx`; flat fee only, no `DELETE` | Medium | P2 | Add safe delete + free-shipping threshold |
| Settings | `GET /merchant/settings` (`FulfillmentAddress`) | `BROKEN` | `MerchantSettingsSection.tsx:L73` initializes `fulfillmentAddress` to `''` | High | P1 | Add `GET /merchant/settings` returning private settings |
| Settings | `If-Match` Concurrency on Settings `PUT`s | `MISSING` | `MerchantEndpoints.cs:L49-L167`; `StoreSettings.RowVersion` unused | Medium | P1 | Enforce `If-Match` on all settings `PUT` endpoints |

---

## 7. Matrix C — Disappeared or Regressed Features

| Feature | Previous Evidence | Current Evidence | Regression Verdict | Recovery Recommendation |
|---|---|---|---|---|
| **Registered Customers KPI** | `HEAD` (`7bc42b3`) `MerchantOverviewSection.tsx` fetched `merchantApi.getCustomerCount` (`customersSlice`) and rendered `kpi-customers-card` | Removed in current working tree `MerchantOverviewSection.tsx`; `GET /customers/count` has 0 UI callers | **`HISTORICAL_REGRESSION`** | Recover customer count & directory in a new **Customers** page (`WP-MD-04`), or surface in Store Summary |
| **All-time Orders / Products / Categories KPI Cards on Overview** | `HEAD` (`7bc42b3`) `MerchantOverviewSection.tsx` rendered `kpi-orders-card`, `kpi-products-card`, `kpi-categories-card` | Intentionally replaced by 4 Sales KPIs, `InventorySnapshot`, and `OrderPipeline` (`WP-OV-01..08`) | `NOT_APPLICABLE` *(Intentional Product Evolution)* | Do not restore old all-time count cards on Overview |

---

## 8. Matrix D — Backend Capability Coverage

| Backend Capability | Endpoint(s) | Frontend Consumer | Missing Coverage | Recommendation |
|---|---|---|---|---|
| Overview Summary | `GET /overview/summary` | `useMerchantOverviewData.ts` | None | Keep |
| **Customer Count** | `GET /customers/count` | **None** | **Orphaned endpoint; no Customers UI** | Wire into Customers page (`WP-MD-04`) |
| **Category By ID** | `GET /categories/{categoryId}` | **None** | Unused single-resource GET | Keep for deep-linking or remove if unneeded |
| **Zone By ID** | `GET /delivery-zones/{zoneId}` | **None** | Unused single-resource GET | Keep for deep-linking or remove if unneeded |
| Products Search/Filter | `GET /products` | `MerchantProductsSection.tsx` | `brandId` and `hasReservations` params unused in UI; no `sortBy` | Expose `brandId` & `hasReservations` in UI (`WP-MD-02`) |
| Orders Search/Filter | `GET /orders`, `POST /orders/search` | `MerchantOrdersSection.tsx` | `fromUtc` / `toUtc` params unused in UI; no `hasPendingDisposition` filter; no `sortBy` | Expose date range + `hasPendingDisposition` (`WP-MD-02`) |
| Store Settings Write | `PUT /branding`, `/addresses`, `/fulfillment-options`, `/badge-policy`, `/inventory-policy` | `MerchantSettingsSection.tsx` | **No `GET /settings`** for `FulfillmentAddress` + `TimeZoneId`; **no `If-Match`** | Add `GET /merchant/settings` + `If-Match` (`WP-MD-01`) |
| Inventory Ledger | *(Inside `Catalog` & `Order` services + `Overview` top 5)* | `MerchantInventoryAndMovementsCards.tsx` (top 5 only) | No dedicated paginated `GET /inventory/movements` endpoint | Add `GET /inventory/movements` + UI (`WP-MD-03`) |

---

## 9. Matrix F — Cross-Page Workflows

| Workflow | Steps | Current Status | Broken/Missing Steps | Evidence |
|---|---|---|---|---|
| **1. Product to Order** | Create Product -> Publish -> Storefront -> Customer Order -> Merchant Confirm | `WORKING_VERIFIED` | None in core path (no variants/bulk import) | `EndToEndCommerceAuthIntegrationTests`, `MerchantProductsSection.tsx`, `MerchantOrdersSection.tsx` |
| **2. Inventory Lifecycle** | Initial Stock -> Reserve -> Confirm -> COD Commit -> Write-Off / Release | `WORKING_VERIFIED` | Full ledger audit UI beyond top 5 movements is `MISSING` | `MerchantOverviewSqlIntegrationTests` (`5/5` pass) |
| **3. Order Fulfillment & Recovery** | New -> Confirm -> Prepare -> OutForDelivery/ReadyForPickup -> Delivered/PickedUp OR Failed -> Correction -> Retry / Cancel -> Disposition | `WORKING_VERIFIED` | No packing slip print; no `OrderHistory` UI in detail dialog | `FailedDeliveryPersistenceAndMigrationTests` (`15/15`), `MerchantOrderRecoveryPanel.tsx` |
| **4. Delivery Configuration** | Create/Enable Zone -> Storefront Selection -> Checkout Fee -> Order | `WORKING_VERIFIED` | No zone deletion; no geo/threshold rules | `MerchantDeliveryZonesSection.tsx`, `CheckoutService.cs:L162-L166` |
| **5. Store Configuration** | Update Branding / Addresses / Fulfillment / Badges / LowStockThreshold -> Persist -> Storefront/Overview | `PARTIALLY_IMPLEMENTED` | `FulfillmentAddress` loads blank in `MerchantSettingsSection.tsx:L73`; no `If-Match` | `MerchantSettingsSection.tsx:L73`, `MerchantEndpoints.cs:L49-L167` |
| **6. Merchant Operational Recovery** | Overview Action Center -> Filtered Destination -> Resolve -> Updated State | `PARTIALLY_IMPLEMENTED` | Mixed `Failed` + `Cancelled` disposition queue navigates to unfiltered `orders` | `MerchantOverviewService.cs`, `MerchantOrdersSection.tsx` |

---

## 10. Matrix G — Security and Architecture Findings

| Finding | Severity | Affected Layer | Evidence | Risk | Recommendation |
|---|---|---|---|---|---|
| `MerchantOwner` Auth + MFA + `StoreResolution` + `TenantClaimMatch` + `NoStore` + CSRF | Info *(Verified Strength)* | API / Auth | `MerchantEndpoints.cs:L42-L47`, `SqlSessionTicketStore.cs` | Strong tenant isolation & CSRF posture | Preserve strictly |
| Store Settings `PUT` endpoints lack `If-Match` / `RowVersion` check | **P1 (High)** | API / Application | `MerchantEndpoints.cs:L49-L167`, `MerchantStoreService.cs` | Silent lost updates if two tabs edit Store Settings concurrently | Add `If-Match` + `RowVersion` validation (`WP-MD-01`) |
| `FulfillmentAddress` missing `GET /merchant/settings` | **P1 (High)** | API / Frontend | `MerchantSettingsSection.tsx:L73` (`useState('')`) | Merchant cannot see saved fulfillment address; risk of overwriting with blank | Add authenticated `GET /merchant/settings` (`WP-MD-01`) |
| `OrderDto` exposes raw `CustomerId` GUID in UI without customer contact context | **P2 (Medium)** | Application / Frontend | `MerchantOrderDetailDialog.tsx:L67-L70` | Poor UX; raw internal GUID exposed instead of customer name | Surface safe display name without leaking PII in URLs (`WP-MD-04`) |

---

## 11. Matrix H — UI/UX Findings

| Page | Finding | Type | Evidence | User Impact | Priority |
|---|---|---|---|---|---|
| Orders & Products | Filter state not synced to URL after initial mount | Usability Defect | `MerchantOrdersSection.tsx:L72-L86`, `MerchantProductsSection.tsx:L85-L97` | Refreshing or sharing URL loses active filters | P2 |
| Categories | Flat table despite `parentCategoryId` support | Usability Defect | `MerchantCategoriesSection.tsx:L448-L471` | Hard to understand category hierarchy | P2 |
| Products & Brands | Image/Logo inputs accept external URLs only (no upload) | Functional UX Gap | `ProductMediaDialog.tsx:L88`, `MerchantBrandsSection.tsx:L116` | Merchants must host images externally | P2 |
| Orders | No print packing slip / invoice or `OrderHistory` timeline | Usability Gap | `MerchantOrderDetailDialog.tsx` | Operational friction during packing/disputes | P2 |
| All `Merchant` routes | Unknown `/merchant/{unknown}` silently falls back to Overview | Minor UX | `MerchantDashboardPage.tsx:L52-L55` | Typos don't show a clear 404/not-found message | P3 |

---

## 12. Matrix E — Missing Pages and Future Business Capabilities

| Capability | Existing Support | Missing Dependencies | Business Value | Complexity | Priority | Recommendation |
|---|---|---|---|---|---|---|
| **Inventory Movement History Page/Drawer** | `InventoryAdjustment` ledger + top 5 in Overview | Paginated `GET /inventory/movements` endpoint + filter UI | High | Small | **P1** | **Now (`WP-MD-03`)** |
| **Customers Directory & Order History** | `GET /customers/count` + `Order.CustomerId` | `GET /customers`, `GET /customers/{id}`, spend/order aggregates | High | Medium | **P2** | **Now (`WP-MD-04`)** |
| **Reports & CSV Exports** | `MerchantOverviewService` aggregates | Export endpoints (`orders`, `products`, `sales`) + date-range reports | High | Medium | **P2** | **Next (`WP-MD-05`)** |
| **Product Variants & Bulk Operations** | Single-SKU `Product` | `ProductVariant` entity + migration + cart/checkout/order refactor | High | Large | **P2** | **Later (`WP-MD-06`)** |
| **Promotions & Coupon Codes** | `CompareAtPrice` + `MinDiscountBadgePercent` | `Coupon` / `DiscountRule` domain + checkout validation | Medium | Large | **P3** | **Later (`WP-MD-07`)** |
| **Post-Delivery Returns & Refunds** | Failed-delivery `ReturnDisposition` only | Return request workflow + refund ledger (`GAP-016` COD MVP) | Medium | Large | **P3** | **Later** *(requires product policy)* |
| **Team & Staff RBAC** | `MerchantOwner` only (`MerchantInvitation.cs:L105`) | Granular store roles (`Staff`, `OrderManager`), claim scoping, invite UI | Medium | Large | **P3** | **Later** *(Tier 3 security review)* |
| **Merchant Notifications Feed** | `ActionCenter` polling on Overview | Notification entity / preferences / email or in-app feed | Low–Med | Medium | **P3** | **Later** |

---

## 13. Dependency-Aware `WP-MD` Development Roadmap

| WP ID | Objective | Pages Affected | Backend / Data Dependencies | Frontend Dependencies | Security & Tests | Complexity | Priority | Depends On |
|---|---|---|---|---|---|---|---|---|
| **WP-MD-01** | **Store Settings Integrity & Concurrency:** Add `GET /merchant/settings` (authenticated `FulfillmentAddress`, `TimeZoneId`, `CurrencyCode`, `RowVersion`) and enforce `If-Match` on all 5 settings `PUT` endpoints | Store Settings | `MerchantStoreContracts`, `MerchantStoreService`, `MerchantEndpoints` (no schema change; uses existing `StoreSettings.RowVersion`) | `merchant.api.ts`, `MerchantSettingsSection.tsx` | Keep `FulfillmentAddress` excluded from `PublicStoreIdentityDto` (`GAP-017`); add SQL concurrency & `GET` tests | **Small** | **P1** | None |
| **WP-MD-02** | **Orders & Products Filter Parity + URL Sync:** Expose `fromUtc`/`toUtc` + `hasPendingDisposition` in Orders; expose `brandId` + `hasReservations` in Products; sync filters to URL; fix mixed-disposition Action Center link | Orders, Products, Overview | Add `hasPendingDisposition` filter to `MerchantOrderFilter` & `OrderService` | `MerchantOrdersSection`, `MerchantProductsSection`, `MerchantOverviewService` link | Tenant-scoped queries; Vitest + SQL integration tests for filters | **Small** | **P1** | None |
| **WP-MD-03** | **Full Inventory Movement History & Stock Audit:** Paginated `GET /inventory/movements` (filter by `productId`, `operationType`, `fromUtc`/`toUtc`) + dedicated drawer/page | Products, Overview | `InventoryAdjustment` query service & endpoint (no migration needed) | New `MerchantInventoryMovementsDialog` or `Inventory` tab | `StoreId` scoping; SQL integration + Vitest tests | **Small** | **P1** | None |
| **WP-MD-04** | **Customers Directory & Order Detail Enrichment:** Replace raw `CustomerId` GUID in Order Details; add Customers page (`/s/{slug}/merchant/customers`) using `GET /customers` + `GET /customers/{id}` (reclaiming orphaned `GET /customers/count`) | Orders, Customers *(new)* | Read-only store-scoped customer order aggregates | `MerchantCustomersSection`, `MerchantSidebar`, `MerchantOrderDetailDialog` | Strict `StoreId` isolation; no PII in URLs; SQL + Vitest tests | **Medium** | **P2** | `WP-MD-02` |
| **WP-MD-05** | **Catalog Completeness & Order Operations:** Category hierarchy display, safe Delete/Archive for Categories/Brands/Zones (only when unreferenced), `OrderHistory` timeline in Detail dialog, Packing Slip print, CSV exports | Categories, Brands, Zones, Orders | Safe `DELETE` endpoints (FK-checked), `OrderDto.History` exposure | `MerchantCategoriesSection`, `MerchantBrandsSection`, `MerchantDeliveryZonesSection`, `MerchantOrderDetailDialog` | CSRF + `If-Match`; formula-injection-safe CSV export | **Medium** | **P2** | `WP-MD-01` |
| **WP-MD-06** | **Product Variants & Bulk Catalog Operations:** Multi-variant SKU/stock/price support + bulk publish/archive | Products, Storefront, Checkout | Major schema migration (`ProductVariants`), Cart/Checkout/OrderItem refactor (Tier 3) | Variant editor in `MerchantProductFormDialog` | Full `RowVersion` & reservation concurrency regression | **Large** | **P2** | `WP-MD-03` |
| **WP-MD-07** | **Promotions, Coupons & Delivery Rules:** Discount codes, free-shipping thresholds per zone | Delivery Zones, Settings, Checkout | `Coupon` / `DeliveryZone.FreeShippingThreshold` migrations | Zone threshold UI + Coupon page | Checkout idempotency & canonical hash updates | **Large** | **P3** | `WP-MD-05` |
| **WP-MD-08** | **Final E2E, TLS & Production Readiness Closure:** Unblock CI SQL 2022 `InventoryAdjustmentTests.Test4` + full 6-viewport RTL/LTR Playwright E2E | All Merchant Pages | CI SQL Server 2022 trusted cert + `RetailFlow.E2E.Seeder` | `web/e2e/` Playwright suite | Zero console/network errors, WCAG AA, tenant isolation | **Medium** | **P1** | `WP-MD-01..05` |

---

## 14. Test Evidence & Remaining Blockers

- **Verified Automated Suites (from `WP-OV-10.10`):**
  - `RetailFlow.Domain.UnitTests`: **`71/71` passed**
  - `MerchantOverview` + `FailedDeliveryPersistenceAndMigrationTests` on `(localdb)\MSSQLLocalDB`: **`25/25` passed**
  - `InventoryAdjustmentTests` on `(localdb)\MSSQLLocalDB`: **`4/5` passed** (`Test1`, `Test2`, `Test3`, `Test5` passed)
  - Frontend: `tsc -b` **passed**, `eslint .` **passed**, `vitest` merchant suite **`47/47` passed** (`10/10` files), `vite build` **passed** (`1.69s`), `git diff --check` **passed**
- **Explicitly `BLOCKED` Items (Preserved from `WP-OV-10.10`):**
  1. `InventoryAdjustmentTests.Test4_RealSqlRowVersionConflict_ThrowsInventoryConcurrencyConflict_AndApiReturns409WithoutLostUpdate` — `BLOCKED` on LocalDB by `OptionsValidationException` (`TrustServerCertificate=True` disallowed outside `Development` under `Mandatory` encryption).
  2. **Playwright E2E** across the 6 planned viewports (`1440×1000` to `360×800`, RTL & LTR) — `BLOCKED` (`PLAYWRIGHT_BASE_URL`, `E2E_MERCHANT_EMAIL`, `E2E_MERCHANT_PASSWORD`, `E2E_STORE_B_SLUG` unset / no running Product Host).

---

## 15. `WP-MD-01` Implementation & Verification Record (`2026-12-15`)

- **Status:** **`VERIFIED`** *(for WP-MD-01 Store Settings Integrity & Concurrency scope across Domain, SQL Server Integration, and Frontend Vitest/Build gates; live Playwright E2E remains `BLOCKED`)*
- **Root Cause Confirmed:** `PublicStoreIdentityDto` intentionally omits `FulfillmentAddress` (`GAP-017`), and no authenticated `GET /api/stores/{slug}/merchant/settings` endpoint existed, forcing `MerchantSettingsSection.tsx` to initialize `fulfillmentAddress` to `''`. Additionally, the 5 Store Settings `PUT` endpoints did not parse or validate `If-Match` against `Store.RowVersion` / `StoreSettings.RowVersion` (both already configured with `.IsRowVersion()`).
- **Technical Decision & API Contract:**
  - Added `GET /api/stores/{slug}/merchant/settings` returning `MerchantStoreSettingsDto` (with `FulfillmentAddress`, `TimeZoneId`, `CurrencyCode`, `LowStockThreshold`, `StoreVersion`, `SettingsVersion`) and `ETag` header, keeping `FulfillmentAddress` excluded from `PublicStoreIdentityDto`.
  - Updated `PUT /branding` (guarded by `Store.RowVersion` / `StoreVersion`) and `PUT /addresses`, `PUT /fulfillment-options`, `PUT /badge-policy`, `PUT /inventory-policy` (guarded by `StoreSettings.RowVersion` / `SettingsVersion`) to require `If-Match`, reject missing preconditions with `428`, reject stale versions with `412`, and return `200 OK` with `MerchantStoreSettingsDto` + rotated `ETag`. Zero schema migrations required.
  - Updated `MerchantSettingsSection.tsx` and `merchant.api.ts` to hydrate from `GET /merchant/settings`, display `CurrencyCode` and `TimeZoneId`, send `If-Match`, show actionable load error + retry, and surface `ConcurrencyConflictBanner` on `409`/`412` without overwriting unsaved user edits.
- **Files Modified / Added in `WP-MD-01`:**
  - `src/RetailFlow.Application/Stores/MerchantStoreContracts.cs`
  - `src/RetailFlow.Infrastructure/Stores/MerchantStoreService.cs`
  - `src/RetailFlow.Api/Merchant/MerchantEndpoints.cs`
  - `web/src/api/contracts.ts`
  - `web/src/api/endpoints/merchant.api.ts`
  - `web/src/features/merchant/components/MerchantSettingsSection.tsx`
  - `web/src/features/merchant/components/MerchantSettingsAndMedia.test.tsx`
  - `tests/RetailFlow.Api.IntegrationTests/MerchantStoreSettingsSqlIntegrationTests.cs` *(new)*
  - `tests/RetailFlow.Api.IntegrationTests/BackendGapCompletionTests.cs`, `MerchantAuditLoggingTests.cs`, `PublicStoreCatalogIntegrationTests.cs` *(updated settings `PUT` callers to pass `If-Match`)*
- **Verification Results:**
  - `RetailFlow.Domain.UnitTests`: **`71/71` passed**
  - `MerchantStoreSettingsSqlIntegrationTests` on `(localdb)\MSSQLLocalDB`: **passed** (`GET`, `428` missing `If-Match`, `412` stale `If-Match`, `200` + rotated `ETag`, cross-tenant `403`, real concurrent `Task.WhenAll` across independent `DbContext`s)
  - `BackendGapCompletionTests` (`3/3`), `MerchantAuditLoggingTests` (`1/1`), `MerchantOverview` (`10/10`) on `(localdb)\MSSQLLocalDB`: **passed** (`PublicStoreCatalogIntegrationTests` passed all non-TLS tests; `ProductionHost_CatalogErrorsDoNotLeakInternalDetails` `BLOCKED` by LocalDB Production TLS)
  - Frontend: `tsc -b` **passed**, `eslint .` **passed**, `vitest run --run src/features/merchant` **`48/48` passed** (`10/10` files), `vite build` **passed** (`1.64s`), `git diff --check` **passed**

---

## 16. `WP-MD-02` Implementation & Verification Record (`2026-12-15`)

- **Status:** **`PARTIALLY VERIFIED`** *(Backend SQL integration, Domain unit tests, Vitest, TypeScript, ESLint, and Vite build passed; live authenticated Playwright E2E remains `BLOCKED` by environment)*
- **Details:** See [WP-MD-02-Orders-Products-Filters.md](./WP-MD-02-Orders-Products-Filters.md).
- **Resolved Audit Gaps:**
  - Exposed `fromDate`/`toDate` (converted via store `TimeZoneId` to half-open `[fromUtc, toUtc)`) and `hasPendingDisposition` (`true`/`false`/`all`) in `MerchantOrdersSection.tsx` + `OrderService.GetMerchantOrdersAsync`.
  - Updated `MerchantOverviewService` `PendingInventoryDisposition` `TargetRoute` to `"orders?hasPendingDisposition=true"`.
  - Exposed `brandId` and `hasReservations` (`all`/`true`/`false`) in `MerchantProductsSection.tsx`.
  - Implemented canonical URL query synchronization and browser Back/Forward (`popstate`) restoration in `merchant-filters.ts`.

---

## 17. `WP-MD-03` Implementation & Verification Record (`2026-12-15`)

- **Status:** **`PARTIALLY VERIFIED`** *(Backend SQL integration, Domain unit tests, Vitest, TypeScript, ESLint, and Vite build passed; live authenticated Playwright E2E remains `BLOCKED` by environment)*
- **Details:** See [WP-MD-03-Inventory-Movement-History.md](./WP-MD-03-Inventory-Movement-History.md).
- **Resolved Audit Gaps:**
  - Added `GET /api/stores/{slug}/merchant/inventory/movements` (`MerchantCatalogService.GetInventoryMovementsAsync`) with SQL filtering (`productId`, `operationType`, `orderId`, `fromUtc`, `toUtc`, `q`), deterministic tie-breaking pagination, store-scoped actor display name & order number resolution, and zero schema migrations.
  - Added `/s/{slug}/merchant/inventory-movements` (`MerchantInventoryMovementsSection.tsx`) with sidebar navigation, URL/popstate filter sync, read-only movement details dialog, and direct `MerchantOrderDetailDialog` order inspection.

---

## 18. `WP-MD-04` Implementation & Verification Record (`2026-12-15`)

- **Status:** **`PARTIALLY VERIFIED`** *(Backend SQL integration, Domain unit tests, Vitest, TypeScript, ESLint, and Vite build passed; live authenticated Playwright E2E remains `BLOCKED` by environment)*
- **Details:** See [WP-MD-04-Customers-Directory.md](./WP-MD-04-Customers-Directory.md).
- **Resolved Audit Gaps:**
  - Reclaimed orphaned `GET /customers/count` customer model and added `GET /customers`, `POST /customers/search` (keeping PII out of URLs), `GET /customers/{customerId}`, and `GET /customers/{customerId}/orders` (`MerchantStoreService.cs`, `OrderService.cs`).
  - Added `/s/{slug}/merchant/customers` (`MerchantCustomersSection.tsx`) with Registered Customers Directory, read-only Customer Profile, paginated Customer Order History, and direct `MerchantOrderDetailDialog` reuse.

---

## 19. `WP-MD-05` Implementation & Verification Record (`2026-12-15`)

- **Status:** **`PARTIALLY VERIFIED`** *(Backend SQL integration, Domain unit tests, Vitest, TypeScript, ESLint, and Vite build passed; live authenticated Playwright E2E remains `BLOCKED` by environment)*
- **Details:** See [WP-MD-05-Catalog-Management.md](./WP-MD-05-Catalog-Management.md).
- **Resolved Audit Gaps:**
  - Added `If-Match`-guarded `DELETE` endpoints for Categories, Brands, and Delivery Zones (`MerchantEndpoints.cs`, `MerchantCatalogService.cs`, `MerchantStoreService.cs`) with `409 Conflict` guards when referenced by products, child categories, or orders, plus SQL-projected `ProductCount`, `ChildCategoryCount`, and `OrderCount` and `GET /brands/{brandId}` (`Zero Schema Migrations`).
  - Enhanced `MerchantCategoriesSection.tsx` (hierarchical tree indentation, status filter, pagination, product-count link, delete dialog), `MerchantBrandsSection.tsx` (status filter, product-count link, delete dialog), and `MerchantDeliveryZonesSection.tsx` (search, status filter, pagination, order count, delete dialog).

---

## 20. `WP-MD-06` Implementation & Verification Record (`2026-12-15`)

- **Status:** **`PARTIALLY VERIFIED`** *(Backend SQL integration, Domain unit tests, Vitest, TypeScript, ESLint, and Vite build passed; live authenticated Playwright E2E remains `BLOCKED` by environment)*
- **Details:** See [WP-MD-06-Order-Management-and-Fulfillment.md](./WP-MD-06-Order-Management-and-Fulfillment.md).
- **Resolved Audit Gaps:**
  - Enriched `GET /api/stores/{slug}/merchant/orders/{orderId}` and added `GET /api/stores/{slug}/merchant/orders/{orderId}/history` (`OrderService.cs`, `MerchantEndpoints.cs`) with chronological `OrderStatusHistory`, store-scoped `CustomerDisplayName`, and `ActorDisplayName` (`Zero Schema Migrations`).
  - Enhanced `MerchantOrderDetailDialog.tsx` with `CustomerDisplayName`, `FulfillmentMode`/`COD` badges, `COD Amount Due` breakdown, chronological Order History Timeline, and added printable `MerchantOrderPackingSlip.tsx` with `@media print` isolation (`RTL`/`LTR`).

---

## 21. `WP-MD-07` Implementation & Verification Record (`2026-12-15`)

- **Status:** **`PARTIALLY VERIFIED`** *(EF Core SQL migration, SQL Server integration, Domain unit tests, Vitest, TypeScript, ESLint, and Vite build passed; live authenticated Playwright E2E remains `BLOCKED` by environment)*
- **Details:** See [ADR-MD-07-Product-Variants.md](./ADR-MD-07-Product-Variants.md) and [WP-MD-07-Product-Variants-and-Advanced-Catalog.md](./WP-MD-07-Product-Variants-and-Advanced-Catalog.md).
- **Resolved Audit Gaps:**
  - Implemented Optional Variant Model (`ProductOption`, `ProductVariant`, `ProductVariantOptionValue`, `20261215104330_AddProductVariants`) with variant-level `InventoryItem` & `InventoryAdjustment.VariantId`, `CartItem.VariantId`, and `OrderItem` historical snapshots (`VariantId`, `VariantSummary`, `Sku`).
  - Added `PUT /merchant/products/{id}/variants` & `PUT /merchant/products/{id}/variants/{variantId}/inventory`, `MerchantProductVariantsDialog.tsx`, and Storefront variant selection in `ProductDetailsPage.tsx` & `CartCheckoutPage.tsx`.
