# WP-MD-06 — Order Management Completeness & Fulfillment Operations

- **Branch:** `feature/wp-qa-01g-and-storefront-updates`
- **HEAD SHA:** `7bc42b3a96a8f4eaaf09a30e72cbd179cb35a20d`
- **Date:** `2026-12-15`
- **Verdict:** **`PARTIALLY VERIFIED`** *(Backend SQL Server integration tests, Domain unit tests, Vitest, TypeScript, ESLint, and Vite production build passed; live authenticated Playwright E2E and `WP-OV-10.10` `InventoryAdjustmentTests.Test4` Production-host TLS remain `BLOCKED` by environment constraints)*

---

## 1. Actual Order Domain State Machine

`Order.cs` and `OrderEnums.cs` maintain three independent dimensions:

1. **Commercial (`OrderStatus`):** `Pending` → `Confirmed` (`Confirm`), `Pending` → `Rejected` (`Reject`, releases reservations), `Pending | Confirmed` → `Cancelled` (`CancelByCustomer`, `CancelByMerchantOrTimeout`, releases/marks `ReturnPending`), `Confirmed` → `Completed` (when `CollectCodPayment` runs after `Delivered`/`PickedUp`).
2. **Fulfillment (`FulfillmentStatus`):**
   - Delivery: `Unfulfilled` → `Preparing` → `OutForDelivery` → `Delivered` (`AdvanceFulfillment`), or `OutForDelivery` → `Failed` (`RecordDeliveryFailure`), or `Failed` → `Preparing` (`RetryDelivery` with `Idempotency-Key` and `ResolveDeliveryCorrection`).
   - Pickup: `Unfulfilled` → `Preparing` → `ReadyForPickup` → `PickedUp` (`AdvanceFulfillment`).
   - Failed/In-transit Cancelled items await `ResolveInventoryDisposition` (`Restockable` / `Damaged` / `Lost`).
3. **Payment (`PaymentStatus`):** `Pending` (COD) → `Collected` (`CollectCodPayment`, idempotent/concurrency-guarded, commits inventory reservations + writes `OrderCommitted` `InventoryAdjustment` atomically), or `Voided` on rejection/cancellation.

---

## 2. Implemented Changes

### Backend & Application Contracts (`Zero Schema Migrations`)
- **`src/RetailFlow.Application/Orders/OrderContracts.cs`:**
  - Added `OrderStatusHistoryDto` (`Id`, `ActorRole`, `ActorDisplayName`, `FromOrderStatus`, `ToOrderStatus`, `FromFulfillmentStatus`, `ToFulfillmentStatus`, `Note`, `OccurredAtUtc`).
  - Extended `OrderDto` with `CustomerDisplayName` and `History`.
  - Added `GetMerchantOrderHistoryAsync` to `IOrderService`.
- **`src/RetailFlow.Infrastructure/Orders/OrderService.cs`:**
  - Updated `GetMerchantOrderByIdAsync` to `.Include(o => o.History)`, resolve `CustomerDisplayName` and `ActorDisplayName`s from `AspNetUsers` scoped by `StoreId == storeId` in a single batch query, and project chronological `OrderStatusHistoryDto` entries (bounded to `200`).
  - Implemented `GetMerchantOrderHistoryAsync(storeId, orderId, maxCount, ct)` querying `_dbContext.Set<OrderStatusHistory>()` ordered by `OccurredAtUtc`, `Id`.
- **`src/RetailFlow.Api/Merchant/MerchantEndpoints.cs`:**
  - Added `GET /api/stores/{slug}/merchant/orders/{orderId:guid}/history` inheriting `MerchantOwner` auth, `StoreResolutionEndpointFilter`, `TenantClaimMatchEndpointFilter`, and `SensitiveNoStoreCacheControl`.

### Frontend
- **`web/src/api/contracts.ts` & `web/src/api/endpoints/merchant.api.ts`:** Added `OrderStatusHistoryDto`, `customerDisplayName`, `history` on `OrderDto`, and `getOrderHistory`.
- **`web/src/features/merchant/components/orders/MerchantOrderPackingSlip.tsx` & `web/src/styles/features/merchant-workspace.css`:**
  - Created read-only printable Packing Slip rendered from persisted historical `OrderDto` snapshots (store slug, order number, creation date, fulfillment mode, recipient/destination, SKU/qty item table, and explicit `COD Amount Due upon Delivery` disclosure).
  - Added `@media print` CSS isolating `.rf-packing-slip-sheet` so dashboard/dialog chrome is excluded during `window.print()`, with full RTL/LTR support.
- **`web/src/features/merchant/components/orders/MerchantOrderDetailDialog.tsx`:**
  - Enhanced Order Header with `FulfillmentMode` badge, `Cash on Delivery (COD)` badge, `CustomerDisplayName`, and `Packing Slip` preview/print toggle.
  - Added explicit `COD Amount Due` / `COD Payment Status` breakdown.
  - Added chronological **Order History Timeline** displaying localized transition titles, actor role + display name (no raw GUIDs), server UTC timestamps, persisted notes, and an honest empty state for legacy orders without history.

---

## 3. Verification Evidence

- **SQL Server Integration (`tests/RetailFlow.Api.IntegrationTests/MerchantOrderDetailsAndHistorySqlIntegrationTests.cs`):** Verified `CustomerDisplayName`, historical `OrderItem` unit price preservation after product price edits, chronological `OrderStatusHistory` via both `GET /orders/{id}` and `GET /orders/{id}/history`, invalid transition rejection not appending history, **real concurrent `CollectCodPayment` race** (`1` `200 OK`, `1` `409/412`, exactly `1` `OrderCommitted` ledger entry), and Store B `404`/`403` tenant isolation.
- **Frontend Vitest (`web/src/features/merchant/components/orders/MerchantOrderDetailDialog.test.tsx`):** `15/15` files (`62/62` tests) passed, plus `tsc -b` (`0` errors), `eslint .` (`0` errors), and `vite build` (`1.70s`).
- **Remaining Blockers (`WP-OV-10.10` + E2E):** `InventoryAdjustmentTests.Test4` (Production-host TLS on LocalDB) and live authenticated Playwright E2E across 6 viewports remain `BLOCKED` by environment constraints.
