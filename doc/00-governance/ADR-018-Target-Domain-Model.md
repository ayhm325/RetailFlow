# ADR-018 — Proposed Target Domain Model

**Status:** **`PROPOSED — NOT ACCEPTED`** *(pending explicit owner decision on `M0-OP4`)*  
**Baseline:** Governance `39cf662` | Application `5be445d` (`chore/merchant-final-polish`)

---

## 1. Conceptual Entity Relationship Diagram

```mermaid
erDiagram
    MERCHANT_ACCOUNT ||--o{ STORE : owns
    MERCHANT_ACCOUNT ||--o{ MERCHANT_ACCOUNT_MEMBERSHIP : grants
    APP_USER ||--o{ MERCHANT_ACCOUNT_MEMBERSHIP : holds
    APP_USER ||--o{ STORE_MEMBERSHIP : holds
    STORE ||--o{ STORE_MEMBERSHIP : scopes

    STORE ||--o{ SALES_CHANNEL : exposes
    STORE ||--|| STORE_VERTICAL_PROFILE : configures
    COMMERCE_VERTICAL ||--o{ STORE_VERTICAL_PROFILE : selected_by

    STORE ||--o{ STOCK_LOCATION : operates
    STORE ||--o{ CATEGORY : owns
    STORE ||--o{ STORE_ATTRIBUTE_DEFINITION : owns
    PLATFORM_ATTRIBUTE_TEMPLATE o|--o{ STORE_ATTRIBUTE_DEFINITION : seeds

    STORE ||--o{ PRODUCT : owns
    CATEGORY ||--o{ PRODUCT : primary_category
    PRODUCT ||--o{ PRODUCT_VARIANT : has
    PRODUCT ||--o{ PRODUCT_ATTRIBUTE_VALUE : describes
    PRODUCT_VARIANT ||--o{ VARIANT_ATTRIBUTE_VALUE : describes
    PRODUCT ||--o{ INVENTORY_ITEM : sellable_identity
    PRODUCT_VARIANT ||--o| INVENTORY_ITEM : variant_identity
    INVENTORY_ITEM ||--o{ INVENTORY_LEVEL : balances
    STOCK_LOCATION ||--o{ INVENTORY_LEVEL : holds

    SALES_CHANNEL ||--o{ CHANNEL_PRODUCT_PUBLICATION : publishes
    PRODUCT ||--o{ CHANNEL_PRODUCT_PUBLICATION : listed_on
    STORE ||--o{ ORDER : records
    STORE ||--o{ CUSTOMER : scopes
```

*(Conceptual target model only — NOT an EF Core migration specification. Optional future `MERCHANT_CATALOG` / `STORE_LISTING` layer is deferred unless cross-store shared products become a confirmed requirement.)*

---

## 2. Explicit Separation of Commerce Concepts

| Concept | Role | Scope / Parent | Initial Stage |
|---|---|---|---|
| **`MerchantAccount`** *(Tenant)* | Legal/commercial owner, billing/subscription, org-wide staff & governance, Store creation | Top-level Tenant | **Stage 1** *(before real multi-merchant onboarding)* |
| **`Store`** | Operating commerce unit, storefront config/domains, assortment, prices, orders, customers, taxes, shipping | Child of `MerchantAccount` (`StoreId` retained on operational tables) | **Existing** *(add `MerchantAccountId` FK)* |
| **`SalesChannel`** | Web storefront, mobile app, POS, marketplace, social commerce; channel publication & API-key scoping | Child of `Store` | **Stage 4** *(do NOT overload `Store`)* |
| **`StockLocation`** | Physical warehouse/branch holding stock balances | Child of `Store` (future shared supply link possible) | **Stage 3/4** *(defer until reservation/return lifecycle migrates together)* |
| **`Region` / `Market`** | Country, currency, language, tax, shipping rules | Store-configured commercial rule *(never a Tenant)* | **Stage 4** |
| **`Catalog` / `Product`** | Reusable canonical `Product` & `ProductVariant` definitions *(**Model C: Hybrid** — 1+ `Catalogs` per `MerchantAccount`)* | Child of `MerchantAccount` *(additive 1:1 `Catalog`-per-`Store` bridge in Stage 3)* | **Stage 3** *(see [ADR-018-Final-Review-Addendum.md](./ADR-018-Final-Review-Addendum.md))* |
| **`StoreListing` / `StoreVariantOffer`** | Store-specific assortment, publication, price, media, and merchandising overrides | Child of `Store` referencing compatible `Catalog` | **Stage 3** *(replaces direct-only `Store`-owned catalog target)* |

---

## 3. Answers to the 20 Core Domain Questions

