# RetailFlow — WP-OV-09 Independent Engineering Verification Report

- **Branch:** `feature/wp-qa-01g-and-storefront-updates`
- **HEAD Commit SHA:** `7bc42b3a96a8f4eaaf09a30e72cbd179cb35a20d` *(working tree has 42 modified tracked files and 9 untracked files/directories)*
- **Verification Date:** `2026-12-15`
- **Task Tier:** Tier 3 — Critical Independent Verification
- **Final Verdict:** **`CHANGES REQUIRED`** *(and **`BLOCKED`** for SQL Server / Vitest / Playwright runtime verification in the Windows sandbox)*

---

## 1. Criterion-by-Criterion Verification Matrix

| Area | Status | Evidence & Notes |
|---|---|---|
| Sales KPIs (4 KPIs, formulas, AOV, exclusions) | `PARTIALLY VERIFIED` | Pure math & source verified (`MerchantOverviewService.cs:L196-L214, L754-L855`; `MerchantOverviewCalculationTests` `5/5` pass). Live SQL Server execution `BLOCKED`; tooltip omits `CreatedAtUtc` attribution caveat. |
| Date Range & Period Comparison (DST, intervals) | `PARTIALLY VERIFIED` | `ResolveDateRange` & `ToUtcStartOfDay` verified in code and `MerchantOverviewCalculationTests`. Live SQL & UI date-picker runtime `BLOCKED`. |
| Sales Performance Chart | `IMPLEMENTED — EVIDENCE MISSING` | Source verified (`MerchantSalesAreaChart.tsx`: sales/orders toggle, dashed comparison line, keyboard nav, data table toggle). Vitest & Playwright runtime `BLOCKED`. |
| Prioritized Action Center | `IMPLEMENTED — EVIDENCE MISSING` | Source verified (`MerchantOverviewService.cs:L361-L706`, `MerchantActionCenterCard.tsx`). Uses persisted timestamps (`FailedAtUtc`, `PreparedAtUtc`, `DispatchedAtUtc`, `Order.History.OccurredAtUtc`, `CreatedAtUtc`). Has `TargetRoute` defect for cancelled disposition attempts. No automated tests. |
| 3D Order Pipeline & `paymentStatus` URL Sync | `PARTIALLY VERIFIED` | Source verified (`MerchantOrderPipelineCard.tsx`, `MerchantOrdersSection.tsx:L76-L85, L145-L150`). `BuildOrderSnapshots` unit-tested; live Orders URL filtering `BLOCKED`. |
| Configurable Low Stock Threshold (`0..1000`) | `PARTIALLY VERIFIED` | `StoreSettings` domain tests pass (`71/71` suite). `GET/PUT /inventory-policy`, `MerchantCatalogService` (`LowStock` filter), and `MerchantSettingsSection.tsx` verified in source. SQL persistence `BLOCKED`. |
| `InventoryAdjustment` Physical Stock Ledger | `CHANGES REQUIRED` (`CRITICAL`) | Atomic `SaveChangesAsync` in all 4 `OnHand` write paths verified in source. **Critical migration defect** in `20261214224634_AddInventoryLedgerAndLowStockThreshold.cs`: `AlterColumn` on `OrderId`/`OrderItemId` without dropping/recreating dependent index/FKs will fail on SQL Server. |
| Inventory Snapshot & Recent Stock Movements | `IMPLEMENTED — EVIDENCE MISSING` | Source verified (`MerchantInventoryAndMovementsCards.tsx`, `MerchantOverviewService.cs:L95-L162, L301-L325`). No SQL/runtime tests. |
| Period-Aware Top Performing Products | `IMPLEMENTED — EVIDENCE MISSING` | Source verified (`MerchantOverviewService.cs:L222-L283`): period-scoped, `Confirmed \| Completed` only, `units`/`value` sort, archived-safe. No SQL/runtime tests. |
| Recent Orders Direct Detail Access | `IMPLEMENTED — EVIDENCE MISSING` | Source verified (`MerchantOverviewSection.tsx:L92-L120, L649-L700`): reuses `MerchantOrderDetailDialog`, keyboard-accessible button, no phone/address PII. Runtime `BLOCKED`. |
| Browser Verification (6 viewports, RTL/LTR) | `BLOCKED` | No authenticated browser session / LocalDB available in Windows sandbox. |

---

## 2. Physical `OnHand` Mutation Matrix (`InventoryAdjustment` Audit)

