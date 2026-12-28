# ADR-018 — Target Domain Model (Harmonized Model C)

**Status:** **`ACCEPTED ADR TARGET (ADR-018 + ADR-019) + PROPOSED v1 EXTENSIONS — NO IMPLEMENTATION AUTHORIZED`** *(see [ADR-018-Owner-Decision-Proposal.md](./ADR-018-Owner-Decision-Proposal.md) for the authoritative decision register; `M0-OP4 = CLOSED`; `M0 = HOLD`; `M1 = BLOCKED`; `PRODUCTION_READINESS = BLOCKED`)*
**Updated:** `2026-12-28` *(Phase 1.4 documentation alignment at `main` @ `dcedfe40c5f0656a5e61fe27f29702c6c612fb42`; incorporates Commerce Domain Specification v1 extensions clearly marked `RECOMMENDED — OWNER APPROVAL REQUIRED` / `ADR AMENDMENT REQUIRED` / `OPEN` / `DEFERRED` without modifying accepted `ADR-018`/`ADR-019` clauses)*
**Historical Evidence Baseline (Backend/Schema):** `b8a091b` — EF Core `10.0.16`, `48` EF tables, `76` FKs, **`44` true composite FKs** (`22` Product/Variant/Option), `2` `ProductSkuRegistry` triggers, `49` migrations *(historical snapshot — not current `main` or live database counts)*.

> **Source and consistency note (historical `2026-12-24`; revalidated `2026-12-26`; Phase 1.4/1.4.2 aligned `2026-12-28`):** This document describes the accepted logical Model C target plus clearly labeled Phase 1.4 proposed extensions; it does not authorize schema changes. Historical **`b8a091b`** counts must not be treated as current-main counts. The earlier `f129f0b0fd90138ebac63e2f703b26cd486ec61d` snapshot had `42` DbSet declarations and `49` model-snapshot `ToTable` mappings. The **`2026-12-26` source revalidation** at `main` @ `3701477e25f9d0f505e8caa7f61c7acc06350fb1` confirmed **42 `DbSet<T>` declarations**, **49 unique `ToTable` mappings**, **52 migration classes**, **76 `HasForeignKey` calls (45 composite)**, **2 `ProductSkuRegistry` triggers**, and **0 `HasQueryFilter` usages** (live database state remains **NOT VERIFIED**). The **Phase 1.4 documentation review baseline** is `main` @ `dcedfe40c5f0656a5e61fe27f29702c6c612fb42` (`53` migrations; `e33f3a7ac3bc2100b136216d0733454b8426e1d3` at Phase 1.4.2 only bumps `/web` `motion`). Historical `2026-12-24` clarifications on Store PrimaryVertical and ProductGroup were subsequently incorporated into the formally accepted `ADR-018` package on `2026-12-27` (`M0-OP4 = CLOSED`; `M0 = HOLD`; `M1 = BLOCKED`). See [Post-ADR-019 M0-OP4 Review](./ADR-018-Post-ADR019-Architecture-Review.md) and [M0-OP4-Final-Acceptance-Readiness.md](./M0-OP4-Final-Acceptance-Readiness.md).


---

## 1. Strategic Target Hierarchy

`Platform → MerchantAccount → Catalog(s) → Product / ProductVariant`  
`MerchantAccount → Store → StoreCatalog → StoreListing → StoreVariantOffer`  
`Store → Orders / Customers / Inventory / Returns / Fulfillment / Finance`  
*(Future deferred: `SalesChannel`, `StockLocation`, `Region / Market`)*

```mermaid
erDiagram
    COMMERCE_VERTICAL ||--o{ CATALOG : classifies
    COMMERCE_VERTICAL ||--o{ STORE_SUPPORTED_VERTICAL : supported_by
    STORE ||--o{ STORE_SUPPORTED_VERTICAL : enables
    COMMERCE_VERTICAL ||--o{ STORE_VERTICAL_PROFILE : classifies_default
    STORE ||--|| STORE_VERTICAL_PROFILE : has_profile

    MERCHANT_ACCOUNT ||--o{ STORE : owns
    MERCHANT_ACCOUNT ||--o{ CATALOG : owns
    MERCHANT_ACCOUNT ||--o{ BRAND : owns
    MERCHANT_ACCOUNT ||--o{ MEDIA_ASSET : owns
    MERCHANT_ACCOUNT ||--o{ MERCHANT_ACCOUNT_MEMBERSHIP : grants
    APP_USER ||--o{ MERCHANT_ACCOUNT_MEMBERSHIP : holds
    MERCHANT_ACCOUNT_MEMBERSHIP ||--o{ STORE_MEMBERSHIP : scopes_child
    STORE ||--o{ STORE_MEMBERSHIP : scopes
    STORE ||--o{ STORE_CUSTOMER_PROFILE : separates_customer

    STORE ||--o{ STORE_CATALOG : attaches
    CATALOG ||--o{ STORE_CATALOG : attached_to
    CATALOG ||--o{ PRODUCT : contains
    PRODUCT ||--o{ PRODUCT_VARIANT : defines

    STORE_CATALOG ||--o{ STORE_LISTING : enables
    PRODUCT ||--o{ STORE_LISTING : listed_as
    STORE_LISTING ||--o{ STORE_VARIANT_OFFER : offers
    PRODUCT_VARIANT ||--o{ STORE_VARIANT_OFFER : priced_as

    STORE ||--o{ CATEGORY : owns_merchandising
    STORE_LISTING ||--o{ STORE_LISTING_CATEGORY : categorized_in
    CATEGORY ||--o{ STORE_LISTING_CATEGORY : groups

    STORE_LISTING ||--o{ INVENTORY_ITEM : simple_stock
    STORE_VARIANT_OFFER ||--o| INVENTORY_ITEM : variant_stock

    STORE ||--o{ ORDER : records
    STORE ||--o{ SALES_CHANNEL : exposes_future
    STORE ||--o{ STOCK_LOCATION : operates_future
```

*(Conceptual target model — NOT an EF Core migration specification.)*

---

## 2. Core Domain Ownership & Integrity Decisions

