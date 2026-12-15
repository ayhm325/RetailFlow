# WP-MD-05 — Catalog Management Completeness (Categories, Brands & Delivery Zones)

- **Branch:** `feature/wp-qa-01g-and-storefront-updates`
- **HEAD SHA:** `7bc42b3a96a8f4eaaf09a30e72cbd179cb35a20d`
- **Date:** `2026-12-15`
- **Verdict:** **`PARTIALLY VERIFIED`** *(Backend SQL Server integration tests, Domain unit tests, Vitest, TypeScript, ESLint, and Vite production build passed; live authenticated Playwright E2E and `WP-OV-10.10` `InventoryAdjustmentTests.Test4` Production-host TLS remain `BLOCKED` by environment constraints)*

---

## 1. Original Audit Findings & Root Causes

1. **Categories (`WP-MD-05A`):** `Category.cs` and `CategoryConfiguration.cs` already supported `ParentCategoryId` (with store-scoped composite FK and cycle prevention in `MerchantCatalogService`), `NameAr`, `IconKey`, `SortOrder`, and `RowVersion` (`If-Match`). However, `MerchantCategoriesSection.tsx` rendered a flat alphabetically-sorted table, lacked status filtering, pagination, product counts (`ProductCount`), and had no `DELETE /categories/{categoryId}` endpoint or UI.
2. **Brands (`WP-MD-05B`):** `Brand.cs` supported store-scoped `Name`, `Slug`, `LogoUrl`, `Description`, `IsActive`, `SortOrder`, and `RowVersion`. However, `MerchantBrandDto` lacked `ProductCount`, `GET /brands/{brandId}` and `DELETE /brands/{brandId}` were missing, and `MerchantBrandsSection.tsx` lacked status filtering, product-count navigation, and safe delete confirmation.
3. **Delivery Zones (`WP-MD-05C`):** `DeliveryZone.cs` models store-scoped zones with `Name`, `NormalizedName` (`UX_DeliveryZones_StoreId_NormalizedName`), `FlatFee` (`decimal(19,4)` validated against store currency `MinorUnit`), `IsEnabled`, and `RowVersion`. `CheckoutService.cs` and `OrderService.cs` consume enabled zones, and `Order` persists `DeliveryZoneId`, `DeliveryZoneName`, and `DeliveryFee` snapshots. However, `MerchantDeliveryZoneDto` lacked `OrderCount`, `DELETE /delivery-zones/{zoneId}` was missing, duplicate zone names hit unhandled unique-constraint `DbUpdateException`, and `MerchantDeliveryZonesSection.tsx` lacked search, status filtering, pagination, and delete confirmation.

---

## 2. Implemented Changes

### Backend & Application Contracts (`Zero Schema Migrations`)
- **`src/RetailFlow.Application/Catalog/MerchantCatalogContracts.cs`:**
  - Extended `MerchantCategoryDto` with `ProductCount = 0` and `ChildCategoryCount = 0`.
  - Extended `MerchantBrandDto` with `ProductCount = 0`.
  - Added `DeleteCategoryAsync`, `GetBrandByIdAsync`, and `DeleteBrandAsync` to `IMerchantCatalogService`.
- **`src/RetailFlow.Infrastructure/Catalog/MerchantCatalogService.cs`:**
  - Projected SQL-side `ProductCount` and `ChildCategoryCount` in `GetCategoriesAsync` / `GetCategoryByIdAsync`, and `ProductCount` in `GetBrandsAsync` / `GetBrandByIdAsync`.
  - Added store-scoped duplicate slug conflict checks (`409 Conflict` via `StoreOperationException(..., isConflict: true)`) on Category and Brand create/update.
  - Added `DeleteCategoryAsync` (`If-Match` guarded; refuses `409 Conflict` if any store product or child category references it) and `DeleteBrandAsync` (`If-Match` guarded; refuses `409 Conflict` if any store product references it).
