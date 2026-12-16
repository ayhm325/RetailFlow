# RetailFlow — Merchant Dashboard Data Integrity, Analytics Accuracy & Functional Completeness Audit

**Date:** 2026-12-17  
**Scope:** `/s/{slug}/merchant/*` (14 registered routes: Overview, Orders, Products, Categories, Brands, Inventory Movements, Customers, Delivery Zones, Settings, Notifications, Reports, Finance, Returns, Stock Counts)  
**Assessment Verdict:** **PARTIALLY VERIFIED — DOCUMENTED GAPS REMAIN** *(source-code audit, `tsc -b`, `eslint`, and `RetailFlow.Domain.UnitTests` 72/72 executed and passed; live SQL Server / LocalDB reconciliation, `RetailFlow.Api.IntegrationTests`, `vitest`, `vite build`, and Playwright E2E were blocked in the Windows sandbox environment and require local/CI execution).*

---

## A. Executive Summary

A source-level data lineage and functional completeness audit was performed across all 14 Merchant Dashboard routes, their React components, API client contracts, Minimal API endpoints (`MerchantEndpoints.cs`), application/infrastructure services, and domain entities.

### Key Findings
- **Zero fabricated or mocked analytics in production Merchant components:** All KPIs, charts, tables, operational alerts, financial ledgers, returns, stock counts, and notifications are backed by real EF Core / SQL Server queries scoped by `StoreId` (`StoreResolutionEndpointFilter` + `TenantClaimMatchEndpointFilter` + `MerchantOwner` policy).
- **Critical Sales & Period-Switching Defects Found and Remediated:**
  1. `MerchantAnimatedCounter.tsx` passed `stagger={12}` (12 **seconds** per digit) to `Counter.tsx`, freezing digits mid-transition for up to 48 seconds when switching periods (e.g. displaying `2,167.000` instead of `2,007.000` while `Prev: 158.000`, `Diff: +1,849.000`, and `+1170.3%` updated immediately). Fixed to `stagger={0.015}`, `duration={0.35}`.
  2. `useMerchantOverviewData.ts` retained stale `summaryState.data` across period/comparison switches while the new request was in flight or failed. Fixed via `settledContextKey` tracking.
  3. `MerchantReportsService.GetInventoryReportAsync` included `Archived` products in `outOfStock` / `lowStock` counts while `MerchantOverviewService` excluded them. Aligned `MerchantReportsService` to exclude `ProductStatus.Archived` from `outOfStock` / `lowStock`.
  4. `MerchantCatalogService.ExportProductsCsvAsync` called `GetProductsAsync(..., pageSize: 1000)` which clamped `pageSize` to `50`, silently truncating CSV exports at 50 rows. Fixed via `GetProductsCoreAsync(..., maxPageSize: 1000)`.
  5. Additional operational fixes: `MerchantStoreService.UpdateFulfillmentOptionsAsync` 500-vs-400 handling + disabling `Store Pickup` for `OnlineOnly` stores; `MerchantReturnsSection` modal close-on-error + missing `Rejected` filter; `MerchantStockCountsSection` silent `NaN -> 0` coercion + missing `Draft`/`Cancelled` labels; `MerchantBrandsSection` invisible 412 conflict inside Edit dialog + `Clear search` not resetting `statusFilter`; `MerchantNotificationsSection` / `useMerchantNotifications` bell unread sync + error handling; `MerchantOrdersSection` preserving sort on conflict refresh; `MerchantCustomersSection` refreshing profile after order mutation; `MerchantInventoryMovementsSection` showing `variantSku` in detail modal.

---

## B. Metric Verification Matrix (Canonical Data Dictionary Summary)