| Concept | Owner | Key Rules & Enforcement Boundary |
|---|---|---|
| **`MerchantAccount`** *(D1 `APPROVED`)* | Platform-created Tenant | Top-level commercial ownership and tenant boundary. **`MerchantAccount 1:N Store`** — every `Store` belongs to exactly one `MerchantAccount` *(no `MerchantAccountStores` M:N entity)*. Multiple users manage a `Store` via scoped memberships. |
| **`Store`** *(D2 `APPROVED`)* | `MerchantAccount` | Independent operational commerce scope (`Orders`, `OrderItems`, `Customers`, `Inventory`, `InventoryAdjustments`, `StockCount`, `Returns`, `Fulfillment`, `COD`/finance, `StoreSettings`). No automatic cross-Store sharing; future consolidated reporting requires explicit authorization; cross-Store inventory sharing unsupported. `StoreId` stays on operational tables. |
| **`StoreVerticalProfile`** *(Original ADR-018 Decision 2 clarification — Owner Approved `2026-12-24`)* | `Store` (1:1) | Exactly one profile per Store. Stores an effective `PrimaryVerticalId`, `SelectionStatus` (`Selected` / `NeedsSelection`), and versioned onboarding defaults/configuration. `PrimaryVerticalId` must exist in `StoreSupportedVerticals` for the same Store. The Store's Default Catalog must have the same `PrimaryVerticalId`; compatibility for additional Catalogs is controlled by `StoreSupportedVerticals`. Existing Stores with no explicit merchant choice use a seeded neutral `General Retail` vertical/profile marked `NeedsSelection` (not inferred from names, slugs, or sample products); new Store onboarding requires an explicit selection. A change of selected PrimaryVertical is an audited business operation that provisions/replaces the Default Catalog atomically; never mutate a shared Catalog's vertical or rewrite historical commerce records. Cross-table Default Catalog matching is a domain/application transaction invariant, not a SQL `CHECK`. |
| **`CommerceVertical` & Compatibility** | Platform (`CommerceVertical`) + `Catalog.PrimaryVerticalId` + `StoreVerticalProfile.PrimaryVerticalId` + `StoreSupportedVerticals` | **One `MerchantAccount` can own catalogs in different verticals.** **One `Store` can attach catalogs in different verticals** only when explicitly listed in `StoreSupportedVerticals(StoreId, VerticalId)`. A `StoreCatalog` attachment is valid only if `Catalog.PrimaryVerticalId` is in that Store's supported set (**domain/app-enforced**, not SQL `CHECK`, since SQL `CHECK` constraints cannot query other tables). Same-`MerchantAccount` ownership remains **database-enforced** via composite FKs. |
| **`StoreCatalog` & Default Catalog** *(D3 `APPROVED`)* | `Store` + `Catalog` (same `MerchantAccount`) | Explicit attachment table enforcing same-`MerchantAccount` ownership (**never** shared across `MerchantAccounts`). **Every active `Store` has exactly one Default `Catalog`**, and **a `Catalog` may be Default for at most one `Store` within its `MerchantAccount`** *(it may attach to additional same-`MerchantAccount` `Stores` only as non-default)*. Default flag is **`StoreCatalogs.IsDefault` (`bit NOT NULL DEFAULT (0)`)**. **DB guarantees (both filtered unique indexes):** `UX_StoreCatalogs_StoreId_IsDefault` on `(StoreId) WHERE IsDefault = 1` *(at most one default per `Store`)* AND `UX_StoreCatalogs_MerchantAccountId_CatalogId_IsDefault` on `(MerchantAccountId, CatalogId) WHERE IsDefault = 1` *(at most one `Store` designates a given `Catalog` as Default within its `MerchantAccount`)*. **Neither index alone guarantees existence of a default for every active `Store`.** **Lifecycle & concurrency:** provisioning creates & attaches the Default `Catalog` atomically; active `Store` cannot lose its only Default; replacing a Default is atomic; a `Catalog` cannot become Default for another `Store` until its previous Default assignment is replaced/removed. **Cross-`Store` default transfer** locks **both** `Stores` parent rows inside one transaction in deterministic order (`Id` ascending) to reduce deadlocks; failures roll back cleanly leaving both `Stores` valid. Store activation rejects a `Store` without exactly one Default `Catalog` *(using existing lifecycle mechanism; no new lifecycle column invented)*. **Required tests (12):** (1) Store creation with exactly one Default, (2) extra Catalog attachment leaves Default unchanged, (3) atomic default replacement, (4) reject removing only Default from active Store, (5) concurrent default-switch ops, (6) reject Store activation without Default, (7) reject same Catalog as Default for two Stores in same `MerchantAccount`, (8) allow same Catalog attached to another Store as non-default, (9) reject cross-`MerchantAccount` Catalog attachment, (10) atomic transfer of default ownership between Stores, (11) rollback on failed default transfer leaving both Stores valid, (12) shared canonical Product edits do not alter Store-specific prices, inventory, or publication state. Sharing a Catalog does **not** auto-publish Products (explicit `StoreListings` required); removing an attachment/listing never deletes canonical Products or affects other Stores. |
| **`Product` / `ProductVariant`** *(D3 `APPROVED`)* | `Catalog` (`MerchantAccount`) | Canonical name, description, specs, typed attributes, options, combinations, `MPN`, optional `GTIN`, `Catalog SKU`. **Intentional consequence of sharing:** editing shared canonical `Product` data affects every `Store` attached to that `Catalog`. **No dependency on a single Store's `Category`.** |
| **Identifiers (`D4` `APPROVED`)** | Distinct scopes | **`GTIN`** (canonical term: `GTIN-8`, `GTIN-12`/UPC, `GTIN-13`/EAN/JAN, `GTIN-14` — **not** three unrelated fields; optional, validated per GS1 rules; RetailFlow is a **validation/consumption system, NOT a GS1 allocation authority**); **`MPN`** (manufacturer-defined; Brand ≠ Manufacturer); **`Catalog SKU`** (unique within its `Catalog` when used); **`Store SKU`** (unique within its `Store`; controlled generation). Never conflate these four identifiers; distinguish uniqueness scope from storage scope. |
| **`StoreListing` / `StoreVariantOffer`** *(D3/D4 `APPROVED`)* | `Store` (referencing `StoreCatalog` + `Product`/`Variant`) | Store-specific selling identity: **selling price (`StoreListing.Price` simple / `StoreVariantOffer.Price` variant override), `CompareAtPriceMode` (`InheritListing`/`Override`/`None`), publication status, `IsFeatured`, `Store SKU`, merchandising overrides**. **`InheritListing` inherits `StoreListing.CompareAtPrice` (NOT selling `Price`)**; if `StoreListing.CompareAtPrice` is `NULL`, resolved compare-at price is `NULL`. Unpublished/archived blocks checkout. Selling prices never live on canonical `Product`/`ProductVariant`. |
| **`ProductGroup` / `ProductGroupMember`** *(Original ADR-018 Decision 5 clarification — Owner Approved `2026-12-24`; deferred)* | `Store` | Optional Store-scoped storefront presentation grouping of distinct related Products. A `ProductGroup` may contain `StoreListings` from different Catalogs attached to the same Store, but never listings from another Store. Members reference `(StoreId, StoreListingId)`, not canonical Products directly, so an unlisted Product cannot be grouped by that Store. It is **not** a `ProductVariant`, `ProductCollection`, sale Bundle, or inventory/order unit; it does not change checkout or pricing semantics. Physical schema/API are deferred to a separate future work package after Stage 3B; no ProductGroup tables belong in the first Model C migration. |
| **`InventoryItem` *(Option A Selected)*** | `Store` | Uses the **Shared Sellable Identity Invariant & Concurrency Protocol** (Section 2.1): required `StoreListingId` + nullable `StoreVariantOfferId` *(no polymorphic `OwnerType+OwnerId`)*. **Database-enforced:** `UX(StoreId, StoreListingId) WHERE StoreVariantOfferId IS NULL`, `UX(StoreId, StoreVariantOfferId) WHERE StoreVariantOfferId IS NOT NULL`, same-row `CHECK` for nullable `VariantId`/`StoreVariantOfferId` where retained, and composite FKs. **Application/domain-enforced:** simple listing must have zero variant offers. *(Option B — splitting inventory tables — rejected as unnecessary redesign.)* |
| **`Brand`** | `MerchantAccount` *(initial target)* | Moves from current `StoreId NOT NULL` (`Brands`) to `MerchantAccountId`; composite FK enforces same `MerchantAccount` as `Product`. Optional global brand registry deferred. |
| **`Category`** | Split | Canonical taxonomy node (`Platform`/`Catalog` classification) vs Store-owned merchandising `Category` mapped via `StoreListingCategory` (composite FK prevents cross-Store category links). |
| **`CatalogAttributeDefinition` & Values** | `Catalog` (`MerchantAccount`) | Canonical product/variant attributes: `PlatformAttributeTemplate` (global) → `CatalogAttributeDefinition` (catalog-owned) → typed `ProductAttributeValue` / `VariantAttributeValue`. Plus `ProductOption` / `ProductOptionValue` + stable `CombinationFingerprint`. No unrestricted EAV/JSON. |
| **`StoreAttributeDefinition` & `StoreListingAttributeValue`** | `Store` *(retained for Store-only merchandising)* | **Decision:** Retain `StoreAttributeDefinition` (`StoreId NOT NULL`) **strictly** for Store-only merchandising attributes attached to **`StoreListingAttributeValue`** — never written to shared canonical `Product` or `ProductVariant`. *(No `StoreVariantOfferAttributeValue` justified yet; deferred.)* |
| **`MediaAsset` & Link Tables** | `MerchantAccount` (`MediaAsset`) | Explicit relational link tables — **`ProductMedia`**, **`ProductVariantMedia`**, **`StoreListingMedia`** (zero polymorphic `OwnerType+OwnerId`, zero byte duplication). **`ProductVariantMedia` carries `MerchantAccountId NOT NULL` and references `Products(MerchantAccountId, CatalogId, Id)` alongside `ProductVariants(CatalogId, ProductId, Id)` and `MediaAssets(MerchantAccountId, Id)`** — structurally proving Variant's Catalog and `MediaAsset` share the same `MerchantAccount` in SQL. |
| **`StoreCustomerProfile`** | `Store` (optional `AppUserId`) | Nullable `AppUserId` supports **Guest Customers**; `UX(StoreId, AppUserId) WHERE AppUserId IS NOT NULL`. Separate profile per `Store` even for the same `AppUser`; explicit proof + owner approval required before linking/merging; never auto-globalize existing Customers. |
| **`SalesChannel` / `StockLocation`** *(D6 `APPROVED` — Deferred to Stage 4)* | `Store` (`1:N` initially) | Conceptually independent from `Store`: **`SalesChannel`** = where/how a Store sells (web, mobile, POS, marketplace); **`StockLocation`** = where a Store holds stock (warehouse, branch, showroom, fulfillment location). Explicit availability/fulfillment eligibility between them; cross-Store shared inventory deferred. Do **not** confuse either with `Store`. Implementation deferred to Stage 4. |
| **`Region / Market`** *(Deferred — Future Work Package / Stage 4)* | `Store`-scoped commercial capability *(NOT a Tenant)* | Country, currency, language, tax, shipping, and commercial market rules. Conceptually distinct from `MerchantAccount`, `Store`, `SalesChannel`, and `StockLocation`. Deferred capability — **not** an expansion of `D1–D6`. |
| **Identity & Membership** *(D5 `APPROVED`)* | `AppUser → MerchantAccountMembership → StoreMembership` | Global `AppUser` (post duplicate-email check; **no auto-merge**). A user may belong to multiple `MerchantAccounts` with different scoped roles. `UserId` derived from parent `MerchantAccountMembership` *(no duplicate `UserId` drift)*. Composite FKs enforce valid parent membership and same `MerchantAccountId` on `Store`. **Parent revocation is an Authorization/runtime invariant, NOT a SQL FK guarantee.** Roles: `MerchantAccount Owner`, `MerchantAccount Admin` *(NOT unlimited Owner privileges)*, `Store Manager`, `Store Staff`, `PlatformAdmin` *(MFA + audit)*. Security: resource-based, membership-based, least privilege, deny by default, server-side checks, explicit active Store context. *(Current code: `RetailFlowIdentityUser` shared by `Customer`/`MerchantOwner`/`PlatformAdmin`; live duplicate-email count is `UNKNOWN`.)* |