1. **Actual Tenant boundary:** **`MerchantAccount`** (commercial ownership & top-level security boundary).
2. **Is `MerchantAccount` required now?** **Before real external multi-merchant onboarding (Stage 1)**, not as an unapproved immediate migration.
3. **Commercial entity, security boundary, or both?** **Both.**
4. **Is `Store` a child of `MerchantAccount`?** **Yes** (`Stores.MerchantAccountId` non-null FK, plus composite unique `(MerchantAccountId, Id)`).
5. **Is `Store` an additional data-isolation scope?** **Yes** — primary operational isolation scope (`StoreId` stays on all 37+ store-owned tables).
6. **Purpose of `SalesChannel`:** Separate selling surfaces (web/mobile/POS/marketplace) and API-key/publication scoping (Stage 4).
7. **Physical stock locations:** Separate `StockLocation` + `InventoryLevel` (deferred until cart/order/return/stock-count migrate together). Keep existing `InventoryItem(StoreId, ProductId, VariantId?)` intact today.
8. **Who owns `Product`?** **`Store` initially** (simple, matches existing composite FKs). Revisit merchant-level master catalog only if cross-store product reuse is confirmed.
9. **Store assortments:** Direct `StoreId` ownership initially; optional future `StoreListing`/`ProductSelection` if merchant-level catalog is added.
10. **Where prices belong:** `Product.Price` / `Product.CompareAtPrice` + `ProductVariant.Price` (nullable override) + explicit `CompareAtPriceMode` (`InheritProduct` / `Override` / `None`). Future channel/market pricing extends cleanly via `SalesChannelId` / `RegionId`.
11. **Where inventory belongs:** `InventoryItem` (`ProductId` required; `VariantId NULL` = simple product) under `StoreId`; future `InventoryLevel` per `StockLocation`.
12. **How customers are scoped:** **`Store`-scoped** initially (matches existing privacy/checkout expectations and `UX_AspNetUsers_StoreId_NormalizedEmail`).
13. **User memberships:** Target **global `AppUser`** + **`MerchantAccountMembership`** (owner/org admin/all-store access) + **`StoreMembership`** (store-specific roles). **Warning:** current `AspNetUsers` allows duplicate emails across stores (`StoreId IS NOT NULL` filtered index) — must reconcile before globalizing emails!
14. **Permission inheritance:** Org Owner/Admin inherits access across all Stores in their `MerchantAccount`; Store-scoped members access **only** explicitly assigned Stores. Revocation takes effect immediately on server-side ticket/membership check.
15. **Context resolution:** Derive `MerchantAccountId` + `StoreId` from verified session/identity + active membership check against requested route/header resource selector.
16. **Cross-tenant prevention:** Defense-in-depth (authorization handler → explicit `StoreId` / `MerchantAccountId` predicates → EF Core Global Query Filters → SQL composite FKs → optional RLS).
17. **Global tables:** `Currencies`, `CommerceVertical` *(target)*, `CapabilityDefinition`, `CommerceTaxonomyCategory`, `PlatformAttributeTemplate`, `UnitOfMeasure`, `EmailSuppressions`, framework tables (`DataProtectionKeys`, `__EFMigrationsHistory`).
18. **`MerchantAccount`-scoped tables *(target)*:** `MerchantAccount`, `MerchantAccountMembership`, `Stores`, future billing/subscriptions, merchant-wide audit/settings.
19. **`Store`-scoped tables:** All 37 existing `StoreId` commerce tables (`Categories`, `Products`, `ProductVariants`, `InventoryItems`, `Carts`, `Orders`, `OrderItems`, `CustomerReturns`, `DeliveryZones`, `StockCountSessions`, `StoreSettings`, `MerchantInvitations`, `StoreAttributeDefinition`, etc.).
20. **`SalesChannel`-scoped tables *(future Stage 4)*:** `SalesChannels`, `ChannelProductPublications`, `PublishableApiKeys`, channel-specific price overrides.

---

## 4. Multi-Vertical Catalog & Attributes

Preserves the strongest parts of `ADR-018` (`Proposed`):
- **Vertical-neutral shared core** + `StoreVerticalProfile.PrimaryVertical` *(separate from `StoreType = Physical | OnlineOnly`)*.
- **Separated ownership:** `PlatformAttributeTemplate` (global) vs `StoreAttributeDefinition` (always `StoreId NOT NULL`) — eliminates nullable mixed-scope ownership.
- **Typed relational value tables** (`ProductAttributeValue`, `VariantAttributeValue`) with composite FK `(StoreId, AttributeDefinitionId, DataType)` + CHECK constraint. **No unrestricted EAV or untyped JSON** for money, SKU, stock, or order state.
- **Optional `Variant`** (simple products remain simple; no synthetic default variant).
- **Vertical capabilities** live in explicit capability-gated modules, never scattered checks on Store name, slug, or `StoreType`.
