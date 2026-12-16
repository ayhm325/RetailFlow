# RetailFlow — Merchant Dashboard Complete Page-by-Page Content Inventory

- **Branch:** `feature/wp-qa-01g-and-storefront-updates`
- **HEAD Commit SHA:** `0db2d468ccd3ac24b111d3db5fb38d4a1f7c07b7` *(plus uncommitted working-tree changes)*
- **Investigation Date:** `2026-12-15`
- **Verification Status:** `VERIFIED IN SOURCE CODE` (Runtime screenshots/browser verification: `UNABLE TO VERIFY` in read-only sandbox).

---

## Global Merchant Shell (`AppShell`, `AppHeader`, `MerchantDashboardPage`, `MerchantSidebar`)

- **Entry & Guards (`MerchantDashboardPage.tsx:L80-L213`):**
  1. `authStatus === 'mfa-enrollment-required' | 'mfa-verification-required'` -> renders MFA gate card with `Complete MFA Now` / `إكمال التحقق الآن` button -> `/s/:slug/auth`.
  2. `sessionLoading && !user` -> renders skeleton grid (`1` header + `4` KPI skeletons).
  3. `!user` -> renders Sign In card -> `/s/:slug/auth`.
  4. `user.role !== AppRole.MerchantOwner` -> renders `Forbidden Access (403)` card with `Back to Storefront` -> `/s/:slug`.
- **Top Header (`AppHeader.tsx:L431-L491`):** Store logo/icon, store name (`store?.storeName ?? 'RetailFlow'`), `Merchant` pill, `Catalog` (`/s/:slug`), `Merchant` (`/s/:slug/merchant`), `#btnLang` (`AR`/`EN` toggle), `Sign out` (`onLogout`).
- **Sidebar (`MerchantSidebar.tsx:L177-L306`):** Store `brandName`, collapse/expand button (`44x44px`), 7 nav links (`Overview`, `Orders`, `Products`, `Categories`, `Brands`, `Delivery Zones`, `Store Settings`), and `footerCard` (`Live Storefront` + `Open Storefront` -> `/s/:slug`).

---

## Page 1: Overview (`overview`)

### 1.1 Page Identity
- **Route:** `/s/:slug/merchant/overview` (and `/s/:slug/merchant`)
- **Component:** `MerchantOverviewSection` (`web/src/features/merchant/components/MerchantOverviewSection.tsx:L55-L887`)
- **Child Components:** `MerchantSalesAreaChart`, `MerchantOrderDonutChart`, `MerchantEmptyState`, `MerchantStatusBadge`
- **Hooks:** `useMerchantOverviewData(slug)` (`web/src/features/merchant/hooks/useMerchantOverviewData.ts:L49-L310`)
- **View-Model:** `buildMerchantOverviewViewModel` (`web/src/features/merchant/view-models/merchant-overview.view-model.ts:L21-L101`)
- **Backend Endpoints:** `GET /overview/summary?days=7|30|90`, `GET /products?page=1&pageSize=5`, `GET /orders?page=1&pageSize=5`, `GET /categories`, `GET /delivery-zones`, `GET /customers/count`

### 1.2 Header and Page Controls (`MerchantOverviewSection.tsx:L303-L389`)
- **Eyebrow:** `Merchant Command Center` / `لوحة تحكم التاجر`
- **Badges:** Store Type (`Physical & Online` / `Online-Only`), Delivery (`Delivery On`/`Off`), Pickup (`Pickup On`/`Off`)
- **Title (`<h1>`):** `Welcome, {storeName}` / `مرحباً، {storeName}`
- **Subtitle:** `Live summary of your store performance, sales momentum, and active fulfillment queues.`
- **Period Selector (`role="group"`):** `7d`, `30d` (default), `90d` (`7 يوم`, `30 يوم`, `90 يوم`)
- **Action Button:** `Refresh Summary` / `تحديث الملخص` (`refreshAll()`)

### 1.3 KPI Cards and Summary Metrics (`MerchantOverviewSection.tsx:L392-L597`)