| Metric | Route | Authoritative Formula / Source | Date Field & TZ | Status / Restrictions | Precision | Verification Status |
|---|---|---|---|---|---|---|
| Confirmed Product Sales | Overview, Reports (Sales) | `SUM(OrderItems.UnitPrice * OrderItems.Quantity)` (`Orders`, `OrderItems`) | `Orders.CreatedAtUtc` in `StoreSettings.TimeZoneId` | `OrderStatus in (Confirmed, Completed)`; excludes `DeliveryFee` | `StoreSettings.Currency.MinorUnit` (JOD=3) | **Source Verified** (DB runtime pending) |
| Confirmed Orders | Overview, Reports (Sales) | `COUNT(Orders.Id)` | `Orders.CreatedAtUtc` in Store TZ | `OrderStatus in (Confirmed, Completed)` | Integer | **Source Verified** |
| Average Order Value (AOV) | Overview, Reports (Sales) | `Round(ConfirmedProductSales / ConfirmedOrders, minorUnit, AwayFromZero)` (`0` / UI `—` if `0` orders) | `Orders.CreatedAtUtc` in Store TZ | `OrderStatus in (Confirmed, Completed)` | `MinorUnit` | **Source Verified** |
| Units Sold | Overview, Reports (Sales) | `SUM(OrderItems.Quantity)` | `Orders.CreatedAtUtc` in Store TZ | `OrderStatus in (Confirmed, Completed)` | Integer | **Source Verified** |
| Sales / Orders Time Series | Overview, Reports (Sales) | Daily/Weekly/Monthly buckets of `ConfirmedProductSales` & `ConfirmedOrders` | `Orders.CreatedAtUtc` converted to Store TZ | `daily` (`<=90d`), `weekly` (`<=365d`), `monthly` (`>365d`) in Overview; `daily` in Reports | `MinorUnit` / Int | **Source Verified** |
| Order Pipeline (3D) | Overview | `Orders` grouped by `(OrderStatus, FulfillmentStatus, PaymentStatus)` | All-time (store-wide) | All `Orders` for `StoreId` | Integer | **Source Verified** |
| Confirmed Unpaid COD Exposure | Overview, Finance | `SUM(Orders.Total)` | All-time (store-wide) | `OrderStatus == Confirmed && PaymentStatus == Pending` | `MinorUnit` | **Source Verified** |
| Awaiting COD Collection | Overview | `COUNT` & `SUM(Orders.Total)` | All-time (store-wide) | `OrderStatus == Confirmed && PaymentStatus == Pending && FulfillmentStatus in (Delivered, PickedUp)` | `MinorUnit` / Int | **Source Verified** |
| Inventory Snapshot (`OnHand`, `Reserved`, `Available`, `OutOfStock`, `LowStock`) | Overview, Reports (Inventory) | `InventoryItems` + `ProductVariants` (`Available = OnHand - Reserved`; `LowStock <= StoreSettings.LowStockThreshold`) | Current live state (store-wide) | `OutOfStock` / `LowStock` exclude `Archived` | Integer | **Source Verified** (Aligned) |
| Expected Uncollected COD / Ledger Collected / Unsettled / Variance | Finance | `Orders.Total` (`Confirmed`+`Pending`); `SUM(CodCollectionLedgerEntries.CollectedAmount)`; `CashSessionId == null`; `SUM(CashReconciliationSessions.VarianceAmount)` | All-time (store-wide) | `Closed` / `ClosedWithVariance` for variance | `MinorUnit` | **Source Verified** |
| Eligible Refund Amount | Returns | `CustomerReturn.EligibleRefundAmount` (`CustomerReturns`, `CustomerReturnItems`) | Current entity state | Guarded against over-return; COD refund requires `PaymentStatus == Collected` | `MinorUnit` | **Source Verified** |
| Stock Count Snapshot & Variance | Stock Counts | `StockCountLines` (`SnapshotOnHand`, `CountedOnHand`, `AppliedAdjustmentDelta`) | Snapshot at session creation; delta applied to live `OnHand` | Max 200 items per session | Integer | **Source Verified** |
| Unread Notifications | Shell Bell, Notifications | `COUNT(MerchantNotifications)` where `StoreId == storeId && RecipientUserId == actorId && !IsRead` | Current live state (30s poll + sync event) | Store + recipient isolated | Integer (`99+` cap) | **Source Verified** |

---

## C. Reporting Period & Comparison Matrix

| Aspect | Overview (`MerchantOverviewService.cs`) | Reports (`MerchantReportsService.cs`) |
|---|---|---|
| Supported Presets | `today`, `yesterday`, `last7`, `last30`, `last90`, `custom` | `last7`, `last30`, `last90`, `custom` (max 366 days) |
| Store Timezone | `StoreSettings.TimeZoneId` (`ToUtcStartOfDay`, DST-aware) | `StoreSettings.TimeZoneId` (`LocalMidnightToUtc`) |
| Upper Boundary | Exclusive (`ToDate.AddDays(1)` at 00:00 store TZ) | Exclusive (`ToDate.AddDays(1)` at 00:00 store TZ) |
| Nested Subset Invariant | `Sales(7d) <= Sales(30d) <= Sales(90d)` | `Sales(7d) <= Sales(30d) <= Sales(90d)` |
| Comparison Modes | `previous_period` / `none` | `previous` / `none` |
| Percentage Formula | `Round(((Current - Previous) / Previous) * 100, 1, AwayFromZero)` (`null` if `Previous <= 0`) | Displayed via `previous` comparison values |

---

## D. Operational Data Integrity