---

## 2.1 Sellable Identity: Current-State vs Historical Rules & Concurrency Protocol

Do **not** apply one current-state invariant indiscriminately across all five dependent tables:

- **Current-state rule** *(applies to `InventoryItems` and `CartItems`)*:
  - **`InventoryItems` (current inventory identity):** Listing-level (`StoreVariantOfferId IS NULL`, `VariantId IS NULL`) is valid **only** while the parent `StoreListing` is simple and has zero active `StoreVariantOffers`. Variant-level must reference a matching `StoreVariantOffer`.
  - **`CartItems` (active cart identity):** When introducing the first `StoreVariantOffer` on a simple listing present in active carts, the operation **must NOT silently reinterpret a cart item as a variant** — it must block conversion, or explicitly invalidate/remove/require re-selection on affected active cart items inside the conversion flow.
- **Historical-fact rule** *(applies to `OrderItems`, `InventoryAdjustments`, and `StockCountLines`)*:
  - **`OrderItems` (historical purchased-item identity)**, **`InventoryAdjustments` (target domain semantics: completed/posted adjustment = historical ledger fact; erroneous completed entries corrected via compensating adjustment, NOT rewritten — draft adjustments, if used, remain distinct and mutable. *Note: DB-level immutability is NOT claimed for current schema without a verified trigger/constraint; Stage 3B must define and test protection against retroactive `UPDATE`/`DELETE` on completed adjustments.*)**, and **`StockCountLines` (identity & quantity observed during the stock-count session)** represent the item **as it existed when the event occurred**. They **must remain valid** after a listing transitions from simple to variant-based and must **not** be invalidated merely because the current listing now has offers.
- **`StoreVariantOffer` retirement semantics *(resolving `RESTRICT` FK conflict)*:**
  - Retirement/deactivation is a **logical operation** (e.g., `IsActive = false` / retired status) — **no hard deletion** while dependent `InventoryItems`, `CartItems`, `OrderItems`, `InventoryAdjustments`, or `StockCountLines` reference the Offer.
  - Historical references remain valid after retirement; retired Offers **cannot** be selected for new checkout or new active `CartItems`.
  - Any required inventory reconciliation or transfer before retirement must be explicit. Hard deletion is permitted **only** when zero FK dependencies and retention policies allow it.
- **Database-enforced guarantees:**
  - Same-row nullability `CHECK` constraint where both columns exist: `([VariantId] IS NULL AND [StoreVariantOfferId] IS NULL) OR ([VariantId] IS NOT NULL AND [StoreVariantOfferId] IS NOT NULL)`. *(This constraint does **NOT** prove current listing mode or historical semantics.)*
  - Composite FKs validate exact tuples when referencing columns are **non-NULL**. *(A nullable composite FK in SQL Server skips validation when any referencing column is `NULL`.)*
- **Concurrency Protocol (Mandatory for state-changing commands):**
  - Every listing conversion, `StoreVariantOffer` creation/retirement, and simple-vs-variant `InventoryItem` mutation (plus active `CartItem` write/conversion check) **must** acquire an update range lock on the **parent `StoreListings` row first** inside the transaction:
    ```sql
    SELECT Id FROM dbo.StoreListings WITH (UPDLOCK, HOLDLOCK)
    WHERE StoreId = @StoreId AND Id = @StoreListingId;
    ```
    *(Equivalent: `SERIALIZABLE` isolation for listing conversion + offer/inventory mutation.)*
  - **Required automated tests:** Positive/negative tests for simple vs variant identity; **historical-preservation tests** proving `OrderItems`, `InventoryAdjustments`, and `StockCountLines` remain valid after simple→variant conversion; active `CartItem` non-silent-reinterpretation test; retired-offer checkout/cart rejection test; concurrent simple-inventory creation vs first-offer creation/retirement race tests.



## 2.2 Store Vertical Profile & Catalog Compatibility Invariants

The one-to-one `StoreVerticalProfile` separates the Store's onboarding/default vertical from the vertical classification of each canonical Catalog.

- **Profile cardinality:** every Store has exactly one `StoreVerticalProfile`, keyed by `StoreId`. The profile stores an effective `PrimaryVerticalId`, `SelectionStatus` (`Selected` / `NeedsSelection`), and versioned onboarding defaults/configuration.
- **Legacy Store fallback:** existing Stores without an explicit merchant choice receive the neutral `General Retail` vertical and a `NeedsSelection` profile. This is a technical fallback, not an inferred or merchant-selected vertical. Seed `StoreSupportedVerticals(StoreId, GeneralRetailVerticalId)` for these Stores. Never infer the choice from Store name, slug, category, or sample products.
- **New Store onboarding:** requires an explicit vertical choice. Create the `Selected` profile and its `StoreSupportedVerticals` membership before provisioning the Default Catalog.
- **Database-enforced rule:** `StoreVerticalProfiles(StoreId, PrimaryVerticalId)` references `StoreSupportedVerticals(StoreId, VerticalId)`. The composite FK prevents a profile from selecting a vertical that the Store has not enabled.
- **Domain/application transaction rules:** (1) the Store's Default Catalog `PrimaryVerticalId` must match the profile's effective `PrimaryVerticalId`; (2) every Catalog attached to a Store must have a vertical in that Store's `StoreSupportedVerticals`; (3) Catalog attachment must also satisfy the existing same-`MerchantAccount` composite-FK rules. Cross-table vertical compatibility is not a SQL `CHECK` constraint.
- **Additional Catalogs:** a Store may attach Catalogs from additional verticals only after explicit allow-list membership. A Catalog's own `PrimaryVerticalId` is canonical and must not be mutated to satisfy a Store's onboarding profile.
- **Changing the selected vertical:** requires an explicit, audited business operation that prepares a compatible replacement Default Catalog and updates the profile/attachment atomically. Do not reclassify a shared Catalog or rewrite Products, orders, or other historical commerce facts.
- **Separate concepts:** `StoreType` (Physical / OnlineOnly) is not a commerce vertical and must not be used as a vertical proxy.

