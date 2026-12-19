# ADR-013: Per-Item Physical Inventory Counting Lock and Live-Ledger Reconciliation

**Status:** Accepted (Owner-Approved Directive 2026-12-17)  
**Date:** 2026-12-17  
**Owner / Approver:** Project Owner

## Context
In `WP-INV-01`, `StockCountService` previously captured `SnapshotOnHand` when a `StockCountSession` was created and later applied `varianceDelta = CountedOnHand - SnapshotOnHand` to live `InventoryItem.OnHand` during reconciliation. Any order fulfillment, manual adjustment, or restock occurring between session creation and physical counting was double-counted during reconciliation (e.g., `OnHand` 10 -> fulfillment -3 -> `7` -> physical count `7` -> `varianceDelta = 7 - 10 = -3` -> `7 + (-3) = 4`).

Additionally, `CreateSessionAsync` silently truncated at `.Take(200)` without coverage metadata, `ReconcileAndCompleteAsync` marked partially rejected sessions as `Completed`, and there was no per-item lock preventing concurrent mutations during an active physical count.

## Decision Drivers
- **Zero double-counting:** Baseline must be captured when physical observation of the item begins, not at session creation.
- **No store-wide freeze:** Live checkout, fulfillment, and unrelated catalog operations must continue for uncounted items.
- **Database-enforced concurrency:** Prevent lost updates and competing counts via SQL Server filtered unique indexes and `InventoryItem.RowVersion`.
- **Reserved stock safety:** Enforce `OnHand >= Reserved`; physical counts include reserved units still in the store's physical control and never mutate `Reserved`.
- **Multi-tenant isolation:** All locks, lines, and adjustments are strictly scoped to `StoreId`.

## Options Considered
1. **Option A — Store-Wide Inventory Freeze:** Block all inventory mutations across the store while a stock-count session is open. Rejected due to severe operational impact on live commerce.
2. **Option B — Un-locked Observation with Watermark Replay:** Allow concurrent mutations during physical counting and replay ledger deltas. Rejected because physical shelf counting cannot reliably separate units picked during the physical count itself without an item-level freeze.
3. **Option C (Selected) — Per-Item Count Lock + Frozen Book Quantity + Live Inventory Reconciliation:** Lock only the specific `InventoryItem` being physically counted using a short, renewable server-side lease (`BeginLineCount` -> `SubmitLineCount`), capture `ObservedOnHand`, `ObservedReserved`, `ObservedRowVersion`, and `CountObservedAtUtc` at observation start, enforce the lock across all `InventoryItem` mutation paths inside their transactions, release the lock on `SubmitLineCount`, and apply `CountedOnHand - ObservedOnHand` to live `InventoryItem.OnHand` during `Reconcile`.

## Decision
Implement **Per-Item Count Lock + Frozen Book Quantity + Live Inventory Reconciliation**:

1. **BeginLineCount:** Acquires an exclusive, short-lived server lease (15 minutes, renewable) on `(StoreId, ProductId, VariantId)`, recovers expired leases automatically, captures live `ObservedOnHand`, `ObservedReserved`, `ObservedRowVersion`, and server `CountObservedAtUtc`, and blocks all `OnHand`/`Reserved` mutations for that item until submitted, cancelled, or expired.
2. **SubmitLineCount:** Verifies lease ownership, non-expiration, and `InventoryItem.RowVersion == ObservedRowVersion`, records `CountedOnHand`, computes `VarianceAtCount = CountedOnHand - ObservedOnHand`, requires a `VarianceReasonCode` for non-zero variances, and releases the lease transactionally.
3. **Reconcile:** Applies approved `varianceDelta` to `CurrentLiveOnHand` (`CurrentLiveOnHand + ApprovedVariance`), preserving post-submission movements while enforcing `OnHand >= Reserved` and `InventoryItem.RowVersion`. Rejecting or leaving lines uncounted transitions the session to `CompletedWithExceptions` (requires rejection notes).
4. **Mutation Path Enforcement:** Every `InventoryItem` mutation path (`CheckoutService`, `OrderService`, `CustomerReturnService`, `MerchantCatalogService`) first acquires the same transaction-owned SQL Server application lock for `(StoreId, ProductId, VariantId)`, then checks the active count lease, and holds the lock through its write/commit. Stock-count lease transitions (`BeginLineCount`, `RenewLineCount`, `SubmitLineCount`, `CancelLineCount`, session cancellation, and reconciliation) acquire that same lock before changing lease or inventory state. Multi-item operations acquire locks in deterministic product/variant order.
5. **Coverage & Batching:** `MaxPerSession = 200` is retained with `TotalEligibleItems`, `IncludedItems`, `ExcludedItems` coverage metadata and stable cursor-based batching (`AfterInventoryItemId`).

## Consequences & Risks
- **Positive:** Eliminates pre-count double-counting, prevents during-count race conditions, preserves post-count live orders, and provides full auditability.
- **Negative / Operational:** Checked-out items or orders for a currently locked SKU receive `409 Conflict` for up to the 15-minute lease window (or until submitted/cancelled).
- **Residual Risks:**
  - If an operator abandons a physical count without cancelling, the item remains locked until the 15-minute lease expires (mitigated by explicit `CancelLineCount` and short lease TTL).
  - Existing legacy lines created prior to this migration without `ObservedOnHand` fall back to `SnapshotOnHand` only if migrated legacy data exists; new counts require `BeginLineCount`.

## Evidence & Verification
- `CODE:` `StockCountSession.cs`, `StockCountService.cs`, `InventoryCountLockGuard.cs`, `CheckoutService.cs`, `OrderService.cs`, `CustomerReturnService.cs`, `MerchantCatalogService.cs`, `MerchantEndpoints.cs`, `MerchantStockCountsSection.tsx`. SQL Server serialization uses transaction-owned `sp_getapplock` resources scoped to the tenant and item; lock timeouts fail closed.
- `TEST:` `RetailFlow.Domain.UnitTests`, `ReturnsAndStockCountSqlAndSecurityTests.cs` (including concurrent begin-count and mutation-vs-count-lock regressions). These SQL tests must pass in CI before the change is accepted.
- `STANDARD:`
  - Microsoft Dynamics 365 — Lock Items During Count: https://learn.microsoft.com/en-us/dynamics365/supply-chain/inventory/tasks/define-inventory-counting-processes
  - SAP S/4HANA — Freeze Book Inventory Balance: https://help.sap.com/docs/SAP_S4HANA_ON-PREMI-SE/91b21005dded4984bcccf4a69ae1300c/4561bd534f22b44ce10000000a174cb4.html
  - Odoo 18 — Count Products & Inventory Adjustments: https://www.odoo.com/documentation/18.0/applications/inventory_and_mrp/inventory/warehouses_storage/inventory_management/count_products.html