- **Orders (`OrderService.cs`):** `totalCount` is computed via `CountAsync` before `.Include(o => o.Items)`, preventing line-item join duplication. `If-Match` `RowVersion` concurrency is enforced on all mutations.
- **Catalog (`MerchantCatalogService.cs`):** `Products` uses `.AsSplitQuery()`, computing `totalCount` before `.Skip().Take()`. `Categories` and `Brands` use correlated subqueries for `ProductCount`.
- **Finance (`FinancialOperationsService.cs`):** Append-only `CodCollectionLedgerEntries`; `CloseSessionAsync` enforces `If-Match` `RowVersion`; `RecordManualCodRefundAsync` writes idempotent `Reversal` entries.
- **Returns (`CustomerReturnService.cs`):** Enforces quantity over-return guards and restocks only `Restockable` items via `InventoryAdjustments`.
- **Stock Counts (`StockCountService.cs`):** Reconciles `countedOnHand - snapshotOnHand` relative to live `OnHand` while preserving `Reserved` (`OnHand + delta >= Reserved`).
- **Customers (`MerchantStoreService.cs`):** Search uses `POST /customers/search` JSON body; no PII in URLs or logs.

---

## E. Functional Completeness Matrix (14 Routes)

| Route | Component | Overall Status | Notes |
|---|---|---|---|
| Overview | `MerchantOverviewSection.tsx` | **VERIFIED ACTIVE** (Source) | Period controls relocated into Sales card; single main chart; `Counter` stagger fixed |
| Orders | `MerchantOrdersSection.tsx` | **VERIFIED ACTIVE** (Source) | Saved views, search, filters, batch print, recovery panel, `If-Match` actions |
| Products | `MerchantProductsSection.tsx` | **VERIFIED ACTIVE** (Source) | CRUD, variants, media, bulk state, CSV export (fixed 50-row cap -> 1000) |
| Categories | `MerchantCategoriesSection.tsx` | **VERIFIED ACTIVE** (Source) | Hierarchy tree, CRUD, delete guard, product count link |
| Brands | `MerchantBrandsSection.tsx` | **VERIFIED ACTIVE** (Source) | CRUD, delete guard, fixed 412 conflict modal handling & empty-state clear |
| Inventory Movements | `MerchantInventoryMovementsSection.tsx` | **VERIFIED ACTIVE** (Source) | Ledger filters, order lookup, fixed `variantSku` in detail modal |
| Customers | `MerchantCustomersSection.tsx` | **VERIFIED ACTIVE** (Source) | Directory, `POST` search, profile + order history (fixed post-mutation refresh) |
| Delivery Zones | `MerchantDeliveryZonesSection.tsx` | **VERIFIED ACTIVE** (Source) | CRUD, enable/disable, delete guard |
| Store Settings | `MerchantSettingsSection.tsx` | **VERIFIED ACTIVE** (Source) | Branding, addresses, fulfillment (fixed `OnlineOnly` pickup guard), badge & inventory policies |
| Notifications | `MerchantNotificationsSection.tsx` | **VERIFIED ACTIVE** (Source) | Bell + center, 30s poll, fixed bell/center unread sync |
| Reports | `MerchantReportsSection.tsx` | **VERIFIED ACTIVE** (Source) | Sales, Orders, Inventory tabs backed by SQL GroupBy |
| Finance | `MerchantFinanceSection.tsx` | **PARTIALLY CONNECTED** | Overview, ledger, open/close sessions active; `recordCodAdjustment` endpoint has no UI |
| Returns | `MerchantReturnsSection.tsx` | **PARTIALLY CONNECTED** | Approve, reject, receive, inspect, manual COD refund active; `CreateReturn`/`GetReturnById` have no UI; `?orderId=` deep-link ignored by Orders |
| Stock Counts | `MerchantStockCountsSection.tsx` | **PARTIALLY CONNECTED** | Create, submit counts, reconcile active; per-line reject/note & custom creation options not exposed |

---

## F. Disconnected Endpoints & UI Gaps Register

1. **Backend endpoints with no Frontend UI:**
   - `POST /merchant/finance/ledger/adjustments` (`recordCodAdjustment`)
   - `GET /merchant/finance/sessions/{sessionId}`
   - `POST /merchant/returns` (`CreateReturnAsync`) & `GET /merchant/returns/{id}`
   - `GET /merchant/stock-counts/{sessionId}` & per-line `approve: false` / `note` in `reconcileStockCount`
   - `PUT /merchant/products/{productId}/variants/{variantId}/inventory` (`setVariantInventory` — variants dialog saves full variant list instead)
   - `GET /merchant/orders/{orderId}/history`, `GET /merchant/orders/saved-views/{viewId}`, `GET /merchant/products/{productId}`, `GET /merchant/categories/{categoryId}`, `GET /merchant/brands/{brandId}`, `GET /merchant/delivery-zones/{zoneId}`, `GET /merchant/inventory-policy`
2. **Broken / Ignored Cross-Route Deep-Links:**
   - `?orderId=` from Notifications (`notification-labels.ts:80-82`) and Returns (`MerchantReturnsSection.tsx:243`) is not parsed by `MerchantOrdersSection.tsx` / `parseOrdersSearchParams`.