**Required automated tests before Stage 3A acceptance:**
1. Exactly one profile is created for each Store.
2. Existing Stores receive the neutral fallback plus `NeedsSelection`, without inferring a sector from their existing data.
3. New Store creation fails closed when no explicit vertical selection is supplied.
4. A profile cannot reference a vertical absent from the same Store's `StoreSupportedVerticals` set (database composite-FK test).
5. A Store's Default Catalog must match its profile's effective PrimaryVertical.
6. A supported non-default Catalog from another vertical can be attached to the Store.
7. An unsupported vertical and a cross-`MerchantAccount` Catalog attachment are rejected.
8. Changing PrimaryVertical and replacing the Default Catalog succeeds atomically; a failure rolls back both profile and catalog-default changes.
9. A shared Catalog's vertical classification is never changed by one Store's profile update.

## 2.3 Deferred Store-Scoped ProductGroup Contract

`ProductGroup` is a presentation-only relationship among distinct related Products for one Storefront. It is not a ProductVariant, ProductCollection, sale Bundle/Kit, order line, inventory identity, or pricing unit.

- A `ProductGroup` belongs to exactly one Store.
- Each `ProductGroupMember` references a `StoreListing` from that same Store, not a canonical Product directly. Composite `(StoreId, ProductGroupId)` and `(StoreId, StoreListingId)` FKs enforce same-Store ownership.
- Listings from different Catalogs may be grouped only if they are attached to that same Store.
- A ProductGroup does not publish a StoreListing. Storefront visibility still follows the StoreListing's own publication/availability state; inactive or unpublished members must not become visible through the group.
- ProductGroup membership does not change checkout, price resolution, stock identity, order snapshots, or inventory behavior. If a future requirement needs one purchasable bundle/kit, it requires a separate commerce contract.

**Deferred implementation:** the proposed `ProductGroups` / `ProductGroupMembers` keys and FKs are recorded in Sections 3–4 for architectural completeness, but physical tables, API contracts, admin/storefront UI, and tests are deferred to a separate use-case-driven work package after Stage 3B. They are not part of the first Model C migration.

**Required future-work-package tests:** reject cross-Store membership at the database boundary; reject duplicate listing membership within one group; do not allow grouping a listing not attached to the Store; never auto-publish a member; ensure unpublished/archived listings are not exposed by a group; and prove grouping has no side effects on checkout, pricing, inventory, carts, or order history.

---

## 3. Principal Key / Alternate Key Inventory

Every composite FK in Section 4 **must** reference an exact PK, AK, or UNIQUE index column tuple in identical order:

| Principal Table | Key Name | Ordered Columns | Kind | Stage Introduced |
|---|---|---|---|---|
| `MerchantAccounts` | `PK_MerchantAccounts` | `(Id)` | PK | Stage 1 |
| `Stores` | `PK_Stores` | `(Id)` | PK | Existing |
| `Stores` | `AK_Stores_MerchantAccountId_Id` | `(MerchantAccountId, Id)` | AK / UNIQUE | Stage 1 |
| `AspNetUsers` | `PK_AspNetUsers` | `(Id)` | PK | Existing |
| `MerchantAccountMemberships` | `AK_MerchantAccountMemberships_MerchantId_Id` | `(MerchantAccountId, Id)` | AK / UNIQUE | Stage 2 |
| `CommerceVerticals` | `PK_CommerceVerticals` | `(Id)` | PK | Stage 3A |
| `StoreSupportedVerticals` | `PK_StoreSupportedVerticals` | `(StoreId, VerticalId)` | PK / UNIQUE | Stage 3A |
| `StoreVerticalProfiles` | `PK_StoreVerticalProfiles` | `(StoreId)` | PK *(1:1 with Store)* | Stage 3A |
| `ProductGroups` *(future deferred)* | `PK_ProductGroups` | `(StoreId, Id)` | PK | Future WP *(post-Stage 3B)* |
| `ProductGroupMembers` *(future deferred)* | `PK_ProductGroupMembers` | `(StoreId, ProductGroupId, StoreListingId)` | PK / UNIQUE | Future WP *(post-Stage 3B)* |
| `Catalogs` | `PK_Catalogs` | `(Id)` | PK | Stage 3A |
| `Catalogs` | `AK_Catalogs_MerchantAccountId_Id` | `(MerchantAccountId, Id)` | AK / UNIQUE | Stage 3A |
| `StoreCatalogs` | `PK_StoreCatalogs` | `(MerchantAccountId, StoreId, CatalogId)` | PK | Stage 3A |
| `StoreCatalogs` | `UX_StoreCatalogs_StoreId_IsDefault` | `(StoreId) WHERE IsDefault = 1` | Filtered UNIQUE *(at most one default per `Store`; provisioning tx guarantees existence)* | Stage 3A |
| `StoreCatalogs` | `UX_StoreCatalogs_MerchantAccountId_CatalogId_IsDefault` | `(MerchantAccountId, CatalogId) WHERE IsDefault = 1` | Filtered UNIQUE *(at most one `Store` may mark a given `Catalog` as Default within its `MerchantAccount`)* | Stage 3A |
| `CatalogProductMappings` | `PK_CatalogProductMappings` | `(ProductId)` | PK | Stage 3A *(transitional)* |
| `CatalogProductMappings` | `AK_CatalogProductMappings_Prod_Cat_Merch` | `(ProductId, CatalogId, MerchantAccountId)` | AK / UNIQUE | Stage 3A *(transitional)* |
| `CatalogVariantMappings` | `PK_CatalogVariantMappings` | `(VariantId)` | PK | Stage 3A *(transitional)* |
| `MerchantBrandMappings` | `PK_MerchantBrandMappings` | `(SourceBrandId)` | PK | Stage 3A *(transitional)* |
| `Brands` | `AK_Brands_StoreId_Id` *(legacy)* | `(StoreId, Id)` | AK / UNIQUE | Existing *(retire post-3B)* |
| `Brands` | `AK_Brands_MerchantAccountId_Id` | `(MerchantAccountId, Id)` | AK / UNIQUE | Stage 3B |
| `MediaAssets` | `AK_MediaAssets_MerchantAccountId_Id` | `(MerchantAccountId, Id)` | AK / UNIQUE | Stage 3A/3B |
| `Products` | `AK_Products_StoreId_Id` *(legacy)* | `(StoreId, Id)` | AK / UNIQUE | Existing *(retire post-3B)* |
| `Products` | `AK_Products_CatalogId_Id` | `(CatalogId, Id)` | AK / UNIQUE | Stage 3B |
| `Products` | `AK_Products_MerchantId_CatalogId_Id` | `(MerchantAccountId, CatalogId, Id)` | AK / UNIQUE | Stage 3B |
| `ProductVariants` | `AK_ProductVariants_StoreId_ProductId_Id` *(legacy)* | `(StoreId, ProductId, Id)` | AK / UNIQUE | Existing *(retire post-3B)* |
| `ProductVariants` | `AK_ProductVariants_CatalogId_ProductId_Id` | `(CatalogId, ProductId, Id)` | AK / UNIQUE | Stage 3B |
| `CatalogAttributeDefinitions` | `AK_CatalogAttrDefs_CatalogId_Id` | `(CatalogId, Id)` | AK / UNIQUE | Stage 3A |
| `StoreAttributeDefinitions` | `AK_StoreAttrDefs_StoreId_Id` | `(StoreId, Id)` | AK / UNIQUE | Stage 3A |
| `Categories` | `AK_Categories_StoreId_Id` | `(StoreId, Id)` | AK / UNIQUE | Existing |
| `StoreListings` | `AK_StoreListings_StoreId_Id` | `(StoreId, Id)` | AK / UNIQUE | Stage 3B |
| `StoreListings` | `AK_StoreListings_StoreId_Id_ProductId` | `(StoreId, Id, ProductId)` | AK / UNIQUE | Stage 3B |
| `StoreListings` | `AK_StoreListings_MerchantId_StoreId_Id` | `(MerchantAccountId, StoreId, Id)` | AK / UNIQUE | Stage 3B |
| `StoreVariantOffers` | `AK_StoreVariantOffers_Store_Listing_Id` | `(StoreId, StoreListingId, Id)` | AK / UNIQUE | Stage 3B |
| `StoreVariantOffers` | `AK_StoreVariantOffers_Store_Listing_Id_Prod_Var` | `(StoreId, StoreListingId, Id, ProductId, VariantId)` | AK / UNIQUE | Stage 3B |
| `Orders` | `AK_Orders_StoreId_Id` | `(StoreId, Id)` | AK / UNIQUE | Existing |
| `OrderItems` | `AK_OrderItems_StoreId_Id` | `(StoreId, Id)` | AK / UNIQUE | Existing |
| `OrderItems` | `AK_OrderItems_StoreId_OrderId_Id` | `(StoreId, OrderId, Id)` | AK / UNIQUE | Existing |
| `CustomerReturns` | `AK_CustomerReturns_StoreId_Id` | `(StoreId, Id)` | AK / UNIQUE | Existing |
| `StockCountSessions` | `AK_StockCountSessions_StoreId_Id` | `(StoreId, Id)` | AK / UNIQUE | Existing |