| Mutation Path | Source Location | `OperationType` | `OnHandDelta` | `ReservedDelta` | Same `SaveChangesAsync`? | Reservation-Only Excluded? |
|---|---|---|---|---|---|---|
| Product created with `InitialOnHand > 0` | `MerchantCatalogService.cs:L294-L307` | `InitialStock (3)` | `+InitialOnHand` | `0` | Yes | Yes (`InitialOnHand == 0` writes no row) |
| Manual stock edit (`SetInventoryOnHandAsync`) | `MerchantCatalogService.cs:L478-L494` | `ManualIncrease (4)` / `ManualDecrease (5)` | `newOnHand - oldOnHand` | `0` | Yes (`RowVersion` guarded) | Yes (`delta == 0` writes no row) |
| COD collected (`CollectCodPaymentAsync`) | `OrderService.cs:L425-L428, L1123-L1149` | `OrderCommitted (6)` | `-item.Quantity` | `-item.Quantity` | Yes + `UX_InventoryAdjustments_OrderItem_Commit` | N/A (physical handoff) |
| Failed delivery write-off (`ResolveInventoryDispositionAsync`) | `OrderService.cs:L1032-L1052` | `WriteOffDamaged (1)` / `WriteOffLost (2)` | `-item.Quantity` | `-item.Quantity` | Yes + `UX_InventoryAdjustments_OrderItem_WriteOff` | Restockable (`ReleaseReservation`) writes no physical movement |

---

## 3. Findings by Severity

### Critical
1. **SQL Server Migration Failure on `AlterColumn` (`20261214224634_AddInventoryLedgerAndLowStockThreshold.cs:L29-L43`):**
   - `Up()` calls `AlterColumn<Guid>(nullable: true)` on `InventoryAdjustments.OrderItemId` and `OrderId` while `UX_InventoryAdjustments_OrderItem_WriteOff` and composite FKs (`FK_InventoryAdjustments_Orders_StoreId_OrderId`, `FK_InventoryAdjustments_OrderItems_StoreId_OrderId_OrderItemId`) still depend on those columns. SQL Server rejects `ALTER COLUMN` on indexed/FK columns unless dependent indexes and FKs are dropped before `AlterColumn` and recreated after.
   - `Down()` sets `nullable: false, defaultValue: Guid.Empty`, which will fail FK checks if any `InitialStock`/`ManualIncrease`/`ManualDecrease` rows exist.
2. **Unverified SQL Server Integration & Migration Execution:**
   - Because LocalDB is unavailable in this sandbox (`sqllocaldb info` failed), neither the migration `Up()`/`Down()` nor SQL-level tenant isolation, atomic rollback, or `RowVersion` concurrency tests were executed.

### High
3. **Insufficient TDD / Integration Test Coverage (`tests/RetailFlow.Api.IntegrationTests/MerchantOverviewTests.cs`):**
   - Only pure static methods (`ResolveDateRange`, `ToUtcStartOfDay`, `BuildSalesAnalytics`, `BuildOrderSnapshots`) are tested. `GetOverviewSummaryAsync`, `ActionCenter`, `TopProducts`, `RecentStockMovements`, `MerchantCatalogService` ledger writes, and `OrderService` commitment ledger writes have zero integration tests.

### Medium
4. **Sales KPI Attribution Caveat Not Disclosed in Tooltip (`MerchantOverviewSection.tsx:L330-L333`):**
   - `ConfirmedProductSales` uses **Definition A** (`Order.CreatedAtUtc` + current `OrderStatus` in `{Confirmed, Completed}`). Historical period totals can change when `Pending` orders from an earlier period are later confirmed. The tooltip does not mention `CreatedAtUtc` attribution.
5. **Action Center `PendingInventoryDisposition` Target Route Misses Cancelled Orders (`MerchantOverviewService.cs:L447`):**
   - Query includes `a.Status == FulfillmentAttemptStatus.Cancelled`, but `TargetRoute` is `"orders?fulfillmentStatus=7"` (`Failed`), excluding orders whose `FulfillmentStatus` is `Cancelled` (`8`).
6. **In-Memory Filtering & Correlated Subqueries in `MerchantOverviewService.cs`:**
   - `DelayedFulfillment` (`L454-L473`) materializes all in-flight confirmed orders before filtering by `24h`/`48h` in C#.
   - `RecentStockMovements` (`L304-L320`) uses correlated subqueries for `ProductName`, `Sku`, and `OrderNumber`.

### Low
7. **Pre-existing Uncommitted Diffs:** 42 modified tracked files remain uncommitted in the working tree alongside `WP-OV-01..08` changes.

---

## 4. Independent Command Execution Log

| Command | Outcome | Scope / Notes |
|---|---|---|
| `dotnet test tests/RetailFlow.Domain.UnitTests/RetailFlow.Domain.UnitTests.csproj -c Release --no-restore -m:1 -nr:false` | **Passed (`71/71`)** | `0` failed, `0` skipped, `98 ms` |
| `dotnet test tests/RetailFlow.Api.IntegrationTests/RetailFlow.Api.IntegrationTests.csproj -c Release --no-restore -m:1 -nr:false --filter "FullyQualifiedName~MerchantOverviewCalculationTests"` | **Passed (`5/5`)** | `0` failed, `0` skipped, `44 ms` (pure math tests only) |
| `npm --prefix web run typecheck` | **Passed (`exit 0`)** | `tsc -b` |
| `npm --prefix web run lint` | **Passed (`exit 0`)** | `eslint .` (`0` errors, `0` warnings) |
| SQL Server Integration / Migration / Vitest / Vite Build / Playwright E2E | **`BLOCKED`** | LocalDB registry error & sandbox `EPERM` on `vitest`/`vite` `realpathSync.native`; no authenticated browser session |

