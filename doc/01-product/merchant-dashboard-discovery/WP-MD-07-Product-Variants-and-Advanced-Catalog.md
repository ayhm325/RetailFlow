# WP-MD-07 — Product Variants & Advanced Catalog

- **Branch:** `feature/wp-qa-01g-and-storefront-updates`
- **HEAD SHA:** `7bc42b3a96a8f4eaaf09a30e72cbd179cb35a20d`
- **Date:** `2026-12-15`
- **Verdict:** **`PARTIALLY VERIFIED`** *(Backend SQL Server integration tests, EF Core migration, Domain unit tests, Vitest, TypeScript, ESLint, and Vite production build passed; live authenticated Playwright E2E and `WP-OV-10.10` `InventoryAdjustmentTests.Test4` Production-host TLS remain `BLOCKED` by environment constraints)*

---

## 1. Architecture Decision

See [ADR-MD-07-Product-Variants.md](./ADR-MD-07-Product-Variants.md). Adopted **Option A (Optional Variant Model)**:
- Simple products (`HasVariants = false`) preserve existing `Product.Sku`, `Product.Price`, single `InventoryItem` (`VariantId = null`), `CartItem` (`VariantId = null`), and `OrderItem` (`VariantId = null`).
- Variant-enabled products (`HasVariants = true`) store `ProductOption`, `ProductVariant`, `ProductVariantOptionValue`, per-variant `InventoryItem` (`VariantId != null`), per-variant `CartItem` (`VariantId != null`), `OrderItem` snapshots (`VariantId`, `Sku`, `VariantSummary`, `UnitPrice`), and `InventoryAdjustment.VariantId`.

---

## 2. Database Migration (`20261215104330_AddProductVariants`)

- Added `Products.HasVariants` (default `false`), `OrderItems.VariantId` / `VariantSummary`, `InventoryItems.VariantId`, `InventoryAdjustments.VariantId`, `CartItems.VariantId`.
- Created `ProductOptions`, `ProductVariants`, and `ProductVariantOptionValues` with composite store-scoped foreign keys (`Restrict`), `UX_ProductVariants_StoreId_ProductId_CombinationKey`, and filtered `UX_ProductVariants_StoreId_Sku`.
- Replaced `UX_InventoryItems_StoreId_ProductId` and `UX_CartItems_StoreId_CartId_ProductId` with filtered unique indexes separating simple (`[VariantId] IS NULL`) and variant (`[VariantId] IS NOT NULL`) rows.
- `Down()` guards against rolling back while variant, variant inventory, cart, order, or ledger rows exist.

---

## 3. Verification Evidence

- **SQL Server Integration (`tests/RetailFlow.Api.IntegrationTests/MerchantProductVariantsSqlIntegrationTests.cs`):** Verified `AddProductVariants` migration on `(localdb)\MSSQLLocalDB`, duplicate SKU `409`, variant-level `OnHand` & parent aggregation, Storefront `Options`/`Variants`, Cart separation for two variants of the same product, concurrent checkout race (`1` `201`, `1` `409/422`, `Reserved` never exceeds `OnHand`), `OrderItem` snapshots, referenced variant delete guard (`409`), `InventoryAdjustment.VariantId` in movement history, and Store B `403` tenant isolation.
- **Frontend Vitest (`web/src/features/merchant/components/products/MerchantProductVariantsDialog.test.tsx`):** Verified combination preview/generation, duplicate SKU validation, `If-Match` save, Storefront option selection, invalid combination blocking, and `variantId` cart submission (`16/16` files, `64/64` tests passed).
- **Remaining Blockers (`WP-OV-10.10` + E2E):** `InventoryAdjustmentTests.Test4` (Production-host TLS on LocalDB) and live authenticated Playwright E2E across 6 viewports remain `BLOCKED`.