---

## 4. Target Foreign Key Relationship Matrix

| Dependent Table | Ordered FK Columns | Principal Table (Exact Key) | Nullability | Delete | Stage |
|---|---|---|---|---|---|
| `Stores` | `(MerchantAccountId)` | `MerchantAccounts(Id)` | `NOT NULL` | `Restrict` | Stage 1 |
| `MerchantAccountMemberships` | `(MerchantAccountId)` / `(UserId)` | `MerchantAccounts(Id)` / `AspNetUsers(Id)` | `NOT NULL` | `Restrict` | Stage 2 |
| `StoreMemberships` | `(MerchantAccountId, MerchantAccountMembershipId)` | `MerchantAccountMemberships(MerchantAccountId, Id)` | `NOT NULL` | `Restrict` | Stage 2 |
| `StoreMemberships` | `(MerchantAccountId, StoreId)` | `Stores(MerchantAccountId, Id)` | `NOT NULL` | `Restrict` | Stage 2 |
| `StoreCustomerProfiles` | `(StoreId)` / `(AppUserId)` | `Stores(Id)` / `AspNetUsers(Id)` | `AppUserId NULL` | `Restrict` | Stage 2 |
| `Catalogs` | `(MerchantAccountId)` / `(PrimaryVerticalId)` | `MerchantAccounts(Id)` / `CommerceVerticals(Id)` | `NOT NULL` | `Restrict` | Stage 3A |
| `CatalogAttributeDefinitions` | `(CatalogId)` | `Catalogs(Id)` | `NOT NULL` | `Restrict` | Stage 3A |
| `StoreAttributeDefinitions` | `(StoreId)` | `Stores(Id)` | `NOT NULL` | `Restrict` | Stage 3A |
| `StoreSupportedVerticals` | `(StoreId)` / `(VerticalId)` | `Stores(Id)` / `CommerceVerticals(Id)` | `NOT NULL` | `Cascade`/`Restrict` | Stage 3A |
| `StoreVerticalProfiles` | `(StoreId, PrimaryVerticalId)` | `StoreSupportedVerticals(StoreId, VerticalId)` | `NOT NULL` | `Restrict` | Stage 3A |
| `ProductGroups` *(future deferred)* | `(StoreId)` | `Stores(Id)` | `NOT NULL` | `Restrict` | Future WP *(post-Stage 3B)* |
| `ProductGroupMembers` *(future deferred)* | `(StoreId, ProductGroupId)` / `(StoreId, StoreListingId)` | `ProductGroups(StoreId, Id)` / `StoreListings(StoreId, Id)` | `NOT NULL` | `Cascade` / `Restrict` | Future WP *(post-Stage 3B)* |
| `StoreCatalogs` | `(MerchantAccountId, StoreId)` | `Stores(MerchantAccountId, Id)` | `NOT NULL` | `Restrict` | Stage 3A |
| `StoreCatalogs` | `(MerchantAccountId, CatalogId)` | `Catalogs(MerchantAccountId, Id)` | `NOT NULL` | `Restrict` | Stage 3A |
| **`CatalogProductMappings`** *(1:1 transitional)* | `(StoreId, ProductId)` | `Products(StoreId, Id)` | `NOT NULL` | `Restrict` | Stage 3A |
| **`CatalogProductMappings`** *(1:1 transitional)* | `(MerchantAccountId, StoreId, CatalogId)` | `StoreCatalogs(MerchantAccountId, StoreId, CatalogId)` | `NOT NULL` | `Restrict` | Stage 3A |
| **`CatalogVariantMappings`** *(1:1 transitional)* | `(StoreId, ProductId, VariantId)` | `ProductVariants(StoreId, ProductId, Id)` | `NOT NULL` | `Restrict` | Stage 3A |
| **`CatalogVariantMappings`** *(1:1 transitional)* | `(ProductId, CatalogId, MerchantAccountId)` | `CatalogProductMappings(ProductId, CatalogId, MerchantAccountId)` | `NOT NULL` | `Restrict` | Stage 3A |
| **`MerchantBrandMappings`** *(source side — Stage 3A)* | `(SourceStoreId, SourceBrandId)` / `(MerchantAccountId, SourceStoreId)` | `Brands(StoreId, Id)` / `Stores(MerchantAccountId, Id)` | `NOT NULL` | `Restrict` | Stage 3A |
| **`MerchantBrandMappings`** *(target side — deferred to Stage 3B)* | `(MerchantAccountId, TargetBrandId)` | `Brands(MerchantAccountId, Id)` *(created in Stage 3B)* | `NOT NULL` | `Restrict` | **Stage 3B** |
| `Brands` | `(MerchantAccountId)` | `MerchantAccounts(Id)` | `NOT NULL` | `Restrict` | Stage 3B |
| `MediaAssets` | `(MerchantAccountId)` | `MerchantAccounts(Id)` | `NOT NULL` | `Restrict` | Stage 3A/3B |
| `Products` | `(MerchantAccountId, CatalogId)` | `Catalogs(MerchantAccountId, Id)` | `NOT NULL` | `Restrict` | Stage 3B |
| `Products` | `(MerchantAccountId, BrandId)` | `Brands(MerchantAccountId, Id)` | `BrandId NULL` | `Restrict` | Stage 3B |
| `ProductVariants` | `(CatalogId, ProductId)` | `Products(CatalogId, Id)` | `NOT NULL` | `Restrict` | Stage 3B |
| `StoreListings` | `(MerchantAccountId, StoreId, CatalogId)` | `StoreCatalogs(MerchantAccountId, StoreId, CatalogId)` | `NOT NULL` | `Restrict` | Stage 3B |
| `StoreListings` | `(MerchantAccountId, CatalogId, ProductId)` | `Products(MerchantAccountId, CatalogId, Id)` | `NOT NULL` | `Restrict` | Stage 3B |
| `StoreVariantOffers` | `(StoreId, StoreListingId, ProductId)` | `StoreListings(StoreId, Id, ProductId)` | `NOT NULL` | `Restrict` | Stage 3B |
| `StoreVariantOffers` | `(CatalogId, ProductId, VariantId)` | `ProductVariants(CatalogId, ProductId, Id)` | `NOT NULL` | `Restrict` | Stage 3B |
| `StoreListingCategories` | `(StoreId, StoreListingId)` / `(StoreId, CategoryId)` | `StoreListings(StoreId, Id)` / `Categories(StoreId, Id)` | `NOT NULL` | `Cascade`/`Restrict` | Stage 3B |
| `ProductMedia` | `(MerchantAccountId, CatalogId, ProductId)` / `(MerchantAccountId, MediaAssetId)` | `Products(MerchantAccountId, CatalogId, Id)` / `MediaAssets(MerchantAccountId, Id)` | `NOT NULL` | `Cascade`/`Restrict` | Stage 3B |
| **`ProductVariantMedia`** *(Merchant-proven)* | `(MerchantAccountId, CatalogId, ProductId)` + `(CatalogId, ProductId, VariantId)` + `(MerchantAccountId, MediaAssetId)` | `Products(MerchantAccountId, CatalogId, Id)` + `ProductVariants(CatalogId, ProductId, Id)` + `MediaAssets(MerchantAccountId, Id)` | `NOT NULL` | `Restrict`/`Cascade`/`Restrict` | Stage 3B |
| `StoreListingMedia` | `(MerchantAccountId, StoreId, StoreListingId)` / `(MerchantAccountId, MediaAssetId)` | `StoreListings(MerchantAccountId, StoreId, Id)` / `MediaAssets(MerchantAccountId, Id)` | `NOT NULL` | `Cascade`/`Restrict` | Stage 3B |
| `ProductAttributeValues` | `(CatalogId, ProductId)` / `(CatalogId, AttributeDefinitionId)` | `Products(CatalogId, Id)` / `CatalogAttributeDefinitions(CatalogId, Id)` | `NOT NULL` | `Cascade`/`Restrict` | Stage 3A/3B |
| `VariantAttributeValues` | `(CatalogId, ProductId, VariantId)` / `(CatalogId, AttributeDefinitionId)` | `ProductVariants(CatalogId, ProductId, Id)` / `CatalogAttributeDefinitions(CatalogId, Id)` | `NOT NULL` | `Cascade`/`Restrict` | Stage 3A/3B |
| `StoreListingAttributeValues` | `(StoreId, StoreListingId)` / `(StoreId, StoreAttributeDefinitionId)` | `StoreListings(StoreId, Id)` / `StoreAttributeDefinitions(StoreId, Id)` | `NOT NULL` | `Cascade`/`Restrict` | Stage 3B |
| `InventoryItems` | `(StoreId, StoreListingId, ProductId)` / `(StoreId, StoreListingId, StoreVariantOfferId, ProductId, VariantId)` | `StoreListings(StoreId, Id, ProductId)` / `StoreVariantOffers(StoreId, StoreListingId, Id, ProductId, VariantId)` | `OfferId/VariantId NULL` | `Restrict` | Stage 3B |
| `CartItems` | `(StoreId, StoreListingId, ProductId)` / `(StoreId, StoreListingId, StoreVariantOfferId, ProductId, VariantId)` | `StoreListings(StoreId, Id, ProductId)` / `StoreVariantOffers(StoreId, StoreListingId, Id, ProductId, VariantId)` | `OfferId/VariantId NULL` | `Restrict` | Stage 3B |
| `CustomerSavedProducts` | `(StoreId, StoreListingId)` | `StoreListings(StoreId, Id)` | `NOT NULL` | `Restrict` | Stage 3B |
| `InventoryAdjustments` | `(StoreId, StoreListingId, ProductId)` / `(StoreId, StoreListingId, StoreVariantOfferId, ProductId, VariantId)` | `StoreListings(StoreId, Id, ProductId)` / `StoreVariantOffers(StoreId, StoreListingId, Id, ProductId, VariantId)` | `OfferId/VariantId NULL` | `Restrict` | Stage 3B |
| `StockCountLines` | `(StoreId, StoreListingId, ProductId)` / `(StoreId, StoreListingId, StoreVariantOfferId, ProductId, VariantId)` | `StoreListings(StoreId, Id, ProductId)` / `StoreVariantOffers(StoreId, StoreListingId, Id, ProductId, VariantId)` | `OfferId/VariantId NULL` | `Restrict` | Stage 3B |
| `OrderItems` *(header)* | `(StoreId, OrderId)` | `Orders(StoreId, Id)` | `NOT NULL` | `Restrict` | Existing |
| `OrderItems` *(Combined A+B)* | `(CatalogId, ProductId)` / `(CatalogId, ProductId, VariantId)` | `Products(CatalogId, Id)` / `ProductVariants(CatalogId, ProductId, Id)` | `VariantId NULL` | `Restrict` | Stage 3B |
| `OrderItems` *(Combined A+B)* | `(StoreId, StoreListingId, ProductId)` / `(StoreId, StoreListingId, StoreVariantOfferId, ProductId, VariantId)` | `StoreListings(StoreId, Id, ProductId)` / `StoreVariantOffers(StoreId, StoreListingId, Id, ProductId, VariantId)` | `OfferId/VariantId NULL` | `Restrict` | Stage 3B |
| `CustomerReturnItems` *(order link)* | `(StoreId, OrderItemId)` | `OrderItems(StoreId, Id)` | `NOT NULL` | `Restrict` | Existing |
| `ProductOptions`, `ProductOptionValues`, `ProductVariantOptionValues`, `ProductImages → MediaAssets`, `CustomerReturnItems.RestockedVariantId` | **Stage 3B implementation-discovery required** — exact target migration contracts to be finalized in the Stage 3B implementation brief before DDL changes. | — | — | — | Stage 3B |

