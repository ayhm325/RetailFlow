# RetailFlow — Merchant Overview Implementation Record (`WP-OV-01` – `WP-OV-08`)

- **Branch:** `feature/wp-qa-01g-and-storefront-updates`
- **Starting HEAD Commit SHA:** `7bc42b3a96a8f4eaaf09a30e72cbd179cb35a20d`
- **Implementation Date:** `2026-12-15`
- **Status:** `PARTIALLY VERIFIED` *(Domain unit tests, Calculation unit tests, Release .NET build, TypeScript typecheck, and ESLint passed; SQL Server LocalDB/E2E/Vitest runtime execution blocked in Windows sandbox — see Known Limitations)*

---

## 1. Approved KPI Definitions & Date Semantics

All four primary Sales KPIs in `MerchantSalesKpisDto` (`MerchantOverviewContracts.cs`, `MerchantOverviewService.cs`) share an identical store-scoped order population (`StoreId == storeId`, `OrderStatus == Confirmed || OrderStatus == Completed`, `CreatedAtUtc >= startUtc && CreatedAtUtc < endUtcExclusive`):

1. **Confirmed Product Sales:** `SUM(OrderItem.UnitPrice * OrderItem.Quantity)`. Excludes delivery fees, `Pending`, `Cancelled`, and `Rejected` orders.
2. **Confirmed Orders:** Count of distinct orders in the same population.
3. **Average Order Value (AOV):** `ConfirmedProductSales / ConfirmedOrders` rounded to currency `MinorUnit` (`MidpointRounding.AwayFromZero`); returns `0m` when `ConfirmedOrders == 0`.
4. **Units in Confirmed Orders:** `SUM(OrderItem.Quantity)` in the same population.

- **Date Range Architecture:** Presets `today`, `yesterday`, `last7`, `last30` (default), `last90`, and `custom` (`fromDate`, `toDate`, capped at 1,095 days). Inclusive store-local dates converted to UTC half-open intervals `[startUtc, endUtcExclusive)` via `ToUtcStartOfDay` (handles DST invalid & ambiguous times deterministically).
- **Chart Grouping:** `<= 90` days -> `daily`; `91–365` days -> `weekly`; `> 365` days -> `monthly`.
- **Comparison:** `previous_period` (equivalent preceding window) or `none`. Zero previous baseline returns `TrendPercent = null` and `HasBaseline = false` (never `+100%`).

---

## 2. Order Pipeline, Action Center & COD Separation

- **3D Order Pipeline (`MerchantOrderPipelineDto`):** Three independent store-wide dimensions (`Commercial`: Pending/Confirmed/Completed/Rejected/Cancelled; `Fulfillment`: Unfulfilled/Preparing/OutForDelivery/ReadyForPickup/Delivered/PickedUp/Failed/Cancelled; `Payment`: Pending/Collected/Voided). Fixed `MerchantOrdersSection.tsx` to read and apply `paymentStatus` from URL query parameters and filter bar.
- **Action Center (`MerchantActionCenterItemDto`):** Store-wide prioritized queues (`critical` -> `high` -> `warning` -> `info`), sorted by oldest unresolved occurrence (`FulfillmentAttempt.FailedAtUtc`, `FulfillmentAttempt.PreparedAtUtc`, `FulfillmentAttempt.DispatchedAtUtc`, `Order.History.OccurredAtUtc`, `Order.CreatedAtUtc`). Delayed fulfillment uses persisted stage-entry timestamps with 24h (Unfulfilled/Preparing) and 48h (OutForDelivery/ReadyForPickup) thresholds.
- **COD Operational Snapshot (`MerchantCodOperationalSnapshotDto`):** Separated from Product Sales; explicitly labeled as operational COD tracking (not financial settlement).

---

## 3. Inventory Ledger, Configurable Threshold & Migration (`WP-OV-05`)