| Display Name (EN / AR) | Displayed Value | Description / Supporting Text | Comparison & Trend | Formula (Verified) | Data Source | Click Behavior | Status |
|---|---|---|---|---|---|---|---|
| Total Sales / إجمالي المبيعات | `summary.periodMetrics.periodSalesAmount` *(Note: `formatMoneyAmount` args swapped L405)* | None (trend badge only) | `salesTrendPercent` (`+X%` / `-X%` / `Current period`) | Sum of `Order.Total` for `Confirmed \| Completed` in `[periodStartLocal..todayLocal]` | `GET /overview/summary` | None | `VERIFIED IN SOURCE CODE` |
| Total Orders / الطلبات | `summary.operational.totalOrders ?? ordersSlice.data.totalCount ?? 0` | None (trend badge only) | `ordersTrendPercent` *(Mismatch: KPI is all-time; trend is period non-cancelled/rejected)* | Count of all `Orders` for `StoreId` | `GET /overview/summary` + fallback `GET /orders` | None | `VERIFIED IN SOURCE CODE` |
| Total Products / المنتجات | `summary.inventory.totalProducts ?? productsSlice.data.totalCount ?? 0` | `{published} published • {outOfStock} out of stock` | None | Count of all `Products` for `StoreId` | `GET /overview/summary` + fallback `GET /products` | None | `VERIFIED IN SOURCE CODE` |
| Active Fulfillment / قيد التوصيل والتجهيز | `outForDeliveryCount + readyForPickupCount + preparingCount` | `{pendingCount} awaiting confirmation` | None | Sum of 3 in-flight `FulfillmentStatus` counts | `GET /overview/summary` | None | `VERIFIED IN SOURCE CODE` |
| Registered Customers / العملاء المسجلون | `directory.registeredCustomersCount ?? customersSlice.data.registeredCustomers ?? 0` | None | None | Count of `AspNetUsers` with `StoreId` | `GET /overview/summary` + fallback `GET /customers/count` | None | `VERIFIED IN SOURCE CODE` |
| Active Categories / التصنيفات النشطة | `directory.activeCategoriesCount ?? activeCategoriesCount` | None | None | Count of `Categories` where `IsActive == true` | `GET /overview/summary` + fallback `GET /categories` | None | `VERIFIED IN SOURCE CODE` |
| Delivery Zones / مناطق التوصيل | `directory.totalDeliveryZonesCount ?? zonesSlice.data.length ?? enabledZonesCount` | None | None | Count of all `DeliveryZones` (enabled + disabled) | `GET /overview/summary` + fallback `GET /delivery-zones` | None | `VERIFIED IN SOURCE CODE` |
| Unpaid COD Exposure / ذمم COD غير المحصلة | `periodMetrics.confirmedUnpaidCodExposure` *(Note: `formatMoneyAmount` args swapped L586)* | None | None | Sum of `Order.Total` where `OrderStatus == Confirmed && PaymentStatus == Pending` (all-time) | `GET /overview/summary` | None | `VERIFIED IN SOURCE CODE` |

### 1.4 Charts and Visualizations
1. **Sales Over Last {7|30|90} Days** (`MerchantSalesAreaChart.tsx:L19-L221`):
   - **Type:** Custom SVG smooth cubic-Bezier area/line chart (`640x240` viewBox).
   - **Axes:** X = `date` (`yyyy-MM-dd`, ~5 ticks); Y = `salesAmount` (0 to `ceil(max * 1.15)`, 5 ticks).
   - **Interactivity:** Hovering invisible `r=14` circles updates top summary pill (`date • ordersCount orders` + `salesAmount`); defaults to latest day. *(No keyboard/focus support on SVG points).*
   - **States:** Loading skeleton (`h-56`), error alert with `Retry`, empty state when all points have `salesAmount === 0 && ordersCount === 0`.
2. **Order Status Distribution** (`MerchantOrderDonutChart.tsx:L24-L118`):
   - **Type:** Custom SVG ring donut (`168x168`) + interactive legend list.
   - **Segments:** `Pending Confirmation`, `Confirmed (Unfulfilled)`, `Preparing`, `In Transit / Ready`, `Awaiting COD` (if >0), `Failed Delivery` (if >0), `Completed`, `Cancelled / Rejected` (if >0).
   - **Interactivity:** Clicking any arc or legend button navigates to `/orders?...` with query filters. *(Note: `Awaiting COD` links to `?orderStatus=2&paymentStatus=1`, but `MerchantOrdersSection` does not read `paymentStatus`).*

