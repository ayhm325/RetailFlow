# RetailFlow — Merchant Dashboard Operational Monitoring & Alerts Audit

- **Branch:** `feature/wp-qa-01g-and-storefront-updates`
- **HEAD Commit SHA:** `0db2d468ccd3ac24b111d3db5fb38d4a1f7c07b7` *(plus uncommitted working-tree changes)*
- **Investigation Date:** `2026-12-15`
- **Verification Status:** `VERIFIED IN SOURCE CODE`

---

## 1. Classification of Monitoring Capabilities

RetailFlow's Merchant Dashboard currently provides **pull-based, on-load operational visibility** (counters and action lists computed when Overview or Settings loads). It does **not** implement push notifications, background alert rules, email/SMS merchant alerts, or configurable thresholds.

| Monitoring Area | Condition / Trigger | Data Source | Threshold | Severity | Display Location | Merchant Action | Status |
|---|---|---|---|---|---|---|---|
| Pending Orders | `operational.pendingCount > 0` (or pending in latest 5 orders fallback) | `MerchantOverviewService` / `ordersSlice` | `> 0` (fixed) | Warning | Overview -> `Action Required` list & `Active Fulfillment` card | Click `Review Orders` -> `/orders?orderStatus=1` | `VERIFIED IN SOURCE CODE` |
| Orders Awaiting Prep/Dispatch | `confirmedUnfulfilledCount + preparingCount > 0` | `MerchantOverviewService` | `> 0` (fixed) | Info | Overview -> `Action Required` list | Click `Prepare` -> `/orders?orderStatus=2` | `VERIFIED IN SOURCE CODE` |
| Failed Deliveries | `operational.failedDeliveryCount > 0` (or failed in latest 5 orders fallback) | `MerchantOverviewService` / `ordersSlice` | `> 0` (fixed) | Critical | Overview -> `Action Required` list & Donut | Click `Resolve` -> `/orders?fulfillmentStatus=7` | `VERIFIED IN SOURCE CODE` |
| Low & Out-of-Stock Products | Non-archived product `(OnHand - Reserved) <= 5` | `MerchantOverviewService` (`LowStockThreshold = 5`) | `<= 5` (hardcoded in backend & UI label) | Warning | Overview -> `Action Required` list & `Total Products` card | Click `Review Stock` -> `/products?availabilityStatus=3` | `VERIFIED IN SOURCE CODE` |
| Delivery Enabled Without Zones | `deliveryEnabled && enabledZonesCount === 0` | `store` + `zonesSlice` / `getDeliveryZones` | `0` active zones (fixed) | Warning | Overview -> `Action Required`; Settings -> Top Alert Banner & Checklist | Click `Configure Zones` / `Manage Delivery Zones` -> `/zones` | `VERIFIED IN SOURCE CODE` |
| Empty Product Catalog | `productsSlice.totalCount === 0` (or `publishedCount === 0` in Settings) | `productsSlice` / `getProducts(Published)` | `0` products (fixed) | Warning | Overview -> `Action Required`; Settings -> Checklist | Click `Add Product` / `Manage Products` -> `/products` | `VERIFIED IN SOURCE CODE` |
| Store Setup Readiness | Missing store name, public address, or both delivery & pickup disabled | `MerchantSettingsSection` (`checklistItems`) | Boolean / presence check | Incomplete / Attention | Settings -> `Store Setup Checklist` | Focus input or navigate to section | `VERIFIED IN SOURCE CODE` |
| Unpaid COD Exposure | `OrderStatus == Confirmed && PaymentStatus == Pending` | `MerchantOverviewService` (`confirmedUnpaidCodExposure`) | None (informational display only) | None | Overview -> Directory Bar (`Unpaid COD Exposure`) & Donut (`Awaiting COD` if >0) | Informational; Donut links to `/orders?orderStatus=2&paymentStatus=1` *(broken filter)* | `VERIFIED IN SOURCE CODE` *(Display without automated alert)* |
| Concurrency Conflicts (`409`) | `If-Match` ETag mismatch on mutation | API error response (`409`) | Exact `RowVersion` mismatch | Warning | `ConcurrencyConflictBanner` on Orders, Products, Categories, Brands, Zones | Dismiss or `Refresh Now` | `VERIFIED IN SOURCE CODE` |

---

## 2. Monitoring Gaps (`NOT FOUND AFTER INVESTIGATION`)

1. **Delayed / SLA-Breached Orders:** No age/SLA tracking on `Pending`, `Preparing`, or `OutForDelivery` orders (e.g., orders pending > X hours).
2. **Stale / Expiring Inventory Reservations:** `MaintenanceBackgroundService` releases expired reservations in the backend, but the Merchant Dashboard has no visibility into expiring reservations or pending return dispositions queue (`ReturnPending` / `PartiallyResolved`) outside opening individual orders.
3. **Delivery Attempt Cap Approaching:** No list-level alert when an order has 2/3 failed attempts or requires address correction (`RequiresCorrection`).
4. **Configurable Low-Stock Thresholds:** `LowStockThreshold = 5` is hardcoded in `MerchantOverviewService.cs:L12` and `MerchantCatalogService.cs:L192`; no per-store or per-product threshold exists.
5. **COD Aging / Settlement Alerts:** No alert for orders `Delivered` or `PickedUp` with `PaymentStatus == Pending` for > X days.
6. **Real-Time / Polling Refresh:** All views require manual `Refresh` or page navigation; no WebSocket, SSE, or polling exists.
7. **Audit Log & Operational Error Visibility:** Backend logs `RetailFlow.Audit.Merchant` events, but merchants have no UI to inspect order/inventory/settings change history.