---

## 5. Commerce Domain Specification v1 — Phase 1.4 Alignment (`2026-12-28`)

> **Governance boundary:** This section consolidates the validated **Target Architecture** extensions and the `2026-12-28` owner-approved `DB-05`–`DB-12` decisions. It does **not** alter accepted `ADR-018` (`2026-12-27`) or `ADR-019` (`2026-12-24`; D3 unchanged) clauses and does **not** authorize `M1` implementation or schema migrations. Findings **`F-02`**, **`F-03`**, and **`F-04`** are **`OWNER-RESOLVED — DESIGN APPROVED; IMPLEMENTATION VALIDATION PENDING`** (Stage 3A/3B not executed or accepted). Merchant Dashboard and Platform Admin Dashboard remain frozen; existing Typography and Color Palette (`web/src/styles/base/tokens.css`) remain locked; the experimental NexaCore storefront is **not** a domain constraint.

### 5.1 Decision Status Vocabulary

| Status | Meaning |
|---|---|
| **`ACCEPTED ADR`** | Approved in a formally accepted ADR (`ADR-018` / `ADR-019`). |
| **`IMPLEMENTED AND VERIFIED`** | Exists in source code with traceable verification evidence. |
| **`OWNER_APPROVED_BY_EXPLICIT_CONVERSATION`** | Explicitly approved by the Project Owner in conversation (`DB-05`–`DB-12`, `2026-12-28`). Authorizes target documentation alignment only; does **not** constitute a new formal ADR acceptance or authorize implementation. |
| **`OWNER-RESOLVED — DESIGN APPROVED; IMPLEMENTATION VALIDATION PENDING`** | Design resolution approved by the Project Owner for an architecture finding (`F-02`/`F-03`/`F-04`). Implementation, migration, and runtime verification remain pending. |
| **`ADR AMENDMENT REQUIRED`** | Proposal conflicts with an existing accepted ADR and requires formal amendment + owner sign-off. |
| **`OPEN`** | Insufficient evidence or unresolved business/technical decision. |
| **`DEFERRED`** | Intentionally postponed beyond the initial Model C foundation. |
| **`REJECTED`** | Explicitly rejected by an approved decision or documented evaluation. |

### 5.2 Aggregate Boundaries (Conceptual Target)

