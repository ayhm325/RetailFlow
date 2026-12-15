# RetailFlow — Merchant Dashboard API and Data Traceability

- **Branch:** `feature/wp-qa-01g-and-storefront-updates`
- **HEAD Commit SHA:** `0db2d468ccd3ac24b111d3db5fb38d4a1f7c07b7` *(plus uncommitted working-tree changes)*
- **Investigation Date:** `2026-12-15`
- **Verification Status:** `VERIFIED IN SOURCE CODE`

---

## 1. Security & Tenancy Pipeline on All Merchant Endpoints

All 40 merchant endpoints in `src/RetailFlow.Api/Merchant/MerchantEndpoints.cs:L42-L47` are mounted under `/api/stores/{slug}/merchant` and enforce:
1. `.RequireAuthorization("MerchantOwner")`
2. `.WithSensitiveNoStoreCacheControl()`
3. `.AddEndpointFilter<StoreResolutionEndpointFilter>()` (resolves `StoreId` from `{slug}`)
4. `.AddEndpointFilter<TenantClaimMatchEndpointFilter>()` (enforces user's `store_id` claim matches resolved `StoreId`)
5. **Mutations:** Protected by same-origin CSRF (`X-CSRF: 1` + `Sec-Fetch-Site` / `Origin` check), and optimistic concurrency via `If-Match` ETag (`RowVersion` Base64) on orders, products, inventory, categories, brands, and delivery zones.

---

## 2. Frontend-to-Backend Data Mapping

| Page / Section | UI Component | Hook / Client Call (`merchantApi`) | HTTP Method | Endpoint (`/api/stores/{slug}/merchant...`) | DTO | Service | Entity / Query |
|---|---|---|---|---|---|---|---|
| Overview Analytics | `MerchantOverviewSection` | `useMerchantOverviewData` -> `getOverviewSummary` | `GET` | `/overview/summary?days={7\|30\|90}` | `MerchantOverviewSummaryDto` | `MerchantOverviewService.GetOverviewSummaryAsync` | `StoreSettings`, `Orders`, `OrderItems`, `Products`, `InventoryItems`, `ProductImages`, `Categories`, `Brands`, `DeliveryZones`, `AspNetUsers` |
| Overview Fallbacks | `MerchantOverviewSection` | `getProducts(1,5)`, `getOrders(1,5)`, `getCategories`, `getDeliveryZones`, `getCustomerCount` | `GET` | `/products`, `/orders`, `/categories`, `/delivery-zones`, `/customers/count` | `MerchantPagedProductsDto`, `PagedOrdersResponse`, etc. | `MerchantCatalogService`, `OrderService`, `MerchantStoreService` | Scoped by `StoreId` |
| Orders List | `MerchantOrdersSection` | `getOrders` / `searchOrders` | `GET` / `POST` | `/orders` / `/orders/search` | `PagedOrdersResponse` | `OrderService.GetMerchantOrdersAsync` | `Orders` (`MaxPageSize = 50`, UI uses `20`) |
| Order Details | `MerchantOrderDetailDialog` | `getOrderById` | `GET` | `/orders/{orderId}` | `OrderDto` | `OrderService.GetMerchantOrderByIdAsync` | `Orders` + `Items` + `FulfillmentAttempts` + `FulfillmentAttemptItems` |
| Confirm Order | `MerchantOrderActions` | `confirmOrder` (`If-Match`) | `POST` | `/orders/{orderId}/confirm` | `OrderDto` | `OrderService.ConfirmOrderAsync` | `Order` (`RowVersion`) |
| Reject Order | `MerchantOrderMutationDialogs` | `rejectOrder` (`If-Match`) | `POST` | `/orders/{orderId}/reject` | `OrderDto` | `OrderService.RejectOrderAsync` | `Order` + releases `InventoryItem.Reserved` |
| Advance / Fail Fulfillment | `MerchantOrderActions` / `MutationDialogs` | `advanceFulfillment` (`If-Match`) | `POST` | `/orders/{orderId}/fulfillment` | `OrderDto` | `OrderService.AdvanceFulfillmentAsync` | `Order` + `FulfillmentAttempt` |
| Collect COD | `MerchantOrderActions` | `collectPayment` (`If-Match`) | `POST` | `/orders/{orderId}/collect-payment` | `OrderDto` | `OrderService.CollectCodPaymentAsync` | `Order` (`PaymentStatus = Collected`, `OrderStatus = Completed`) |
| Update Destination | `MerchantOrderRecoveryPanel` | `updateDeliveryDestination` (`If-Match`) | `PUT` | `/orders/{orderId}/delivery/destination` | `OrderDto` | `OrderService.UpdateDeliveryDestinationAsync` | `Order` + `DeliveryZones` |
| Resolve Correction | `MerchantOrderRecoveryPanel` | `resolveDeliveryCorrection` (`If-Match`) | `POST` | `/orders/{orderId}/delivery/correction` | `OrderDto` | `OrderService.ResolveDeliveryCorrectionAsync` | `FulfillmentAttempt` |
| Retry Delivery | `MerchantOrderRecoveryPanel` | `retryDelivery` (`If-Match`, `Idempotency-Key`) | `POST` | `/orders/{orderId}/delivery/retry` | `OrderDto` | `OrderService.RetryDeliveryAsync` | `FulfillmentAttempt` (max 3) |
| Merchant Cancel | `MerchantOrderRecoveryPanel` | `cancelOrderByMerchant` (`If-Match`) | `POST` | `/orders/{orderId}/cancel` | `OrderDto` | `OrderService.CancelByMerchantAsync` | `Order` + `FulfillmentAttempt` + `InventoryItem` |
| Inventory Disposition | `MerchantOrderRecoveryPanel` | `resolveInventoryDisposition` (`If-Match`) | `POST` | `/orders/{orderId}/inventory-disposition/resolve` | `OrderDto` | `OrderService.ResolveInventoryDispositionAsync` | `FulfillmentAttemptItem` + `InventoryAdjustment` + `InventoryItem` |
| Products List | `MerchantProductsSection` | `getProducts` | `GET` | `/products` | `MerchantPagedProductsDto` | `MerchantCatalogService.GetProductsAsync` | `Products` + `InventoryItem` + `Specifications` (`MaxPageSize = 50`, UI uses `20`) |
| Create / Update Product | `MerchantProductFormDialog` | `createProduct` / `updateProduct` (`If-Match`) | `POST` / `PUT` | `/products` / `/products/{id}` | `MerchantProductDto` | `MerchantCatalogService.CreateProductAsync` / `UpdateProductAsync` | `Product`, `InventoryItem`, `ProductSpecification` |
| Publish / Draft / Archive | `MerchantProductActions` / `ArchiveDialog` | `publishProduct` / `moveProductToDraft` / `archiveProduct` (`If-Match`) | `POST` | `/products/{id}/publish` \| `move-to-draft` \| `archive` | `204 No Content` | `MerchantCatalogService` | `Product` (`RowVersion`) |
| Set Inventory | `MerchantProductInventoryAndArchiveDialogs` | `setInventory` (`If-Match`) | `PUT` | `/products/{id}/inventory` | `204 No Content` | `MerchantCatalogService.SetInventoryOnHandAsync` | `InventoryItem` (`OnHand >= Reserved`, `RowVersion`) |
| Product Media | `ProductMediaDialog` | `getProductImages` / `addProductImage` / `removeProductImage` | `GET`/`POST`/`DELETE` | `/products/{id}/images` | `MerchantProductImageDto` | `MerchantCatalogService` | `ProductImage` |
| Categories | `MerchantCategoriesSection` | `getCategories`, `createCategory`, `updateCategory` (`If-Match`) | `GET`/`POST`/`PUT` | `/categories` / `/categories/{id}` | `MerchantCategoryDto` | `MerchantCatalogService` | `Category` (`RowVersion`) |
| Brands | `MerchantBrandsSection` / `ProductFormDialog` | `getBrands`, `createBrand`, `updateBrand` (`If-Match`) | `GET`/`POST`/`PUT` | `/brands` / `/brands/{id}` | `MerchantBrandDto` | `MerchantCatalogService` | `Brand` (`RowVersion`) |
| Delivery Zones | `MerchantDeliveryZonesSection` | `getDeliveryZones`, `createDeliveryZone`, `updateDeliveryZone` (`If-Match`) | `GET`/`POST`/`PUT` | `/delivery-zones` / `/delivery-zones/{id}` | `MerchantDeliveryZoneDto` | `MerchantStoreService` | `DeliveryZone` (`RowVersion`) |
| Store Settings | `MerchantSettingsSection` | `updateBranding`, `updateAddresses`, `updateFulfillmentOptions`, `updateBadgePolicy` | `PUT` | `/branding`, `/addresses`, `/fulfillment-options`, `/badge-policy` | `204 No Content` | `MerchantStoreService` | `Store`, `StoreSettings` |

---

## 3. Verified Backend Metric Calculations (`MerchantOverviewService.cs`)

| Metric | Exact Calculation (`MerchantOverviewService.cs`) | Business Definition Accuracy & Caveats |
|---|---|---|
| `PeriodSalesAmount` | Sum of `Order.Total` where `OrderStatus == Completed \|\| OrderStatus == Confirmed` and `CreatedAtUtc` falls in `[periodStartLocal .. todayLocal]` (converted to store `TimeZoneId`). | Includes `Confirmed` (not yet delivered/collected) orders as sales; excludes `Pending`, `Cancelled`, `Rejected`. |
| `SalesTrendPercent` | `ComputeTrendPercent(periodSalesAmount, previousPeriodSalesAmount)`: if `previous <= 0`, returns `100` when `current > 0` else `null`; otherwise `Math.Round(((current - previous) / previous) * 100, 1)`. | Accurate period-over-period delta for `Confirmed \| Completed` orders. |
| `PeriodOrdersCount` / `OrdersTrendPercent` | Count of orders in current/previous window where `OrderStatus != Cancelled && OrderStatus != Rejected` (includes `Pending`). | **UI Mismatch:** `MerchantOverviewSection` displays all-time `operational.totalOrders` on the KPI card alongside `ordersTrendPercent`. |
| `ConfirmedUnpaidCodExposure` | Sum of `Order.Total` across **all-time** orders where `OrderStatus == Confirmed && PaymentStatus == Pending`. | Accurate open COD exposure, though placed inside `MerchantPeriodMetricsDto` despite being all-time. |
| `OutOfStockCount` / `LowStockCount` | Non-archived products where `(OnHand - Reserved) <= 0` (out of stock) or `1..5` (low stock; `LowStockThreshold = 5` hardcoded). | Consistent with `MerchantCatalogService.GetProductsAsync` availability filter. |
| `TopProducts` | All-time `OrderItems` from orders where `OrderStatus != Cancelled && OrderStatus != Rejected`, grouped by `(ProductId, ProductName, Sku)`, ordered by `UnitsSold DESC, Revenue DESC`, top 5. | Includes `Pending` orders; not scoped to the selected `7d/30d/90d` period. |

---

## 4. API Support Exists — UI Not Wired

- `GET /categories/{categoryId}` and `GET /delivery-zones/{zoneId}`: Defined in `merchant.api.ts` and `MerchantEndpoints.cs`, not called by UI.
- `GET /products`: Backend supports `brandId` and `hasReservations` query params (`MerchantEndpoints.cs:L435,L437`); UI has no Brand or Reservations filter controls.
- `GET /orders` & `POST /orders/search`: Backend supports `paymentStatus`, `fromUtc`, and `toUtc` (`MerchantEndpoints.cs:L602-L606`); UI has no Payment Status or Date Range filter controls, and ignores `?paymentStatus=` in URL params.
