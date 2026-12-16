# RetailFlow — Merchant Dashboard Current-State Executive Summary

- **Branch:** `feature/wp-qa-01g-and-storefront-updates`
- **HEAD Commit SHA:** `0db2d468ccd3ac24b111d3db5fb38d4a1f7c07b7` *(with uncommitted working-tree changes present in `src/RetailFlow.Api/Merchant/MerchantEndpoints.cs`, `src/RetailFlow.Application/Stores/MerchantOverviewContracts.cs`, `src/RetailFlow.Infrastructure/Stores/MerchantOverviewService.cs`, and `web/src/features/merchant/`)*
- **Investigation Date:** `2026-12-15`
- **Audit Scope:** Strictly read-only, source-code-level discovery of the current Merchant Dashboard (`web/src/features/merchant/`, `web/src/app/`, `src/RetailFlow.Api/Merchant/`, `src/RetailFlow.Application/`, `src/RetailFlow.Infrastructure/`).
- **Verification Basis:**
  - `VERIFIED IN SOURCE CODE` across all frontend components, hooks, view-models, API clients, and backend endpoints/services.
  - `npm --prefix web run typecheck` (`tsc -b`) passed (`exit 0`).
  - `UNABLE TO VERIFY` at runtime: `vitest` failed to start in the Windows sandbox (`EPERM: operation not permitted, realpath ...vite/dist/node/module-runner.js`), and no live authenticated runtime server/browser session was available for screenshots.

---

## 1. Overall Dashboard Architecture & Navigation Structure

The Merchant Dashboard is a **store-scoped React/TypeScript SPA** hosted same-origin and gated by `MerchantOwner` role and mandatory TOTP MFA (`MerchantDashboardPage.tsx:L80-L213`).

- **URL Pattern:** `/s/:slug/merchant` and `/s/:slug/merchant/:section` (`web/src/app/router.tsx:L94-L96`). Unknown `:section` values silently fall back to `overview` (`MerchantDashboardPage.tsx:L52-L55`).
- **Shell & Chrome:**
  - **Top Bar (`AppHeader.tsx:L431-L491`):** Displays store logo/icon, store name, `Merchant` badge, two top-level links (`Catalog` -> `/s/:slug`, `Merchant` -> `/s/:slug/merchant`), `AR`/`EN` language toggle, and `Sign out` button.
  - **Sidebar (`MerchantSidebar.tsx` + `MerchantDashboardPage.tsx:L220-L307`):** Collapsible desktop sidebar (`256px` expanded, `76px` collapsed) and mobile Radix `Dialog` drawer (`<768px`), with 7 flat navigation items (no nested submenus) and a bottom `Live Storefront` promo card linking to `/s/:slug`.
  - **Theme (`merchant-workspace.css:L1-L73`):** Scoped Obsidian Crimson dark theme (`#100f12` canvas, `#1d1a20` cards, `#a92f4b` crimson primary) applied via `.rf-app-shell--merchant`, `.rf-merchant-shell`, and `.rf-merchant-portal`.

### Route & Navigation Inventory

| Page | Actual Route | Navigation Label (EN / AR) | Component | Subsections / Modals | Implementation Status |
|---|---|---|---|---|---|
| Overview | `/s/:slug/merchant/overview` (and `/s/:slug/merchant`) | Overview / نظرة عامة | `MerchantOverviewSection` | Hero banner (7d/30d/90d), 4 KPI cards, 4-metric Store Directory & COD bar, Sales Area Chart, Order Status Donut Chart, Top Selling Products list, Latest Orders table, Action Required tasks | `VERIFIED IN SOURCE CODE` |
| Orders | `/s/:slug/merchant/orders` | Orders / الطلبات | `MerchantOrdersSection` | Server-side search & 3 filters, Orders table / mobile cards, Reject Order dialog, Mark Delivery Failed dialog, Order Details dialog + `MerchantOrderRecoveryPanel` (destination, correction, retry, inventory disposition, merchant cancel) | `VERIFIED IN SOURCE CODE` |
| Products | `/s/:slug/merchant/products` | Products / المنتجات | `MerchantProductsSection` | Status filter, search, availability & category filters, Products table / mobile cards, Create/Edit Product dialog (+ inline Quick-Create Brand dialog), Update Inventory dialog, Archive Confirmation dialog, `ProductMediaDialog` | `VERIFIED IN SOURCE CODE` |
| Categories | `/s/:slug/merchant/categories` | Categories / التصنيفات | `MerchantCategoriesSection` | Client-side search, Categories table / mobile cards, Create/Edit Category dialog | `VERIFIED IN SOURCE CODE` |
| Brands | `/s/:slug/merchant/brands` | Brands / العلامات التجارية | `MerchantBrandsSection` | Client-side search, Brands card grid (24/page client-side), Create/Edit Brand dialog | `VERIFIED IN SOURCE CODE` |
| Delivery Zones | `/s/:slug/merchant/zones` | Delivery Zones / مناطق التوصيل | `MerchantDeliveryZonesSection` | Zones table / mobile cards, inline Enable/Disable toggle, Create/Edit Delivery Zone dialog | `VERIFIED IN SOURCE CODE` |
| Store Settings | `/s/:slug/merchant/settings` | Store Settings / إعدادات المتجر | `MerchantSettingsSection` | Delivery-without-zones warning, Store Setup Checklist (4–5 items), Brand Identity form, Addresses form, Fulfillment Options form, Product Badge Policy form | `VERIFIED IN SOURCE CODE` |