- **Configurable Threshold:** Added `StoreSettings.LowStockThreshold` (default `5`, validated range `0..1000`), exposed via `GET/PUT /api/stores/{slug}/merchant/inventory-policy` and `MerchantSettingsSection.tsx`. `MerchantCatalogService.GetProductsAsync` (`LowStock` filter) and `MerchantOverviewService` both read this single authoritative setting.
- **Unified Physical Stock Ledger (`InventoryAdjustment`):**
  - Extended `InventoryAdjustmentOperationType` with `InitialStock = 3`, `ManualIncrease = 4`, `ManualDecrease = 5`, `OrderCommitted = 6` alongside `WriteOffDamaged = 1`, `WriteOffLost = 2`.
  - Made `OrderId`, `OrderItemId`, `ActorUserId` nullable for non-order manual/initial stock adjustments.
  - Wired atomic persistence in the same `SaveChangesAsync` transaction across all `OnHand` write paths:
    1. `MerchantCatalogService.CreateProductAsync` (`InitialStock` when `InitialOnHand > 0`)
    2. `MerchantCatalogService.SetInventoryOnHandAsync` (`ManualIncrease` / `ManualDecrease` when `newOnHand != previousOnHand`)
    3. `OrderService.CommitOrderReservationsAsync` (`OrderCommitted` on `CollectCodPaymentAsync`)
    4. `OrderService.ResolveInventoryDispositionAsync` (existing `WriteOffDamaged` / `WriteOffLost`)
- **EF Core Migration:** `20261214224634_AddInventoryLedgerAndLowStockThreshold` (`StoreSettings.LowStockThreshold`, nullable ledger columns, `CK_InventoryAdjustments_OperationType`, `CK_InventoryAdjustments_Deltas_ByOperationType`, `UX_InventoryAdjustments_OrderItem_Commit`, `IX_InventoryAdjustments_StoreId_OccurredAtUtc`, preserving `UX_InventoryAdjustments_OrderItem_WriteOff`).

---

## 4. WP-OV-10 & WP-OV-10.10 Verification & Known Limitations (`2026-12-15`)

- **Domain Unit Tests:** `RetailFlow.Domain.UnitTests` passed (`71/71`, `0` failed, `0` skipped).
- **SQL Server LocalDB (`MSSQLLocalDB`):**
  - `MerchantOverview` + `FailedDeliveryPersistenceAndMigrationTests`: `25/25` passed (`0` failed, `0` skipped), including:
    - `Migration_Scenarios_ABCD_Up_NullLedger_Rollback_And_Refusal_On_SqlServer`
    - `Inventory_Ledger_Atomicity_Concurrency_And_Overview_Integration_On_SqlServer`
    - `ResolveInventoryDispositionAsync_WriteOffDamaged_And_WriteOffLost_Are_Atomic_And_Idempotent` (`WriteOffDamaged` & `WriteOffLost`, replay idempotency, `OrderStateConflictException` on conflict)
    - `Concurrent_CollectCodPayment_And_SetInventoryOnHand_Prevent_DoubleDeduction_And_DoubleLedger` (real concurrent `Task.WhenAll` across independent `DbContext`s)
    - `Sql_Constraints_Enforce_Tenant_Isolation_And_OrderItem_Integrity_On_InventoryAdjustments`
    - All 15 `FailedDeliveryPersistenceAndMigrationTests` and all 5 `MerchantOverviewCalculationTests`
  - `InventoryAdjustmentTests`: `4/5` passed (`Test1`, `Test2`, `Test3`, `Test5` passed; `Test4_RealSqlRowVersionConflict_ThrowsInventoryConcurrencyConflict_AndApiReturns409WithoutLostUpdate` `BLOCKED` by `OptionsValidationException` because LocalDB lacks a trusted TLS certificate for `Production` host validation).
- **Frontend & Git Hygiene:** `tsc -b` passed, `eslint .` passed, `vitest run --run src/features/merchant` passed (`47/47` across 10 files), `vite build` passed (`1.69s`), and `git diff --check` passed.
- **Remaining Blockers:**
  1. `InventoryAdjustmentTests.Test4` requires a SQL Server instance with a trusted TLS certificate for `Production` host validation (`BLOCKED` on LocalDB).
  2. Live authenticated Playwright E2E across all 6 viewports (`1440x1000` to `360x800`) remains `BLOCKED` (`PLAYWRIGHT_BASE_URL`, `E2E_MERCHANT_EMAIL`, `E2E_MERCHANT_PASSWORD`, `E2E_STORE_B_SLUG` unset / no running Product Host).
