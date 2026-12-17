# WP-MD-12 — Operational Reports Center Implementation Record

- **Work Package:** `WP-MD-12` (`P1`, Dependencies: `WP-MD-00`, `DEC-010`)
- **Date:** `2026-12-16`
- **Decision Governance:** `DEC-010` remains `PENDING OWNER APPROVAL`. Only approved operational metrics (`Confirmed Product Sales`, `Confirmed Orders`, `Average Order Value`, `COD Collected`, `Confirmed Unpaid COD Exposure`, `Order Pipeline`, and `Inventory Snapshot / Movements`) are implemented; `Net Sales`, `RPT-004` async exports, `RPT-005` post-reconciliation, `RPT-006`, `RPT-007`, and `RPT-008` remain deferred.

## 1. Metric Dictionary (Aligned with `MerchantOverviewService`)
- **`ConfirmedProductSales`:** Sum of `OrderItem.UnitPrice * OrderItem.Quantity` for orders in `StoreId` where `OrderStatus in {Confirmed, Completed}`, grouped by `Order.CreatedAtUtc` converted to `StoreSettings.TimeZoneId`. Explicitly excludes `DeliveryFee`.
- **`AverageOrderValue`:** `ConfirmedProductSales / ConfirmedOrders` rounded to store currency `MinorUnit`.
- **`CodCollectedAmount` vs `ConfirmedUnpaidCodExposure`:** Strictly separated by `PaymentStatus == Collected` vs `OrderStatus == Confirmed && PaymentStatus == Pending` (never labeling unpaid totals as collected revenue).
- **`InventorySnapshot` & `MovementSummary`:** Variant-aware `OnHand`/`Reserved`/`SellableAvailable` counts + `InventoryAdjustments` grouped server-side by `OperationType` (`OnHandDelta`).

## 2. Backend API (`GET /api/stores/{slug}/merchant/reports/*`)
- `GET /reports/sales?preset=last7|last30|last90|custom&fromDate=&toDate=&compare=previous|none`
- `GET /reports/orders?preset=...`
- `GET /reports/inventory?preset=...`
- Protected by `MerchantOwner`, `StoreResolutionEndpointFilter`, `TenantClaimMatchEndpointFilter`, and bounded range validation (`<= 366` days, `FromDate <= ToDate` -> `400` on invalid input).

## 3. Frontend (`MerchantReportsSection.tsx`)
- Integrated at `/s/{slug}/merchant/reports` with Sales, Orders, and Inventory tabs, date presets + custom range, period comparison, loading/empty/error+retry states, and full AR RTL / EN LTR support.