- **`src/RetailFlow.Application/Stores/MerchantStoreContracts.cs` & `src/RetailFlow.Infrastructure/Stores/MerchantStoreService.cs`:**
  - Extended `MerchantDeliveryZoneDto` with `OrderCount = 0`.
  - Added `DeleteDeliveryZoneAsync` (`If-Match` guarded; refuses `409 Conflict` if any store order references `DeliveryZoneId`).
  - Projected SQL-side `OrderCount` in `GetDeliveryZonesAsync` / `GetDeliveryZoneByIdAsync`, and added store-scoped duplicate `NormalizedName` conflict checks (`409 Conflict`).
- **`src/RetailFlow.Api/Merchant/MerchantEndpoints.cs`:**
  - Added `DELETE /api/stores/{slug}/merchant/categories/{categoryId:guid}`.
  - Added `GET /api/stores/{slug}/merchant/brands/{brandId:guid}` and `DELETE /api/stores/{slug}/merchant/brands/{brandId:guid}`.
  - Added `DELETE /api/stores/{slug}/merchant/delivery-zones/{zoneId:guid}`.
  - All endpoints inherit `MerchantOwner` authorization, `StoreResolutionEndpointFilter`, `TenantClaimMatchEndpointFilter`, `SensitiveNoStoreCacheControl`, and emit `RetailFlow.Audit.Merchant` audit logs.

### Frontend
- **`web/src/api/contracts.ts` & `web/src/api/endpoints/merchant.api.ts`:** Updated `MerchantCategoryDto`, `MerchantBrandDto`, `MerchantDeliveryZoneDto`, and added `deleteCategory`, `getBrandById`, `deleteBrand`, and `deleteDeliveryZone` with `If-Match`.
- **`web/src/features/merchant/components/MerchantCategoriesSection.tsx`:** Added hierarchical tree ordering/indentation (`depth` + parent label), status filter (`all`/`active`/`inactive`), `ProductCount` column with direct navigation to `/s/{slug}/merchant/products?categoryId=...`, pagination (`24`/page), and Delete confirmation dialog with in-use guard.
- **`web/src/features/merchant/components/MerchantBrandsSection.tsx` & `MerchantDashboardPage.tsx`:** Passed `onNavigate`, added status filter (`all`/`active`/`inactive`), `ProductCount` link to `/s/{slug}/merchant/products?brandId=...`, logo preservation on name-only edit, and Delete confirmation dialog with in-use guard.
- **`web/src/features/merchant/components/MerchantDeliveryZonesSection.tsx`:** Added search input, status filter (`all`/`enabled`/`disabled`), pagination (`20`/page), `OrderCount` display, and Delete confirmation dialog with in-use guard.

---

## 3. Verification Evidence

- **SQL Server Integration (`tests/RetailFlow.Api.IntegrationTests/MerchantCatalogAndZonesSqlIntegrationTests.cs`):** Verified Category CRUD + hierarchy cycle prevention + duplicate slug `409` + delete guards (`409` when used, `204` when unused) + Storefront `/catalog/categories`; Brand CRUD + `GET /brands/{id}` + duplicate slug `409` + delete guards + Storefront `/catalog/brands`; Delivery Zone CRUD + duplicate name `409` + delete guards + Storefront `/delivery-zones` + full Customer Checkout (`PUT /cart/items` + `POST /checkout`) fee calculation + disabling zone excludes future checkout while preserving historical `Order.DeliveryFee` and `Order.DeliveryZoneName`; and cross-store `403` tenant isolation.
- **Frontend Vitest (`web/src/features/merchant/components/MerchantCatalogAndZones.test.tsx`):** `14/14` files (`59/59` tests) passed, plus `tsc -b` (`0` errors), `eslint .` (`0` errors), and `vite build` (`1.75s`).
- **Remaining Blockers (`WP-OV-10.10` + E2E):** `InventoryAdjustmentTests.Test4` (Production-host TLS on LocalDB) and live authenticated Playwright E2E across 6 viewports remain `BLOCKED` by environment constraints.