### 1.5 Lists, Tables, and Action Cards
- **Top Selling Products (`L670-L736`):** Top 5 by `UnitsSold DESC, Revenue DESC` (all-time, excluding Cancelled/Rejected). Shows image/placeholder, `productName`, `{unitsSold} sold`, `revenue`, and `View all products` button -> `/products`.
- **Latest Orders (`L739-L820`):** Table of 5 latest orders (`Order #`, `Mode`, `Total`, `Status` [order + fulfillment badges]). Clicking any row navigates to `/orders` (not directly to the order detail dialog).
- **Action Required / مهام اليوم (`L823-L883`):** Action items from `summary` (`pendingCount`, `confirmedUnfulfilledCount + preparingCount`, `failedDeliveryCount`, `outOfStockCount + lowStockCount`) merged with `actionItems` (`no-active-zones`, `empty-catalog`). Each item has an action button linking to `/orders`, `/products`, or `/zones`.

---

## Page 2: Orders (`orders`)

### 2.1 Page Identity
- **Route:** `/s/:slug/merchant/orders`
- **Component:** `MerchantOrdersSection` (`web/src/features/merchant/components/MerchantOrdersSection.tsx:L56-L873`)
- **Child Components:** `MerchantPageHeader`, `MerchantOrderActions`, `MerchantOrderDetailDialog`, `MerchantOrderMutationDialogs`, `MerchantOrderRecoveryPanel`, `MerchantEmptyState`, `MerchantStatusBadge`, `ConcurrencyConflictBanner`, `OperationNoticeBanner`, `SectionErrorState`
- **Backend Endpoints:** `GET /orders`, `POST /orders/search`, `GET /orders/{id}`, `POST /orders/{id}/confirm`, `POST /orders/{id}/reject`, `POST /orders/{id}/fulfillment`, `POST /orders/{id}/collect-payment`, `PUT /orders/{id}/delivery/destination`, `POST /orders/{id}/delivery/correction`, `POST /orders/{id}/delivery/retry`, `POST /orders/{id}/cancel`, `POST /orders/{id}/inventory-disposition/resolve`

### 2.2 Header and Controls (`L480-L603`)
- **Eyebrow / Title:** `Sales & Operations` / `Order Management` (`إدارة الطلبات`)
- **Header Actions:** Total orders badge (`{totalCount} total orders`), `Refresh` button.
- **Filter Bar:** Search form (`Search by order # or customer phone...`, submits on Enter), `Order Status` select (`all`, `Pending`, `Confirmed`, `Completed`, `Cancelled`, `Rejected`), `Fulfillment Status` select (`all`, `Unfulfilled`, `Preparing`, `OutForDelivery`, `ReadyForPickup`, `Delivered`, `PickedUp`, `Failed`), `Fulfillment Mode` select (`all`, `Delivery`, `Pickup`), `Clear` button (when filters active).

### 2.3 Table / Mobile Cards (`L638-L803`)
- **Desktop Table Columns (7):** `Order #` | `Date & Customer` (createdAt + 8-char customerId prefix) | `Fulfillment Mode` (+ `deliveryZoneName`) | `Order Status` (+ `reservationSummary` text) | `Fulfillment & Payment` (2 badges) | `Total` | `Actions`
- **Mobile Cards (`<768px`):** Order #, createdAt, Total, 4 badges (order, fulfillment, payment, mode), 8-char customer ref, and action buttons.
- **Pagination:** Server-side `20/page`; Previous/Next buttons when `totalPages > 1`. No sorting or bulk actions.

### 2.4 Forms, Dialogs & Interactions
1. **Inline Row Actions (`MerchantOrderActions.tsx`):**
   - `Pending`: `Confirm` (`If-Match`), `Reject` (opens Reject dialog).
   - `Confirmed`: Next primary step (`Start Preparing` -> `Dispatch Delivery`/`Ready for Pickup` -> `Mark Delivered`/`Mark Picked Up`), `Mark Failed` (when Delivery & OutForDelivery, opens Fail dialog), `Collect COD` (when Payment Pending & Delivered/PickedUp).
   - Always: `Details` (opens `MerchantOrderDetailDialog` and fetches `GET /orders/{id}`).