| Aggregate Root | Owned Inside Transaction Boundary | References by ID Only | Cross-Aggregate Coordination |
|---|---|---|---|
| `MerchantAccount` | Account metadata and lifecycle status | `Store`s, `Catalog`s, `Brand`s, `MediaAsset`s | Single account |
| `Store` | `StoreSettings`, `StoreVerticalProfile`, `StoreSupportedVerticals`, `StoreCatalog` attachments | `MerchantAccountId`, `CatalogId`s | Cross-Store default transfer locks **both** `Stores` rows in ascending `Id` order |
| `Catalog` | `CatalogProductType`s (`DB-05` `OWNER_APPROVED_BY_EXPLICIT_CONVERSATION`), `CatalogAttributeDefinition`s, `CatalogAttributeEnumValues` (`DB-06`) | `MerchantAccountId`, `PrimaryVerticalId` | Single Catalog |
| `Product` | `ProductOption`s, `ProductOptionValue`s, `ProductVariant`s, `ProductAttributeValue`s, `VariantAttributeValue`s, `ProductMedia`, `ProductVariantMedia` | `CatalogId`, `BrandId`, `MediaAssetId`, `TaxonomyNodeId?` | Single Product |
| `StoreListing` | `StoreVariantOffer`s, `StoreListingCategory` links, `StoreListingAttributeValue`s, `StoreListingMedia` | `StoreId`, `CatalogId`, `ProductId`, `VariantId`, `CategoryId` | Acquires `UPDLOCK, HOLDLOCK` on parent `StoreListings` row for conversion/offer ops |
| `InventoryItem` | `OnHand`, `Reserved`, `RowVersion` (mutations append `InventoryAdjustment`) | `StoreId`, `StoreListingId`, `StoreVariantOfferId?` | Parent `StoreListing` locked during simple-to-variant transitions |
| `Cart` | `CartItem`s, `RowVersion` | `StoreId`, `CustomerId`, `StoreListingId`, `StoreVariantOfferId?` | Parent-first lock order preserved |
| `Order` | `OrderItem`s, `OrderStatusHistory`, `FulfillmentAttempt`s | `StoreId`, `CustomerId`, `CatalogId`, `ProductId`, `VariantId?`, `StoreListingId`, `StoreVariantOfferId?` | Durable idempotency and immutable snapshots preserved |

### 5.3 Anti-Conflation Glossary Rules

The target domain strictly separates:
- **`StoreType`** (`Physical` / `OnlineOnly` fulfillment semantics) vs. **`CommerceVertical`** (industry classification).
- **`ProductTaxonomy`** (canonical "what the product is" tree; internal neutral tree recommended first, external provider `DEFERRED`) vs. **`CatalogProductType`** (authoring/validation schema) vs. **`Store Category`** (Store merchandising navigation).
- **`Attribute`** (typed product/variant fact) vs. **`ProductOption`** (shopper-selectable variant axis).
- **`ProductVariant`** (actual sellable SKU/stock configuration, independent of current stock) vs. **`ProductModifier`** (non-inventory customization snapshot; `DEFERRED`).
- **`Brand`** (commercial label, `MerchantAccount`-owned) vs. **`Manufacturer`** (producer issuing `MPN`; `OPEN`: string vs. entity).
- **`Collection`** (curated/rule-driven merchandising group; `DEFERRED`) vs. **`ProductGroup`** (presentation-only grouping of distinct `StoreListing`s from one Store; `DEFERRED`).
- **`Store`** (operational scope) vs. **`SalesChannel`** (where/how a Store sells; `DEFERRED` to Stage 4).
- **`StoreCapability`** (feature enablement) vs. **`Authorization`** (runtime membership/resource permission check) vs. **`Entitlement`** (commercial plan allowance; `DEFERRED`).

### 5.4 Validated Target Extensions & Open Decisions

