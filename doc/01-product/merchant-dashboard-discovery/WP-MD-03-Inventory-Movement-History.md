# WP-MD-03 — Inventory Movement History & Operational Audit

- **Branch:** `feature/wp-qa-01g-and-storefront-updates`
- **HEAD Commit SHA:** `7bc42b3a96a8f4eaaf09a30e72cbd179cb35a20d`
- **Implementation Date:** `2026-12-15`
- **Verdict:** **`PARTIALLY VERIFIED`** *(Backend SQL integration, Domain unit tests, Vitest, TypeScript, ESLint, and Vite build passed; live authenticated Playwright E2E remains `BLOCKED` by environment)*

---

## 1. Inventory Ledger Assessment
- **Existing Entity (`InventoryAdjustment.cs`):** Persists `Id`, `StoreId`, `ProductId`, `OrderId` (nullable), `OrderItemId` (nullable), `FulfillmentAttemptItemId` (nullable), `OperationType` (`1..6`), `OnHandDelta`, `ReservedDelta`, `ReasonCode` (`DeliveryFailureReasonCode?`), `ActorUserId` (nullable), `OccurredAtUtc`, `Note`.
- **Operation Type Semantics:**
  - `WriteOffDamaged (1)` & `WriteOffLost (2)`: `OnHandDelta < 0`, `ReservedDelta == OnHandDelta`, `OrderId` & `OrderItemId` required.
  - `InitialStock (3)` & `ManualIncrease (4)`: `OnHandDelta > 0`, `ReservedDelta == 0`, `OrderId` & `OrderItemId` null.
  - `ManualDecrease (5)`: `OnHandDelta < 0`, `ReservedDelta == 0`, `OrderId` & `OrderItemId` null.
  - `OrderCommitted (6)`: `OnHandDelta < 0`, `ReservedDelta == OnHandDelta`, `OrderId` & `OrderItemId` required (written atomically on COD collection).
- **Completeness & Historical Limitation:** All physical `OnHand` mutation paths (`CreateProductAsync`, `SetInventoryOnHandAsync`, `CommitOrderReservationsAsync`, `ResolveInventoryDispositionAsync`) atomically persist `InventoryAdjustment` rows. Reservation-only operations (`Reserve`, `Release`) modify `Reserved` only and are intentionally excluded. Legacy records created prior to migration `20261214224634_AddInventoryLedgerAndLowStockThreshold` only recorded write-offs; no historical entries were fabricated.

---

## 2. Backend Implementation
- **Endpoint:** `GET /api/stores/{slug}/merchant/inventory/movements` (`MerchantEndpoints.cs`)
  - Protected by `MerchantOwner`, TOTP MFA, `StoreResolutionEndpointFilter`, `TenantClaimMatchEndpointFilter`, and `SensitiveNoStoreCacheControl`.
- **Query Contract (`MerchantInventoryMovementFilter` / `MerchantPagedInventoryMovementsDto`):**
  - Supports `productId`, `operationType`, `orderId`, `fromUtc` (`>=`), `toUtc` (`<`), `q` (product name, SKU, or order number), `page`, `pageSize` (clamped `1..50`).
- **Query Strategy & Indexes:**
  - Filtered in SQL before `CountAsync` and `.OrderByDescending(ia => ia.OccurredAtUtc).ThenByDescending(ia => ia.Id).Skip(...).Take(...)`.
  - Uses existing `IX_InventoryAdjustments_StoreId_OccurredAtUtc` index; zero database migrations required.
  - Safely projects `ActorDisplayName` from store-scoped `AspNetUsers` (`u.StoreId == storeId`), `ProductName`/`Sku`/`ProductArchived` from `Products` (`p.StoreId == storeId`), and `OrderNumber` from `Orders` (`o.StoreId == storeId`).

---

## 3. Frontend Implementation
- **Route & Navigation:** `/s/{slug}/merchant/inventory-movements` (`MerchantDashboardPage.tsx`, `MerchantSidebar` item `Inventory Movements` / `حركات المخزون`).
- **Component (`MerchantInventoryMovementsSection.tsx`):**
  - Contextual disclosure banner explaining physical `OnHand` movements vs reservations.
  - Filters: search (`q`), product selector, operation type selector, store-local `fromDate`/`toDate` (converted via store `TimeZoneId` in `merchant-filters.ts`), Clear button, and canonical URL + `popstate` sync.
  - Desktop `<Table>` + mobile cards, bounded pagination, read-only Movement Details dialog, and direct `MerchantOrderDetailDialog` access on related order click.
  - Loading skeleton, distinct empty-history vs empty-filtered states, and `SectionErrorState` with Retry.

---

## 4. Verification & Remaining Blockers
- **SQL Server (`MSSQLLocalDB`):** `MerchantInventoryMovementsSqlIntegrationTests` + `MerchantOverview` passed; `RetailFlow.Domain.UnitTests` (`71/71`) passed.
- **Frontend:** `tsc -b` passed, `eslint .` passed, `vitest run --run src/features/merchant` (`54/54` across 12 files, including `MerchantInventoryMovementsSection.test.tsx`) passed, `vite build` (`2.26s`) passed, `git diff --check` passed.
- **Remaining Blockers:** Live authenticated **Playwright E2E** across the 6 planned viewports remains `BLOCKED` (env vars unset / no running Product Host); `InventoryAdjustmentTests.Test4` Production-host TLS remains `BLOCKED` on LocalDB.