2. **Reject Pending Order Dialog (`MerchantOrderMutationDialogs.tsx:L75-L161`):** Required `reason` (max 500 chars, live counter). `Confirm Rejection` -> `POST /reject` with `If-Match`.
3. **Record Delivery Failure Dialog (`L163-L263`):** Required `failureReasonCode` select (`DELIVERY_FAILURE_REASON_OPTIONS`), optional `failureNote` (max 500 chars). `Confirm Failure` -> `POST /fulfillment` (`NextStatus = Failed`) with `If-Match`.
4. **Order Details Dialog (`MerchantOrderDetailDialog.tsx:L31-L324`):** Displays 4 status cards, customer phone (`tel:` link), zone, address, cancellation/rejection reason, line items (name, SKU, qty × unitPrice, reservation badge, lineTotal), subtotal/deliveryFee/total, fulfillment attempts timeline, and `MerchantOrderRecoveryPanel`.
5. **Exception & Recovery Panel (`MerchantOrderRecoveryPanel.tsx:L74-L686`):**
   - **Update Delivery Destination:** Zone select (enabled zones) + address input -> `PUT /delivery/destination` (`If-Match`).
   - **Resolve Delivery Correction:** Required `resolutionNote` -> `POST /delivery/correction` (`If-Match`).
   - **Retry Delivery:** Optional `retryNote`, confirmation dialog -> `POST /delivery/retry` (`If-Match` + `Idempotency-Key: crypto.randomUUID()`). Blocked if `NonRecoverable`, unresolved correction, `attemptCount >= 3`, non-active reservations, or active attempt exists.
   - **Inventory Disposition:** Per-item `Restockable` / `Damaged` / `Lost` select + optional note -> `POST /inventory-disposition/resolve` (`If-Match`).
   - **Cancel Order (Merchant):** Required `cancelReason` + confirmation dialog -> `POST /cancel` (`If-Match`).

---

## Page 3: Products (`products`)

### 3.1 Page Identity
- **Route:** `/s/:slug/merchant/products`
- **Component:** `MerchantProductsSection` (`web/src/features/merchant/components/MerchantProductsSection.tsx:L67-L1190`)
- **Child Components:** `MerchantProductActions`, `MerchantProductFormDialog`, `MerchantProductInventoryAndArchiveDialogs`, `ProductMediaDialog`, `MerchantPageHeader`, `MerchantEmptyState`, `MerchantStatusBadge`

### 3.2 Header, Controls & Table (`L707-L1105`)
- **Header:** `Catalog Management` / `Products & Inventory`. Actions: `Status` select (`All`, `Draft`, `Published`, `Archived`), `Refresh`, `New Product`.
- **Filter Bar:** Search (`name` or `SKU`), `Stock Availability` select (`All`, `In Stock`, `Low Stock (<= 5)`, `Out of Stock`), `Category` select, `Clear` button.
- **Desktop Table Columns (10):** `#` | `Product` (name + 1-line description) | `SKU` | `Category` | `Price` | `On Hand` | `Reserved` | `Available` | `Status` | `Actions`
- **Mobile Cards (`<768px`):** `#rowNumber`, name, category, SKU, status badge, 4-column metric strip (`Price`, `On Hand`, `Reserved`, `Available`), and action buttons.
- **Pagination:** Server-side `20/page`. No sorting or bulk actions.

### 3.3 Forms, Dialogs & Interactions
1. **Create / Edit Product Dialog (`MerchantProductFormDialog.tsx:L77-L477`):**
   - Fields: `Product Name` (required, <=200), `Category` (required), `Brand` (optional + `+ Add brand` nested dialog), `Description` (<=2000), `Price` (currency precision validated), `Compare-at Price` (optional, must exceed Price), `SKU` (<=64), `Initial Stock` (create-only, integer >=0), `Warranty` (<=200), `Feature on storefront` checkbox, `Specifications` (one per line `Group | Name | Value`, max 100).
   - Creates as `Draft`; Edit preserves status and sends `If-Match`.
2. **Update On-Hand Inventory Dialog (`MerchantProductInventoryAndArchiveDialogs.tsx:L53-L166`):** Shows `Current On Hand`, `Reserved`, `Available`, and `New On-Hand Quantity` input (must be integer `>= reserved`). Sends `PUT /inventory` with `If-Match`.
3. **Confirm Product Archival Dialog (`L168-L211`):** Confirmation modal -> `POST /archive` with `If-Match`.
4. **Product Media Dialog (`ProductMediaDialog.tsx:L34-L286`):** Add image by absolute `http(s)://` URL, `Alt Text`, `Sort Order` (warns on duplicate sortOrder), live preview, and `Remove` button. Disabled when product is `Archived`.

---

## Page 4: Categories (`categories`)