| Topic | Conceptual Rule / Recommendation | Status |
|---|---|---|
| **Product Types (`DB-05`)** | Optional `PlatformProductTypeTemplate` copied on provision into catalog-owned `CatalogProductType` (carrying `SourceTemplateId` + `SourceTemplateVersion`). Every `Product` references **exactly one** `CatalogProductType`, including a lightweight `General` fallback per Catalog (not forced on every Product). Template updates never silently mutate merchant schemas. Reclassification is an explicit, validated, transactional Domain operation; independent of `ProductTaxonomy` and Store `Category`. | `OWNER_APPROVED_BY_EXPLICIT_CONVERSATION` (`2026-12-28`) |
| **Attribute Storage (`DB-06`)** | **Hybrid Typed Relational:** typed relational value storage across `ProductAttributeValues`, `VariantAttributeValues`, and `StoreListingAttributeValues`; controlled `CatalogAttributeEnumValues` table (with localized labels); multi-valued attributes as individual relational rows; bounded JSON strictly for non-authoritative metadata (`ValidationRulesJson`, `DisplayConfigJson`). `AK(CatalogId, Id, Scope, DataType)` enforces Scope + DataType consistency in SQL Server. No unrestricted JSON or untyped EAV. Workload-driven indexes only; SQL Server 2022 baseline compatibility. | `OWNER_APPROVED_BY_EXPLICIT_CONVERSATION` (`2026-12-28`) |
| **Product Taxonomy (`DB-08`)** | Provider-neutral, versioned `TaxonomySchemes` / `TaxonomyReleases` / `TaxonomyNodes` (`ParentNodeId` + `hierarchyid` `Path`) / `TaxonomyNodeTranslations`, with Catalog-owned `ProductClassifications` pinned to exact Scheme + Release + Node (at most one primary per Scheme; optional; multiple independent Schemes allowed). Published releases are immutable; importers create Draft releases with source evidence. Independent of `CatalogProductType`, Store `Category`, `CommerceVertical`, and authorization. External provider mapping engine remains `DEFERRED`. | `OWNER_APPROVED_BY_EXPLICIT_CONVERSATION` (`2026-12-28`) |
| **Dynamic Facets (`DB-07`)** | Separate `CatalogAttributeDefinition.IsFilterable` (technical eligibility) from Store-scoped `FacetConfigurations` (Store-wide defaults & Category-specific overrides incl. explicit hide `IsVisible = 0`, allow-listed single source, `FacetKind`: `Terms` / `Range` / `Boolean`). **OR within facet, AND across facets.** **Variant-aware filtering:** multi-option filters (e.g., `Size = M` + `Color = Black`) must match the **same eligible active Variant/`StoreVariantOffer`**. Default facet counts = `COUNT(DISTINCT StoreListingId)`. Cross-Catalog attributes are never auto-merged. | `OWNER_APPROVED_BY_EXPLICIT_CONVERSATION` (`2026-12-28`) |
| **Variant Existence & Simple-to-Variant Transition** | Simple products have zero variants (no synthetic default variant). Variant existence is **independent of current stock** (`OnHand = 0` remains valid). Do not auto-generate full Cartesian combinations. Transitioning a simple listing to variants acquires `UPDLOCK, HOLDLOCK` on `StoreListings`, **blocks or explicitly invalidates active simple `CartItems`** (never silently reinterprets them), transfers/reconciles simple stock, and preserves historical `OrderItems`, `InventoryAdjustments`, and `StockCountLines`. | `ACCEPTED ADR` (`ADR-019` D3/Section 2.1) + `RECOMMENDED — OWNER APPROVAL REQUIRED` |
| **StoreListing & StoreVariantOffer Uniqueness** | Enforce one `StoreListing` per `(StoreId, ProductId)` and one `StoreVariantOffer` per `(StoreId, StoreListingId, VariantId)`. Composite FKs prove same-`Catalog`/same-`Product`/same-`MerchantAccount` ownership. | `RECOMMENDED — OWNER APPROVAL REQUIRED` |
| **Default Catalog Exclusivity vs. Sharing (`DB-09`)** | **Accepted `ADR-019` D3 UNCHANGED:** A `Catalog` may be Default for at most one `Store` per `MerchantAccount` (`UX_StoreCatalogs_MerchantAccountId_CatalogId_IsDefault` preserved). Same-`MerchantAccount` non-default sharing allowed via explicit `StoreCatalog` attachments (no auto-listing / auto-publishing). Cross-`MerchantAccount` sharing prohibited. Editing shared canonical data requires `MerchantAccount`-level Catalog Management authorization (`StoreMembership` alone is insufficient). Allowing multiple Default owners for one Catalog is **REJECTED**. | `OWNER_APPROVED_BY_EXPLICIT_CONVERSATION` (`2026-12-28`; preserves `ADR-019` D3) |
| **Pricing & Compare-At Resolution** | `EffectivePrice = StoreVariantOffer.Price ?? StoreListing.Price`. `EffectiveCompareAtPrice` resolves via `CompareAtPriceMode`: `None → NULL`, `Override → Offer.CompareAtPrice`, `InheritListing → Listing.CompareAtPrice`. `IsOnSale` is true **only** when `EffectiveCompareAtPrice > EffectivePrice`. Promotions/discounts remain a separate future module (`DEFERRED`). | `ACCEPTED ADR` (`ADR-019` D4) + `RECOMMENDED — OWNER APPROVAL REQUIRED` |
| **Unit of Measure & Quantity Precision (`DB-10`)** | Separate `NetContent`, `SalesUnit`, `InventoryUnit` (UN/CEFACT Rec 20 codes, e.g., `KGM`, `GRM`, `LTR`, `MTR`, `PCE`), `ConversionFactor decimal(18,8)` (`InventoryQuantity = SalesQuantity × ConversionFactor`), `OrderQuantityIncrement decimal(18,6)` (`> 0`), and `UnitPriceBasis`. Unified **`decimal(18,6)`** quantity precision across orders, inventory, adjustments, stock counts, and historical snapshots *(supersedes earlier `decimal(18,3)` recommendation)*. Monetary precision remains separate at **`decimal(19,4)`**. No `float`/`double`. | `OWNER_APPROVED_BY_EXPLICIT_CONVERSATION` (`2026-12-28`) |
| **Dual SKU Registries (`DB-11`)** | Two independent namespaces: `CatalogSkuRegistry` (`Products` + `ProductVariants`, PK `(CatalogId, NormalizedSku)`) and `StoreSkuRegistry` (`StoreListings` + `StoreVariantOffers`, PK `(StoreId, NormalizedSku)`), with real nullable relational owner FKs, deterministic normalization, and set-based DML triggers (preserving existing triggers through Stage 3A; cutover in Stage 3B). Historical `OrderItem` captures exact sold identity SKU only (no fallback from Variant/Offer to parent). `GTIN`/`MPN` remain separate. | `OWNER_APPROVED_BY_EXPLICIT_CONVERSATION` (`2026-12-28`) |
| **Media Assets** | `MerchantAccount`-owned `MediaAsset` linked via `ProductMedia`, `ProductVariantMedia`, and `StoreListingMedia` (ordering and localized `AltText` live on the link). Note: record reuse avoids database duplication but does **not** guarantee physical object-storage byte deduplication without content-addressing. | `ACCEPTED ADR` (`ADR-019` D3) |
| **Order Historical Snapshots (`DB-12 / F-04`)** | Immutable purchase-time snapshots (`ProductNameSnapshot`, exact sold `CatalogSkuSnapshot`/`StoreSkuSnapshot`, `VariantSummarySnapshot`, `SalesUnitCode`, `InventoryUnitCode`, `ConversionFactorSnapshot`, `Quantity decimal(18,6)`, `ConvertedInventoryQuantity decimal(18,6)`, `EffectiveUnitPriceSnapshot`, `EffectiveCompareAtPriceSnapshot`, `DiscountAllocation`, `TaxAmount`, `LineTotal`; order-level `CurrencyCode` stays on `Orders`), plus relational `OrderItemSelectedOptions` and `OrderItemDiscountAllocations`, Combined A+B `RESTRICT` traceability FKs, and set-based SQL Server immutability triggers (allowing only `InventoryReservationStatus` operational transitions). | `OWNER-RESOLVED — DESIGN APPROVED; IMPLEMENTATION VALIDATION PENDING` (`2026-12-28`) |
| **Storefront Experience Configuration** | Separate presentation domain (`StoreThemeConfig`, `StorePageTemplate`, `StorePageInstance`, `StoreSectionInstance`, `NavigationConfiguration`), inspired by Shopify Sections/JSON Templates. Must preserve locked Typography and Color Palette (`web/src/styles/base/tokens.css`). | `DEFERRED` *(post-Stage 3B)* |
| **Architecture Review Findings (`DB-12`: `F-02`, `F-03`, `F-04`)** | `F-02`: `Product.(Id, MerchantAccountId, CatalogId)` and `ProductVariant.(CatalogId, ProductId, Id)` immutable (set-based `AFTER UPDATE` trigger post-backfill; no-op allowed; wrong-Catalog fix = create new Product & archive old). `F-03`: Every persisted Store (incl. Draft) gets exactly one Default Catalog in an atomic provisioning tx; activation validates without creating/repairing; legacy fallback stays `General Retail` + `NeedsSelection`. `F-04`: Immutable `OrderItems` snapshots + Combined A+B `RESTRICT` FKs + set-based triggers. | `OWNER-RESOLVED — DESIGN APPROVED; IMPLEMENTATION VALIDATION PENDING` (`2026-12-28`) |
| **Rejected Approaches** | Per-vertical database schemas/application forks; pure JSON storage for filterable/integrity-sensitive commercial facts; generic runtime plugin/scripting engines; tenant-name-based UI branching (`isNexaCoreStore`); multiple Default Catalog owners for one Catalog (`DB-09`); silent `Product.CatalogId` transfer (`F-02`). | `REJECTED` |

---

## 6. Official Reference Basis
- Microsoft Learn: [EF Core 10 What's New](https://learn.microsoft.com/en-us/ef/core/what-is-new/ef-core-10.0/whatsnew), [EF Core 10 Foreign & Principal Keys](https://learn.microsoft.com/en-us/ef/core/modeling/relationships/foreign-and-principal-keys?view=efcore-10.0), [Alternate Keys](https://learn.microsoft.com/en-us/ef/core/modeling/keys?view=efcore-10.0), [SQL Server Filtered Indexes](https://learn.microsoft.com/en-us/sql/relational-databases/indexes/create-filtered-indexes?view=sql-server-ver17), [SQL Server Foreign Keys](https://learn.microsoft.com/en-us/sql/relational-databases/tables/create-foreign-key-relationships?view=sql-server-ver17), [CREATE TABLE (CHECK constraint limits)](https://learn.microsoft.com/en-us/sql/t-sql/statements/create-table-transact-sql), [CREATE JSON INDEX (Transact-SQL)](https://learn.microsoft.com/en-us/sql/t-sql/statements/create-json-index-transact-sql).
- commercetools: [Product Types](https://docs.commercetools.com/api/projects/productTypes).
- Shopify: [Theme Sections](https://shopify.dev/docs/storefronts/themes/architecture/sections), [JSON Templates](https://shopify.dev/docs/storefronts/themes/architecture/templates/json-templates).
- Saleor: [Documentation](https://docs.saleor.io/) *(Product Types, Attributes, Channels, Warehouses)*.
- Vendure: [Documentation](https://docs.vendure.io/) *(Products, Variants, Facets, Channels, Pricing, Stock Locations)*.
- BigCommerce: [Developer Documentation](https://developer.bigcommerce.com/) *(Variants vs. Modifiers, Catalog)*.
- GS1: [GTIN Management Standard](https://www.gs1.org/standards/id-keys/gtin), [Difference between GTIN, EAN, and UPC](https://support.gs1.org/support/solutions/articles/43000734124-what-is-the-difference-between-a-gs1-gtin-a-barcode-ean-and-a-upc-) *(RetailFlow validates/consumes optional `GTIN-8`/`12`/`13`/`14`; it is not a GS1 allocation authority)*.

*Reference verification date: `2026-12-28`.*
