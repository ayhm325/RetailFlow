# ADR-MD-07 — Product Variants Architecture Decision

- **Status:** Accepted for `WP-MD-07` Implementation
- **Date:** `2026-12-15`
- **Branch:** `feature/wp-qa-01g-and-storefront-updates`

---

## 1. Context

RetailFlow currently models each `Product` as a single purchasable SKU:
- `Product` owns `Sku` (unique per store via `UX_Products_StoreId_Sku`), `Price` (`decimal(19,4)`), and `CompareAtPrice`.
- `InventoryItem` is strictly 1:1 with `Product` (`UX_InventoryItems_StoreId_ProductId`).
- `CartItem` is unique per `(StoreId, CartId, ProductId)` (`UX_CartItems_StoreId_CartId_ProductId`).
- `OrderItem` stores `ProductId`, `ProductName`, `Sku`, `UnitPrice`, `Quantity`, `LineTotal`, and `ReservationStatus`.
- `InventoryAdjustment` records `StoreId`, `ProductId`, `OrderId?`, `OrderItemId?`, `FulfillmentAttemptItemId?`, `OperationType`, `OnHandDelta`, `ReservedDelta`.

---

## 2. Decision: Option A — Optional Variant Model (`HasVariants`)

We adopt **Option A (Optional Variant Model)** over Option B (Every Product Has a Default Variant):

1. **Simple Products (`Product.HasVariants == false`):**
   - Retain their existing `Product.Sku`, `Product.Price`, single `InventoryItem` (`VariantId == null`), `CartItem` (`VariantId == null`), and `OrderItem` (`VariantId == null`).
   - Zero forced migration of existing simple product SKUs, prices, carts, or historical order items.
2. **Variant-Enabled Products (`Product.HasVariants == true`):**
   - `ProductOption` defines option dimensions per product (e.g., `Color`, `Size`) with store/product composite keys.
   - `ProductVariant` defines each purchasable configuration with `Id`, `StoreId`, `ProductId`, `Sku` (nullable, store-scoped unique), `CombinationKey` (deterministic canonical key unique per product), `OptionSummary` (human-readable e.g. `"Color: Black / Size: L"`), `Price` (nullable override; when `null`, inherits `Product.Price`), `IsActive`, `SortOrder`, and `RowVersion`.
   - `ProductVariantOptionValue` links each `ProductVariant` to its `ProductOption` and normalized `Value`.
   - Each `ProductVariant` owns its own `InventoryItem` (`VariantId != null`). Parent product `OnHand`/`Reserved`/`Available` are derived by aggregating variant `InventoryItem`s — never stored as a separate conflicting stock balance.
3. **Cart, Checkout, OrderItem, & Inventory Ledger:**
   - `CartItem` adds nullable `VariantId` with filtered unique indexes separating simple (`VariantId IS NULL`) and variant (`VariantId IS NOT NULL`) lines so two variants of the same product never merge.
   - `OrderItem` adds nullable `VariantId` and `VariantSummary` snapshot alongside `Sku` and `UnitPrice` snapshots.
   - `InventoryAdjustment` adds nullable `VariantId` referencing `ProductVariants(StoreId, ProductId, Id)` (`OnDelete(DeleteBehavior.Restrict)`).

### Why Option B was Rejected
Option B (migrating every simple product to a synthetic default variant) introduces unnecessary DDL/DML migration risk on existing `Products`, `InventoryItems`, `CartItems`, `OrderItems`, and `InventoryAdjustments`, and forces simple-product APIs and UIs to unwrap a synthetic variant layer.

---

## 3. Mandatory Invariants & Enforcement

1. **Unique combination per product:** Enforced by `UX_ProductVariants_StoreId_ProductId_CombinationKey` in SQL Server and `ProductVariant.BuildCombinationKey` in Domain.
2. **Store-scoped SKU uniqueness:** Enforced by `UX_ProductVariants_StoreId_Sku` (filtered `[Sku] IS NOT NULL`) plus application-level cross-check against `Products.Sku` in the same store.
3. **Single authoritative stock owner per SKU:** `InventoryItem` uses filtered unique indexes `UX_InventoryItems_StoreId_ProductId_Simple` (`[VariantId] IS NULL`) and `UX_InventoryItems_StoreId_VariantId` (`[VariantId] IS NOT NULL`).
4. **No purchase without valid variant selection:** `CartService` and `CheckoutService` reject `VariantId == null` when `Product.HasVariants == true`, and reject `VariantId != null` when `Product.HasVariants == false`.
5. **Historical stability:** `OrderItem` stores `Sku`, `VariantSummary`, and `UnitPrice` snapshots; variants referenced by `OrderItems`, `CartItems`, or `InventoryAdjustments` cannot be hard-deleted (`409 Conflict`; deactivate via `IsActive = false` instead).