- **Route:** `/s/:slug/merchant/categories`
- **Component:** `MerchantCategoriesSection` (`web/src/features/merchant/components/MerchantCategoriesSection.tsx:L65-L711`)
- **Controls:** `Refresh`, `New Category`, client-side search (`name`, `nameAr`, `slug`).
- **Desktop Table (6 cols):** `#` | `Name` | `Slug` | `Sort Order` | `Status` (`Active`/`Inactive`) | `Actions` (`Edit`).
- **Mobile Cards:** `#`, name, slug, status badge, sortOrder, `Edit`.
- **Create / Edit Category Dialog (`L542-L708`):** `Category Name` (required, <=150), `Arabic category name` (<=150), `Icon key` (<=80), `Slug` (required, `^[a-z0-9]+(?:-[a-z0-9]+)*$`, auto-suggested on create), `Parent category` (top-level categories excluding self), `Description` (<=500), `Category image URL` (<=1000), `Sort Order` (integer >=0), `Active Status` (`Active`/`Inactive`). Sends `If-Match` on edit.

---

## Page 5: Brands (`brands`)

- **Route:** `/s/:slug/merchant/brands`
- **Component:** `MerchantBrandsSection` (`web/src/features/merchant/components/MerchantBrandsSection.tsx:L29-L309`)
- **Controls:** `Refresh`, `Add brand`, client-side search (`name`, `slug`), client-side pagination (`24/page`, sorted A–Z).
- **Layout:** Responsive card grid (`sm:grid-cols-2 xl:grid-cols-3`, no table). Each card shows logo/icon, name, `Active`/`Inactive` badge, `/slug`, `sortOrder · description`, and `Edit` icon button.
- **Create / Edit Brand Dialog (`L291-L306`):** `Brand name` (<=120), `Slug` (`^[a-z0-9]+(?:-[a-z0-9]+)*$`), `Logo URL` (HTTP/HTTPS), `Description` (<=500), `Sort order` (integer >=0), `Active brand` checkbox. Sends `If-Match` on edit.

---

## Page 6: Delivery Zones (`zones`)

- **Route:** `/s/:slug/merchant/zones`
- **Component:** `MerchantDeliveryZonesSection` (`web/src/features/merchant/components/MerchantDeliveryZonesSection.tsx:L59-L629`)
- **Controls:** `Refresh`, `New Zone`. (No search or pagination).
- **Desktop Table (5 cols):** `Zone` | `Flat Fee` | `Status` (`Enabled`/`Disabled`) | `Created` | `Actions` (`Edit`, `Enable`/`Disable` inline toggle with `If-Match`).
- **Mobile Cards:** Zone name, created date, status badge, formatted flat fee, `Edit` + `Enable`/`Disable`.
- **Create / Edit Zone Dialog (`L514-L626`):** `Zone Name` (required, <=200), `Flat Fee` (currency precision validated, >=0), `Zone Status` (`Enabled`/`Disabled`). Sends `If-Match` on edit.

---

## Page 7: Store Settings (`settings`)

- **Route:** `/s/:slug/merchant/settings`
- **Component:** `MerchantSettingsSection` (`web/src/features/merchant/components/MerchantSettingsSection.tsx:L49-L738`)
- **Top Alert:** Warning banner if `isDeliveryOn && enabledZonesCount === 0` with `Manage Delivery Zones` button.
- **Store Setup Checklist Card (`L383-L419`):** Evaluates 5 items: Core brand identity, Public store address, Delivery & pickup configuration, Active delivery zones, Published catalog products. Each has a jump/focus action.
- **4 Independent Forms (no `If-Match` on settings endpoints):**
  1. **Brand Identity (`L422-L524`):** `Logo URL` (with preview), `Store Name` (required), `Contact Email`, `Contact Phone`, `Save Branding` + `Reset` (when dirty). Preserves `store?.primaryColor`.
  2. **Addresses (`L527-L600`):** `Public Address` (disabled if `StoreType.OnlineOnly`), `Fulfillment / Dispatch Address` (write-only, never prefilled from DTO for privacy), `Save Addresses` + `Reset`.
  3. **Fulfillment Options (`L602-L672`):** `Delivery` (`Enabled`/`Disabled`), `Store Pickup` (`Enabled`/`Disabled`), `Save Fulfillment Options` + `Reset`.
  4. **Product Badge Policy (`L674-L733`):** `New badge window (days, 0–90)`, `Minimum discount badge (%, 0–90)`, `Save Badge Policy`.