- **Pages reachable only via deep links:** None (`MerchantDashboardPage.tsx:L33-L55`). All 7 sections are in `MerchantSidebar`.
- **Hidden / conditionally rendered sections:** `MerchantOrderRecoveryPanel` renders only inside `MerchantOrderDetailDialog` when order state permits recovery/disposition/cancellation (`MerchantOrderRecoveryPanel.tsx:L192-L201`).
- **Unimplemented navigation entries / dead routes:** None in `navItems`; however, unknown `:section` segments silently render `overview` rather than a 404.
- **Duplicate navigation destinations:** `/s/:slug/merchant` and `/s/:slug/merchant/overview` both render `overview`; `Merchant` link in `AppHeader` and `Overview` in `MerchantSidebar` both land on `overview`.

---

## 2. Current Supported Capabilities (Verified in Source Code)

| Domain | Supported Capabilities |
|---|---|
| **Overview & Analytics** | Period selector (`7d`, `30d`, `90d`), sales time-series in store timezone, all-time order status distribution donut with click-to-filter navigation, top 5 selling products (all-time), latest 5 orders, operational action-required list, unpaid COD exposure, directory counts. |
| **Orders & Fulfillment** | Server-side search (`OrderNumber`, `CustomerPhone`), filter by `OrderStatus`, `FulfillmentStatus`, `FulfillmentMode`, pagination (`20/page`), Confirm/Reject pending orders (`If-Match` ETag), advance Delivery (`Preparing` -> `OutForDelivery` -> `Delivered` or `Failed`) and Pickup (`Preparing` -> `ReadyForPickup` -> `PickedUp`), collect COD payment (auto-completes order), order detail inspection, failed-delivery recovery (update destination, resolve correction, retry up to 3 attempts with `Idempotency-Key`, resolve inventory disposition `Restockable`/`Damaged`/`Lost`, merchant cancel). |
| **Products & Catalog** | Server-side search (`Name`, `Sku`), filter by `ProductStatus`, `MerchantProductAvailabilityFilter`, `CategoryId`, pagination (`20/page`), Create/Edit product (name, category, brand, inline quick-create brand, description, price, compare-at price, SKU, initial stock on create, warranty, `isFeatured`, `Group \| Name \| Value` specifications), Publish / Move to Draft / Archive (`If-Match`), absolute `OnHand` inventory adjustment (`If-Match`, guarded against `< Reserved`), URL-based product media management (`imageUrl`, `altText`, `sortOrder`). |
| **Categories & Brands** | Hierarchical categories (`parentCategoryId`), bilingual `name`/`nameAr`, `iconKey`, `slug`, `sortOrder`, `isActive`, `description`, `imageUrl` (`If-Match` on update). Brands with `name`, `slug`, `logoUrl`, `description`, `sortOrder`, `isActive` (`If-Match` on update). |
| **Delivery Zones & Settings** | Flat-fee delivery zones with currency precision validation and inline enable/disable (`If-Match`). Store branding, public & write-only internal fulfillment address, delivery/pickup toggles, product badge policy (`newProductBadgeDays`, `minDiscountBadgePercent`), and live setup checklist. |

---

## 3. Main Findings & Key Limitations

1. **Customers Domain is Absent (`NOT FOUND AFTER INVESTIGATION`):** Only `/customers/count` (`registeredCustomers`) exists (`MerchantEndpoints.cs:L150-L157`). There is no Customers page, customer list, customer detail view, guest vs. registered breakdown, order history per customer, or lifetime spend.
2. **Financials, Refunds & Settlement (`NOT FOUND AFTER INVESTIGATION`):** COD-only MVP. No payment ledger, collected-vs-outstanding reconciliation report, refunds, payouts, or tax/invoice views exist.
3. **Catalog & Operational Gaps:** No product variants/options, no bulk actions (orders or products), no file upload for images (URL-only), no CSV/PDF export or packing slips/invoices, no store staff/role management, no shipping carrier/driver assignment or tracking numbers, no discounts/coupons, no notifications/email/audit log viewer in the UI.
4. **API Support Exists — UI Not Wired:** Backend supports `brandId` and `hasReservations` filters on `GET /products`, and `paymentStatus`, `fromUtc`, `toUtc` filters on `GET /orders` & `POST /orders/search`, plus `GET /categories/{id}` and `GET /delivery-zones/{id}`, none of which are exposed in the UI. Notably, clicking the `Awaiting COD` segment in the Overview donut navigates to `?orderStatus=2&paymentStatus=1`, **but `MerchantOrdersSection` ignores `paymentStatus` in URL params** (`MerchantOrdersSection.tsx:L74-L82`).
5. **Data Reliability & Formatting Defects (`VERIFIED IN SOURCE CODE`):**
   - **Swapped `formatMoneyAmount` arguments** in `MerchantOverviewSection.tsx:L405, L586, L710, L784` and `MerchantSalesAreaChart.tsx:L111` (`formatMoneyAmount(val, currencyCode, locale)` instead of `(val, locale, currencyCode)`), causing JOD amounts to format with 2–4 decimals instead of 3.
   - **Mismatched KPI vs. Trend:** The `Total Orders` KPI card displays **all-time** `operational.totalOrders`, paired with `periodMetrics.ordersTrendPercent` (which compares **period** non-cancelled/non-rejected orders).
   - **Action Required Description Drift:** Subtitle says *"Derived from the latest 5 orders and current store configuration"*, while the code merges store-wide `summary` counts with `buildMerchantOverviewViewModel` (latest 5 orders).
6. **Monitoring Is Passive Only:** No automated SLA/delayed-order alerts, no configurable low-stock threshold (hardcoded `<= 5`), no real-time push/polling, no persistent notification center.