---

## 5. WP-OV-10 & WP-OV-10.10 Remediation & Re-Verification Update (`2026-12-15`)

- **Finding #1 (Critical — SQL Server Migration Defect):** **RESOLVED & VERIFIED ON SQL SERVER (`MSSQLLocalDB` `17.0.4025.3`).** Updated `20261214224634_AddInventoryLedgerAndLowStockThreshold.cs` to drop and recreate dependent FKs (`FK_InventoryAdjustments_Orders_StoreId_OrderId`, `FK_InventoryAdjustments_OrderItems_StoreId_OrderId_OrderItemId`) and indexes (`IX_InventoryAdjustments_StoreId_OrderId_OrderItemId`, `UX_InventoryAdjustments_OrderItem_WriteOff`) around `AlterColumn`, added `CK_InventoryAdjustments_OrderReference_ByOperationType` (preventing partial order references), and added a pre-DDL `THROW 51000` guard in `Down()` rejecting rollback when `NULL` or non-order rows exist without data loss.
- **Finding #2 & #3 (Critical/High — SQL Server Integration, Write-Off Atomicity & Real Concurrency):** **RESOLVED & VERIFIED ON SQL SERVER (`25/25` passed in `MerchantOverview` + `FailedDeliveryPersistenceAndMigrationTests`).**
  - Verified Migration Scenarios A–D, cross-tenant FK rejection, `OrderItemId` mismatch FK rejection, atomic `InitialStock` / `ManualIncrease` / `OrderCommitted` persistence, and `MerchantOverviewService.GetOverviewSummaryAsync` store isolation & >5-order aggregation.
  - Verified `ResolveInventoryDispositionAsync` for both `WriteOffDamaged` and `WriteOffLost` (atomic `OnHand`/`Reserved` deduction + `InventoryAdjustment` ledger entries, same-disposition replay idempotency, and `OrderStateConflictException` on conflicting disposition).
  - Verified realistic concurrent execution (`Task.WhenAll` on independent `DbContext`s) for `CollectCodPaymentAsync` (`UX_InventoryAdjustments_OrderItem_Commit` unique index prevents duplicate commit/deduction) and `SetInventoryOnHandAsync` (`RowVersion` concurrency prevents lost updates).
  - `InventoryAdjustmentTests`: `4/5` passed (`Test1`, `Test2`, `Test3`, `Test5` passed; `Test4_RealSqlRowVersionConflict_ThrowsInventoryConcurrencyConflict_AndApiReturns409WithoutLostUpdate` **`BLOCKED`** on LocalDB due to `OptionsValidationException`: `TrustServerCertificate=True` is disallowed outside `Development` under `Mandatory` encryption; production TLS validation was preserved).
- **Finding #4 (Medium — KPI Tooltip Attribution):** **RESOLVED** in `MerchantOverviewSection.tsx` (`attributed by order creation date`).
- **Finding #5 (Medium — `PendingInventoryDisposition` Target Route):** **RESOLVED** in `MerchantOverviewService.cs` (`orders?fulfillmentStatus=7` when all failed, `orders?fulfillmentStatus=8` when all cancelled, `orders` when mixed) + added `FulfillmentStatus.Cancelled` option to `MerchantOrdersSection.tsx`.
- **Domain & Frontend Runtime:** `RetailFlow.Domain.UnitTests` passed (`71/71`), `tsc -b` passed, `eslint .` passed, `vitest run --run src/features/merchant` passed (`47/47` across 10 files), `vite build` passed (`1.69s`), `git diff --check` passed.
- **Remaining Blockers:**
  1. `InventoryAdjustmentTests.Test4` (`BLOCKED` on LocalDB due to `Production` host TLS certificate requirement).
  2. Live authenticated **Playwright E2E** across the 6 planned viewports (`1440x1000`, `1280x900`, `1024x768`, `768x1024`, `390x844`, `360x800`) and RTL/LTR (`BLOCKED`: `PLAYWRIGHT_BASE_URL`, `E2E_MERCHANT_EMAIL`, `E2E_MERCHANT_PASSWORD`, `E2E_STORE_B_SLUG` are unset and no authenticated Product Host is running).
- **Updated Verdict:** **`PARTIALLY VERIFIED`** (SQL Server migration, inventory write-off atomicity, real concurrent execution, tenant isolation, backend overview integration, domain unit tests, and frontend unit/build gates are `VERIFIED`; `InventoryAdjustmentTests.Test4` Production-host TLS and live authenticated Playwright E2E remain `BLOCKED`).