3. **Minor UI Presentation Gaps:**
   - `MerchantProductsSection.tsx:1054` hardcodes `Low Stock (<= 5)` label instead of `StoreSettings.LowStockThreshold`.
   - `MerchantOverviewData` (`useMerchantOverviewData.ts:209-345`) fires 5 extra queries (`getProducts`, `getOrders`, `getCategories`, `getDeliveryZones`, `getCustomerCount`) on mount/refresh that are largely superseded by `getOverviewSummary`.

---

## G. Defect Register (Remediated in This Audit)

| ID | Severity | Location | Root Cause | Remediation |
|---|---|---|---|---|
| `DEF-01` | **Critical** | `MerchantAnimatedCounter.tsx:52` | `stagger={12}` treated as ms instead of seconds | Changed to `stagger={0.015}`, `duration={0.35}` |
| `DEF-02` | **Critical** | `useMerchantOverviewData.ts:105-199` | Stale `summaryState.data` shown across period switches | Added `settledContextKey` isolation |
| `DEF-03` | **High** | `MerchantCatalogService.cs:717-718` | `ExportProductsCsvAsync` clamped to 50 rows by `GetProductsAsync` | Extracted `GetProductsCoreAsync(..., maxPageSize: 1000)` |
| `DEF-04` | **High** | `MerchantReportsService.cs:285-290` | `Archived` products counted in `outOfStock`/`lowStock` | Excluded `ProductStatus.Archived` to match Overview |
| `DEF-05` | **High** | `MerchantStoreService.cs:125`, `MerchantSettingsSection.tsx:870` | `OnlineOnly` pickup threw unhandled `InvalidOperationException` (500) & UI select was enabled | Caught in service as `StoreOperationException` (400) & disabled UI select |
| `DEF-06` | **Medium** | `MerchantReturnsSection.tsx:82-127, 184-189` | `Inspect`/`Refund` dialogs closed on API error; `Rejected` missing from filter | `runAction` returns `Promise<boolean>`; added `Rejected` option |
| `DEF-07` | **Medium** | `MerchantStockCountsSection.tsx:89-93, 217-223` | Invalid count coerced to `0`; `Draft`/`Cancelled` shown as `Counting` | Added integer validation; added `Draft`/`Cancelled` badges |
| `DEF-08` | **Medium** | `MerchantBrandsSection.tsx:157, 295-301` | 412 conflict invisible inside open dialog; `Clear search` left `statusFilter` | Closed dialog on 412; reset `statusFilter` on clear |
| `DEF-09` | **Medium** | `useMerchantNotifications.ts`, `MerchantNotificationsSection.tsx` | Bell unread count desynced from Center; missing `try/catch` | Added `rf:merchant-notifications-updated` event & `try/catch` |
| `DEF-10` | **Low** | `MerchantOrdersSection.tsx:383`, `MerchantCustomersSection.tsx:437`, `MerchantInventoryMovementsSection.tsx:812` | Conflict refresh dropped sort; customer profile stale after order update; `variantSku` omitted in modal | Fixed all three |

---

## H. Test Evidence

| Check | Command | Result |
|---|---|---|
| Frontend TypeScript | `npm --prefix web run typecheck` (`tsc -b`) | **PASS** (0 errors) |
| Frontend ESLint | `npm --prefix web run lint` (`eslint .`) | **PASS** (0 errors, 0 warnings) |
| Domain Unit Tests | `dotnet test tests/RetailFlow.Domain.UnitTests/RetailFlow.Domain.UnitTests.csproj --no-restore -v m` | **PASS** (72/72 passed) |
| SQL Integration / Vitest / Vite Build / Playwright E2E | `Api.IntegrationTests`, `vitest`, `vite build`, `playwright` | **NOT RUN IN SANDBOX** (blocked by Windows sandbox `EPERM` on Vite/Rolldown `realpath` and LocalDB isolation; regression tests added in `MerchantOverviewTests.cs` and `MerchantOverviewSection.test.tsx`) |

---

## I. Remaining Decisions & Recommendations

1. Run `dotnet test tests/RetailFlow.Api.IntegrationTests/RetailFlow.Api.IntegrationTests.csproj`, `cd web && npm test && npm run build`, and `cd web && npm run e2e` in an unsandboxed local/CI environment to complete runtime SQL and browser verification.
2. Wire `?orderId=` deep-linking in `MerchantOrdersSection.tsx` / `merchant-filters.ts` for Notifications and Returns.
3. Decide product priority for disconnected endpoints (`POST /finance/ledger/adjustments`, `POST /returns`, per-line stock count rejection).

---

## J. Overall Assessment

**PARTIALLY VERIFIED — DOCUMENTED GAPS REMAIN**
