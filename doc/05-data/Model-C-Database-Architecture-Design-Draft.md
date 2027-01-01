# RetailFlow — Model C Physical Database Architecture Design (Draft)

> **Status:** **`OWNER_APPROVED_BY_EXPLICIT_CONVERSATION (DB-05–DB-12; 2026-12-28) — DESIGN SPECIFICATION ONLY — NO IMPLEMENTATION AUTHORIZED`**
> **Date:** `2026-12-28` *(Consolidated Owner-Approved Decisions Documentation & Cross-Document Alignment)*
> **Reference Verification Date:** `2026-12-28`
> **Governance Status (unchanged):** `ADR-018 = ACCEPTED (2026-12-27)` | `ADR-019 = ACCEPTED (2026-12-24; D3 UNCHANGED)` | `M0-OP4 = CLOSED` | `M0 = HOLD` | `M1 = BLOCKED` | `PRODUCTION_READINESS = BLOCKED`
> **Architecture Findings (`DB-12`):** `F-02 = OWNER-RESOLVED — DESIGN APPROVED; IMPLEMENTATION VALIDATION PENDING` | `F-03 = OWNER-RESOLVED — DESIGN APPROVED; IMPLEMENTATION VALIDATION PENDING` | `F-04 = OWNER-RESOLVED — DESIGN APPROVED; IMPLEMENTATION VALIDATION PENDING`
> **Important:** This is an **owner-approved target design specification**, NOT executable DDL, NOT an EF Core migration, NOT a formal new ADR acceptance, and NOT authorization to modify source code or any database. Live database schema state remains **Unverified**.
> **Greenfield / Empty-DB Qualification (`2026-12-31`):** For the clean local development database `localhost/RetailFlowProduct` (`2026-12-29 15:58:48.917`, `0` tenant/experimental rows; reference rows only: `AspNetRoles=3`, `Currencies=8`), legacy-data backfill/reconciliation risks are **`Conditional / Not Applicable to Current Empty Database`** (not permanently closed; re-evaluated for any non-empty environment or Production). Do **not** generalize to other environments/Production. All schema, FK, trigger, concurrency, security, and tenant-isolation requirements remain unchanged; **`Model C Stage 3 = PROHIBITED`**, **`M0 = HOLD`**, **`M1 = BLOCKED`**, **`PRODUCTION_READINESS = BLOCKED`**.

---

## 1. Executive Summary

This updated specification translates RetailFlow's accepted **Model C** architecture ([ADR-018](../02-architecture/adr/ADR-018-Multi-Vertical-Commerce-Core-and-Catalog.md) + [ADR-019](../02-architecture/adr/ADR-019-ADR-018-Model-C-Amendment.md)) and the Project Owner's explicitly approved **`DB-05` through `DB-12`** decisions (`2026-12-28`, recorded in [ADR-018-Owner-Decision-Proposal.md](../00-governance/ADR-018-Owner-Decision-Proposal.md)) into a consolidated **Physical Database Architecture Design** for SQL Server (baseline compatibility: **SQL Server 2022**) and EF Core `10.0.16`.

Key owner-approved decisions consolidated in this revision:
- **`DB-05` (`CatalogProductType`):** Every `Product` references exactly one Catalog-owned `CatalogProductType` (including lightweight `General` fallback per Catalog), copy-on-provision from optional platform templates, independent of taxonomy and Store Categories.
- **`DB-06` (Hybrid Typed Relational Attributes):** Typed relational storage across `ProductAttributeValues`, `VariantAttributeValues`, and `StoreListingAttributeValues`, controlled `CatalogAttributeEnumValues` table, multi-valued facts as individual rows, bounded JSON strictly for non-authoritative metadata, workload-driven indexes.
- **`DB-07` (`FacetConfigurations`):** Explicit Store-wide and Category-specific facet policies separated from `IsFilterable`, typed sources & kinds (`Terms`/`Range`/`Boolean`), OR-within/AND-across semantics, same-eligible-offer Variant matching, and `COUNT(DISTINCT StoreListingId)`.
- **`DB-08` (Product Taxonomy):** Provider-neutral, versioned `TaxonomySchemes` / `TaxonomyReleases` / `TaxonomyNodes` (`ParentNodeId` + `hierarchyid` `Path`) / `TaxonomyNodeTranslations` / `ProductClassifications` with immutable published releases.
- **`DB-09` (Catalog Sharing & Default Exclusivity):** Preserves accepted **`ADR-019` D3 unchanged** — exclusive Default Catalog per Store within `MerchantAccount`, both filtered unique indexes retained, non-default same-account sharing allowed, no cross-account sharing, MerchantAccount-level auth required for canonical edits.
- **`DB-10` (UoM & Quantity Precision):** Unified **`decimal(18,6)`** quantity precision (replacing earlier `decimal(18,3)` recommendation), separate **`decimal(19,4)`** monetary precision, separate `SalesUnit` / `InventoryUnit` (UN/CEFACT Rec 20 codes), `ConversionFactor decimal(18,8)`, `OrderQuantityIncrement decimal(18,6)`, and separate `NetContent`.
- **`DB-11` (Dual SKU Registry):** Independent `CatalogSkuRegistry` (`Products` + `ProductVariants`) and `StoreSkuRegistry` (`StoreListings` + `StoreVariantOffers`) namespaces with real relational owner FKs, set-based DML triggers, deterministic normalization, no fallback for missing historical OrderItem SKUs, and separate GTIN/MPN.
- **`DB-12` (`F-02`, `F-03`, `F-04`):** Owner-approved design resolutions for immutable `Product`/`ProductVariant` ownership (`F-02`), Draft Store atomic Default Catalog provisioning (`F-03`), and `OrderItems` immutable purchase-time snapshots + Combined A+B restrictive traceability + set-based immutability triggers (`F-04`). Implementation and migration verification remain pending.

Earlier Phase 2.0.1–2.0.4 integrity baselines remain preserved: nullable composite FK paired-nullability `CHECK`s, exact principal candidate keys (incl. `AK_SVO_Store_Listing_Id`), Featured Listing filtered index `(StoreId, Id) WHERE Status = 2 AND IsFeatured = 1`, `StoreVariantOffer` cross-table pricing semantics, and verified SQL Server 2022 trigger/JSON facts.

---

## 2. Verified Repository Baseline

| Fact | Verified Value | Evidence Source |
|---|---|---|
| Repository root | `C:\Users\ayhm3\source\RetailFlow` | Local checkout |
| Active documentation branch | `docs/model-c-domain-and-db-architecture-design` (tracking `origin/docs/model-c-domain-and-db-architecture-design`) | `git branch --show-current` |
| Previously published documentation commit | `06255d86c05247bb33b510dc24ae152bc57e98c8` (`docs(architecture): align Model C domain spec and add Phase 2.0.1 DB architecture draft`) | `git rev-parse HEAD` (pre-Phase 2.0.2) |
| `main` source baseline | `54bb5f0e00b3df6fa0c01785db7767ca29c3b49a` (`chore(deps): bump lucide-react from 1.94.0 to 1.96.0 in /web (#151)`) | `git rev-parse origin/main` |
| Phase 2.0.2 commit | `ae3cb0aafa015ccb6f0a7feccef8ac1e44c22068` | Branch history |
| Phase 2.0.3 verification checkpoint | `18e1675ecd745cff3cd1a6575304a614e9b31c2a` | `git rev-parse HEAD` (pre-Phase 2.0.4) |
| Phase 2.0.4 commit | `72ff71088dec1a3ce2529600d02c33ae18a77e23` | Branch history |
| Pre-consolidation branch HEAD | `ed4e04f676bb24bd81d5a27dcb2e0892619845f0` | `git rev-parse HEAD` (rules update; `0` behind, `5` ahead of `origin/main`) |
| DB-05–DB-12 consolidation commit | `0ab91dd14018767e171f848bc6a0716ee1ccc696` | Branch history |
| Corrective audit commit | `4314336979e1f1798659cb206f8cc3abe806166f` | Branch history |
| Verified latest branch HEAD | `baf0913ca2487ef59d75a2dd13dce53b39d8a5af` (`0` behind, `8` ahead of `origin/main`) | `git rev-parse HEAD` (pre-final closure pass; clean before edits) |
| Prior architecture source review baseline | `dcedfe40c5f0656a5e61fe27f29702c6c612fb42` (zero backend/DB/Domain delta vs `54bb5f0`) | `git log -5 --oneline` |
| Committed documentation state | All Phase 1.4.3, Phase 2.0.1–2.0.4, and rules commits are **committed and pushed** on `docs/model-c-domain-and-db-architecture-design` (clean working tree before DB-05–DB-12 alignment) | `git status --short` |
| .NET / EF Core versions | `net10.0`, SDK `10.0.404`, `Microsoft.EntityFrameworkCore.SqlServer 10.0.16`, `Microsoft.AspNetCore.Identity.EntityFrameworkCore 10.0.16` | [global.json](../../global.json), [RetailFlow.Infrastructure.csproj](../../src/RetailFlow.Infrastructure/RetailFlow.Infrastructure.csproj) |
| SQL Server environments | CI uses SQL Server 2022 container; SQL Server 2025 (17.x) is **not** a mandatory baseline without owner approval | [Repository-Baseline.md](../00-governance/Repository-Baseline.md) |
| Live database schema | **Unverified** — no database connection executed | Read-only constraint |

---

## 3. Current Database Architecture (Source-Verified Snapshot)

Verified from `RetailFlowDbContextModelSnapshot.cs` and `src/RetailFlow.Infrastructure/Persistence/`:

| Metric | Current Count | Notes |
|---|---|---|
| `DbSet<T>` declarations | **42** | `40` public + `2` internal (`ProductSkuRegistryEntries`, `CartAddOperations`) |
| Unique `ToTable` mappings (snapshot) | **49** | Includes `AspNet*`, `DataProtectionKeys`, `PlatformAuditLogs` |
| EF Core migration classes | **53** | Excludes `*.Designer.cs` and snapshot |
| Fluent configuration files | **30** | `src/RetailFlow.Infrastructure/Persistence/Configurations/*.cs` |
| `HasForeignKey` calls | **76** | **45** composite (>1 column) |
| `HasCheckConstraint` declarations | **64** | Snapshot-verified |
| SQL Server triggers | **2** | `TR_Products_ProductSkuRegistry`, `TR_ProductVariants_ProductSkuRegistry` |
| `HasQueryFilter` usages in `src/` | **0** | Explicit `StoreId` predicates + composite FKs |

`MoneyPrecision` ([MoneyPrecision.cs](../../src/RetailFlow.Domain/Currencies/MoneyPrecision.cs)) enforces ISO 4217 `MinorUnit` (`0..4`; `Currency.MaxSupportedMinorUnit = 4`) without implicit rounding.

---

## 4. Target Physical Database Architecture

```text
Platform Reference (Global)
  ├── Currencies (existing)
  ├── CommerceVerticals (Stage 3A)
  ├── TaxonomySchemes → TaxonomyReleases → TaxonomyNodes (ParentNodeId + hierarchyid Path) → TaxonomyNodeTranslations (Stage 3A/3B — DB-08 OWNER_APPROVED)
  ├── PlatformProductTypeTemplates (Stage 3A — DB-05 OWNER_APPROVED, optional copy-on-provision)
  └── PlatformAttributeTemplates (Stage 3A)

Commercial Tenant Boundary (MerchantAccount 1:N Store)
  ├── MerchantAccounts (Stage 1)
  ├── MerchantAccountMemberships (Stage 2)
  ├── Brands (re-owned Store → MerchantAccount in Stage 3B)
  ├── MediaAssets (Stage 3A/3B)
  └── Catalogs (Stage 3A)
        ├── CatalogProductTypes (Stage 3A — DB-05 OWNER_APPROVED, incl. General fallback)
        ├── CatalogAttributeDefinitions (Stage 3A — DB-06 OWNER_APPROVED)
        ├── CatalogAttributeEnumValues (Stage 3A — DB-06 OWNER_APPROVED)
        ├── CatalogProductTypeAttributes (Stage 3A — DB-05 OWNER_APPROVED)
        ├── Products (re-owned in Stage 3B; ownership immutable per F-02)
        │     ├── ProductClassifications (Stage 3B — DB-08 OWNER_APPROVED)
        │     ├── ProductOptions & ProductOptionValues (Stage 3B discovery)
        │     ├── ProductVariants & ProductVariantOptionValues (Stage 3B; ownership immutable per F-02)
        │     ├── ProductAttributeValues / VariantAttributeValues (Stage 3B — DB-06 OWNER_APPROVED)
        │     └── ProductMedia / ProductVariantMedia (Stage 3B)
        └── CatalogSkuRegistry (Stage 3B — DB-11 OWNER_APPROVED)

Store Operational Boundary (StoreId retained on all operational tables)
  ├── Stores (existing; + MerchantAccountId in Stage 1; Draft Store gets Default Catalog per F-03)
  ├── StoreSettings (existing)
  ├── StoreMemberships (Stage 2)
  ├── StoreCustomerProfiles (Stage 2)
  ├── StoreSupportedVerticals & StoreVerticalProfiles (Stage 3A)
  ├── StoreCatalogs (Stage 3A; IsDefault bit — DB-09 preserves ADR-019 D3)
  ├── Categories (existing)
  ├── StoreAttributeDefinitions (Stage 3A)
  ├── FacetConfigurations (Stage 3B — DB-07 OWNER_APPROVED)
  ├── StoreListings (Stage 3B)
  │     ├── StoreVariantOffers (Stage 3B)
  │     ├── StoreListingCategories (Stage 3B)
  │     ├── StoreListingAttributeValues (Stage 3B — DB-06 OWNER_APPROVED)
  │     └── StoreListingMedia (Stage 3B)
  ├── StoreSkuRegistry (Stage 3B — DB-11 OWNER_APPROVED)
  ├── InventoryItems, InventoryAdjustments, StockCountSessions/Lines (Stage 3B; decimal(18,6) per DB-10)
  ├── Carts, CartItems, CheckoutRequests (Stage 3B; decimal(18,6) per DB-10)
  ├── Orders, OrderItems (Combined A+B; immutable snapshots per F-04)
  │     ├── OrderItemSelectedOptions (Stage 3B — F-04 OWNER_APPROVED)
  │     └── OrderItemDiscountAllocations (Stage 3B — F-04 OWNER_APPROVED)
  ├── OrderStatusHistories, FulfillmentAttempts/Items (existing)
  └── CustomerReturns, CustomerReturnItems (Stage 3B discovery)
```

*Deferred (excluded from Stage 1–3B DDL):* `SalesChannels`, `StockLocations`, `Regions/Markets` (Stage 4); `ProductGroups`/`ProductGroupMembers` (post-Stage 3B); `ProductModifiers`, `Collections`, Promotions engine, `StoreExperienceConfigurations`, and full external taxonomy mapping engine (`DB-08`).

---

## 5. Accepted `StoreCatalog`, Vertical Compatibility & `F-03` Draft Store Invariants (`ADR-019` D3, `DB-09`, `DB-12/F-03`)

1. **Every persisted `Store` — including Draft / Prelaunch Stores — has exactly one Default `Catalog`** (`StoreCatalogs.IsDefault bit NOT NULL DEFAULT (0)`). *(`DB-12/F-03` clarifies the target Draft Store lifecycle without altering accepted `ADR-019` D3 wording for active Stores.)*
2. **A `Catalog` may be Default for at most one `Store` within the same `MerchantAccount`** *(accepted **`ADR-019` D3 unchanged** — `DB-09` explicitly **rejects** allowing multiple Stores to designate the same Catalog as Default).*
3. **A `Store` may attach additional `Catalog`s as non-default** (`IsDefault = 0`) from the same `MerchantAccount`. Cross-`MerchantAccount` sharing is prohibited.
4. **Every attached `Catalog` must have its `PrimaryVerticalId` in that `Store`'s `StoreSupportedVerticals`.**
5. **The Default `Catalog`'s `PrimaryVerticalId` must match `StoreVerticalProfiles.PrimaryVerticalId`.**
6. **Sharing & Authorization (`DB-09`):** Attaching a `Catalog` to a `Store` must **NOT** automatically create `StoreListings` or publish `Products`. Because canonical `Product` and `ProductVariant` edits affect all attached Stores, editing shared canonical data requires **`MerchantAccount`-level Catalog Management authorization** (`StoreMembership` alone is insufficient). Store-specific prices, publication, inventory, categories, customers, orders, and operational records remain strictly `Store`-scoped.
7. **Atomic New Draft Store Provisioning (`DB-12/F-03`):** Within one atomic database transaction: (1) create `Store` in `Draft` status; (2) create `StoreVerticalProfile` with `SelectionStatus = Selected`; (3) insert matching `StoreSupportedVerticals` row; (4) create `Catalog` owned by the same `MerchantAccount`; (5) set `Catalog.PrimaryVerticalId` to the selected vertical; (6) attach via `StoreCatalogs` with `IsDefault = 1`; (7) commit only if all steps succeed (otherwise roll back completely).
8. **Store Activation & Legacy Fallback (`DB-12/F-03`):** Activation **validates** the already-existing Default `Catalog`, same-`MerchantAccount` ownership, `StoreVerticalProfile` / `Catalog.PrimaryVerticalId` compatibility, and required lifecycle conditions. Activation must **NOT** create or repair a missing Default `Catalog`. Legacy Stores without explicit merchant selection retain the neutral `General Retail` fallback with `SelectionStatus = NeedsSelection` (never inferred from name/slug/categories/products). No nullable `DefaultCatalogId` column is added to `Stores`.
9. **Other lifecycle transactional behavior:**
   - *Attach:* verify same `MerchantAccountId` (FK) + `PrimaryVerticalId ∈ StoreSupportedVerticals` (tx/app); never auto-publishes products.
   - *Detach:* block removing the only Default `Catalog` from any persisted `Store`; require replacement first.
   - *Default transfer across two `Store`s:* lock **both** `Stores` parent rows in deterministic ascending `Id` order inside one transaction; rollback cleanly leaves both valid.
   - *Vertical change:* audited operation that provisions/attaches a compatible replacement Default `Catalog` atomically without mutating any shared `Catalog`'s `PrimaryVerticalId` or historical records.

**Both accepted filtered unique indexes are preserved unchanged:**
- `UX_StoreCatalogs_StoreId_IsDefault` on `(StoreId) WHERE IsDefault = 1` *(at most one default per `Store`)*
- `UX_StoreCatalogs_MerchantAccountId_CatalogId_IsDefault` on `(MerchantAccountId, CatalogId) WHERE IsDefault = 1` *(at most one `Store` designates a given `Catalog` as Default within its `MerchantAccount`)*

> **Enforcement boundary:** Neither filtered index proves *existence* of a Default `Catalog`, and SQL `CHECK` constraints cannot query other tables for vertical compatibility. Both rules are **transactional Domain/Application invariants**.

**Required validation & concurrency tests (12 Default-Catalog tests + Draft/vertical compatibility):**
1. Create Draft Store atomically with `Selected` profile, `StoreSupportedVerticals`, and exactly one Default Catalog (rollback leaves 0 rows on failure).
2. Attach additional non-default Catalog without changing Default or auto-publishing.
3. Atomic Default replacement on active/draft Store.
4. Reject removing the only Default from a persisted Store.
5. Concurrent Default-switch operations serialize safely.
6. Reject Store activation without exactly one existing Default (no auto-repair at activation).
7. Reject same Catalog as Default for two Stores in one `MerchantAccount`.
8. Allow same Catalog attached to a second Store as non-default.
9. Reject cross-`MerchantAccount` Catalog attachment (DB FK).
10. Atomic Default ownership transfer locking both `Stores` rows (`Id ASC`).
11. Rollback on failed transfer leaves both Stores valid.
12. Shared canonical Product edit requires MerchantAccount-level auth and does not alter Store prices, stock, or publication.

---

## 6. Complete Column-Level Data Dictionary (Non-Deferred Tables)

### 6.1 Merchant, Store & Identity
| Table | Columns (SQL Type, Null, Default/Notes) | Keys / Constraints | Scope / Stage |
|---|---|---|---|
| `MerchantAccounts` | `Id uniqueidentifier NOT NULL`; `Name nvarchar(200) NOT NULL`; `Status smallint NOT NULL DEFAULT 1`; `CreatedAtUtc datetimeoffset(3) NOT NULL`; `RowVersion rowversion NOT NULL` | `PK(Id)`; `CK_Status IN (1,2,3)` | Tenant root / 1 |
| `Stores` *(extend)* | Existing columns + `MerchantAccountId uniqueidentifier NOT NULL` (added nullable, backfilled, then `NOT NULL`); retains `StoreType smallint` (`1=Physical,2=OnlineOnly`), `Status smallint`, `SuspensionKind smallint DEFAULT 0`, `StatusReason nvarchar(500) NULL`, `StatusChangedAtUtc datetimeoffset(3) NULL`, `LogoUrl nvarchar(500) NULL`, `PrimaryColor nvarchar(32) NULL`, `ContactEmail nvarchar(256) NULL`, `ContactPhone nvarchar(32) NULL`, `RowVersion` | `PK(Id)`; `AK(MerchantAccountId, Id)`; `UX(Slug)`; `FK(MerchantAccountId)` | Store / 1 |
| `StoreSettings` *(existing)* | `Id uniqueidentifier PK`; `StoreId uniqueidentifier NOT NULL UX`; `CurrencyCode char(3) NOT NULL FK`; `TimeZoneId nvarchar(100) NOT NULL`; `DeliveryEnabled bit`; `PickupEnabled bit`; `PublicAddress nvarchar(500) NULL`; `FulfillmentAddress nvarchar(500) NULL`; `NewProductBadgeDays int DEFAULT 14`; `MinDiscountBadgePercent int DEFAULT 5`; `LowStockThreshold int DEFAULT 5`; `RowVersion` | `PK(Id)`; `UX(StoreId)`; `FK(StoreId)`, `FK(CurrencyCode)` | Store / Existing |
| `MerchantAccountMemberships` | `Id uniqueidentifier PK`; `MerchantAccountId uniqueidentifier NOT NULL`; `UserId uniqueidentifier NOT NULL FK(AspNetUsers)`; `Role smallint NOT NULL`; `IsActive bit NOT NULL DEFAULT 1`; `CreatedAtUtc datetimeoffset(3) NOT NULL`; `RowVersion` | `PK(Id)`; `AK(MerchantAccountId, Id)`; `UX(MerchantAccountId, UserId)` | Account / 2 |
| `StoreMemberships` | `Id uniqueidentifier PK`; `MerchantAccountId uniqueidentifier NOT NULL`; `MerchantAccountMembershipId uniqueidentifier NOT NULL`; `StoreId uniqueidentifier NOT NULL`; `Role smallint NOT NULL`; `IsActive bit NOT NULL DEFAULT 1`; `CreatedAtUtc datetimeoffset(3) NOT NULL`; `RowVersion` | `PK(Id)`; `UX(StoreId, MerchantAccountMembershipId)`; `UserId` derived from parent | Store / 2 |
| `StoreCustomerProfiles` | `Id uniqueidentifier PK`; `StoreId uniqueidentifier NOT NULL`; `AppUserId uniqueidentifier NULL FK(AspNetUsers)`; `DisplayName nvarchar(200) NULL`; `Phone nvarchar(24) NULL`; `Email nvarchar(256) NULL`; `CreatedAtUtc datetimeoffset(3) NOT NULL`; `RowVersion` | `PK(Id)`; Filtered `UX(StoreId, AppUserId) WHERE AppUserId IS NOT NULL` | Store / 2 |

### 6.2 Verticals, Catalogs & Transitional Mapping Tables
| Table | Columns (SQL Type, Null, Default/Notes) | Keys / Constraints | Scope / Stage |
|---|---|---|---|
| `CommerceVerticals` | `Id uniqueidentifier PK`; `Code varchar(64) NOT NULL`; `Name nvarchar(120) NOT NULL`; `NameAr nvarchar(120) NULL`; `IsActive bit NOT NULL DEFAULT 1`; `SortOrder int NOT NULL DEFAULT 0` | `PK(Id)`; `UX(Code)` | Global / 3A |
| `StoreSupportedVerticals` | `StoreId uniqueidentifier NOT NULL`; `VerticalId uniqueidentifier NOT NULL`; `EnabledAtUtc datetimeoffset(3) NOT NULL` | `PK(StoreId, VerticalId)` | Store / 3A |
| `StoreVerticalProfiles` | `StoreId uniqueidentifier PK`; `PrimaryVerticalId uniqueidentifier NOT NULL`; `SelectionStatus tinyint NOT NULL` (`1=Selected,2=NeedsSelection`); `DefaultsVersion int NOT NULL DEFAULT 1`; `UpdatedAtUtc datetimeoffset(3) NOT NULL`; `RowVersion` | `PK(StoreId)`; `CK_SelectionStatus IN (1,2)`; FK `(StoreId, PrimaryVerticalId) → StoreSupportedVerticals` | Store / 3A |
| `Catalogs` | `Id uniqueidentifier PK`; `MerchantAccountId uniqueidentifier NOT NULL`; `PrimaryVerticalId uniqueidentifier NOT NULL`; `Name nvarchar(200) NOT NULL`; `Status smallint NOT NULL DEFAULT 1`; `CreatedAtUtc datetimeoffset(3) NOT NULL`; `RowVersion` | `PK(Id)`; `AK(MerchantAccountId, Id)` | Account / 3A |
| `StoreCatalogs` | `MerchantAccountId uniqueidentifier NOT NULL`; `StoreId uniqueidentifier NOT NULL`; `CatalogId uniqueidentifier NOT NULL`; `IsDefault bit NOT NULL DEFAULT 0`; `AttachedAtUtc datetimeoffset(3) NOT NULL` | `PK(MerchantAccountId, StoreId, CatalogId)`; **2 Filtered UX** (see Section 5) | Store+Catalog / 3A |
| `CatalogProductMappings` *(transitional)* | `ProductId uniqueidentifier PK`; `StoreId uniqueidentifier NOT NULL`; `MerchantAccountId uniqueidentifier NOT NULL`; `CatalogId uniqueidentifier NOT NULL`; `MappedAtUtc datetimeoffset(3) NOT NULL` | `PK(ProductId)`; `AK(ProductId, CatalogId, MerchantAccountId)` | Bridge / 3A |
| `CatalogVariantMappings` *(transitional)* | `VariantId uniqueidentifier PK`; `StoreId uniqueidentifier NOT NULL`; `ProductId uniqueidentifier NOT NULL`; `CatalogId uniqueidentifier NOT NULL`; `MerchantAccountId uniqueidentifier NOT NULL`; `MappedAtUtc datetimeoffset(3) NOT NULL` | `PK(VariantId)`; FK → `CatalogProductMappings` | Bridge / 3A |
| `MerchantBrandMappings` *(transitional)* | `SourceBrandId uniqueidentifier PK`; `SourceStoreId uniqueidentifier NOT NULL`; `MerchantAccountId uniqueidentifier NOT NULL`; `TargetBrandId uniqueidentifier NOT NULL`; `MappedAtUtc datetimeoffset(3) NOT NULL` | `PK(SourceBrandId)`; target FK deferred to Stage 3B | Bridge / 3A–3B |

### 6.3 Products, Variants, Options, Types, Attributes & Taxonomy
| Table | Columns (SQL Type, Null, Default/Notes) | Keys / Constraints | Scope / Stage |
|---|---|---|---|
| `Products` *(cutover)* | `Id uniqueidentifier PK`; `MerchantAccountId uniqueidentifier NOT NULL` *(immutable, `F-02`)*; `CatalogId uniqueidentifier NOT NULL` *(immutable, `F-02`)*; `CatalogProductTypeId uniqueidentifier NOT NULL` *(`DB-05`)*; `BrandId uniqueidentifier NULL`; `Name nvarchar(200) NOT NULL`; `Description nvarchar(2000) NULL`; `CatalogSku nvarchar(64) NULL`; `Gtin varchar(14) NULL`; `Mpn nvarchar(100) NULL`; `HasVariants bit NOT NULL DEFAULT 0`; `NetContentValue decimal(18,6) NULL`; `NetContentUnit varchar(16) NULL` *(UN/CEFACT Rec 20; separate from Sales/Inventory qty)*; `CreatedAtUtc datetimeoffset(3) NOT NULL`; `RowVersion` *(legacy selling cols dropped only after 3B parity; taxonomy moved to `ProductClassifications`)* | `PK(Id)`; `AK(CatalogId, Id)`; `AK(MerchantAccountId, CatalogId, Id)`; FK `(CatalogId, CatalogProductTypeId) → CatalogProductTypes(CatalogId, Id)`; Filtered `UX(CatalogId, CatalogSku) WHERE CatalogSku IS NOT NULL` | Catalog / 3B |
| `ProductVariants` *(cutover)* | `Id uniqueidentifier PK`; `CatalogId uniqueidentifier NOT NULL` *(immutable, `F-02`)*; `ProductId uniqueidentifier NOT NULL` *(immutable, `F-02`)*; `CatalogSku nvarchar(64) NULL`; `Gtin varchar(14) NULL`; `Mpn nvarchar(100) NULL`; `CombinationKey nvarchar(400) NOT NULL`; `OptionSummary nvarchar(400) NOT NULL`; `IsActive bit NOT NULL DEFAULT 1`; `SortOrder int NOT NULL DEFAULT 0`; `RowVersion` | `PK(Id)`; `AK(CatalogId, ProductId, Id)`; `UX(CatalogId, ProductId, CombinationKey)`; Filtered `UX(CatalogId, CatalogSku) WHERE CatalogSku IS NOT NULL` | Catalog / 3B |
| `ProductOptions` | **`OPEN — DISCOVERY REQUIRED`** *(current: `Id, StoreId, ProductId, Name nvarchar(80), NormalizedName nvarchar(80), SortOrder`; target migrates ownership to `CatalogId` in Stage 3B brief)* | Current `AK(StoreId, ProductId, Id)` | Catalog / 3B |
| `ProductOptionValues` | **`OPEN — DISCOVERY REQUIRED`** *(controlled reusable values per `ProductOption`; contract finalized in Stage 3B brief)* | Target `PK(Id)` | Catalog / 3B |
| `ProductVariantOptionValues` | **`OPEN — DISCOVERY REQUIRED`** *(current: `Id, StoreId, ProductId, VariantId, OptionId, Value nvarchar(100), NormalizedValue nvarchar(100)`; target re-keys to `CatalogId` / `OptionValueId` in Stage 3B brief)* | Current `UX(StoreId, VariantId, OptionId)` | Catalog / 3B |
| `PlatformProductTypeTemplates` *(`DB-05`)* | `Id uniqueidentifier PK`; `VerticalId uniqueidentifier NOT NULL`; `Code varchar(64) NOT NULL`; `Name nvarchar(150) NOT NULL`; `Version int NOT NULL DEFAULT 1`; `HasVariantsDefault bit NOT NULL DEFAULT 0`; `RequiresShipping bit NOT NULL DEFAULT 1`; `IsActive bit NOT NULL DEFAULT 1` *(optional; copy-on-provision)* | `PK(Id)`; `UX(VerticalId, Code, Version)` | Global / 3A |
| `PlatformAttributeTemplates` | `Id uniqueidentifier PK`; `VerticalId uniqueidentifier NOT NULL`; `Code varchar(64) NOT NULL`; `Scope tinyint NOT NULL`; `DataType tinyint NOT NULL`; `UnitCode varchar(24) NULL`; `LabelEn nvarchar(120) NOT NULL`; `LabelAr nvarchar(120) NULL`; `ValidationRulesJson nvarchar(max) NULL` *(bounded metadata only)*; `Version int NOT NULL DEFAULT 1`; `IsActive bit NOT NULL DEFAULT 1` | `PK(Id)`; `UX(VerticalId, Code, Version)`; `CK_Json (ValidationRulesJson IS NULL OR ISJSON(ValidationRulesJson)=1)` | Global / 3A |
| `CatalogProductTypes` *(`DB-05`)* | `Id uniqueidentifier PK`; `CatalogId uniqueidentifier NOT NULL`; `Code varchar(64) NOT NULL`; `Name nvarchar(150) NOT NULL`; `NameAr nvarchar(150) NULL`; `HasVariantsDefault bit NOT NULL DEFAULT 0`; `RequiresShipping bit NOT NULL DEFAULT 1`; `SourceTemplateId uniqueidentifier NULL`; `SourceTemplateVersion int NULL`; `IsActive bit NOT NULL DEFAULT 1`; `RowVersion` *(every Catalog seeded with lightweight `General` fallback; template updates never mutate existing copies)* | `PK(Id)`; `AK(CatalogId, Id)`; `UX(CatalogId, Code)` | Catalog / 3A |
| `CatalogAttributeDefinitions` *(`DB-06`)* | `Id uniqueidentifier PK`; `CatalogId uniqueidentifier NOT NULL`; `Code varchar(64) NOT NULL`; `Scope tinyint NOT NULL` (`1=Product,2=Variant`); `DataType tinyint NOT NULL` (`1=Text,2=Decimal,3=Int,4=Bool,5=Date,6=Enum`); `IsMultiValued bit NOT NULL DEFAULT 0`; `UnitCode varchar(24) NULL`; `LabelEn nvarchar(120) NOT NULL`; `LabelAr nvarchar(120) NULL`; `ValidationRulesJson nvarchar(max) NULL` *(bounded non-authoritative metadata)*; `DisplayConfigJson nvarchar(max) NULL` *(bounded UI metadata)*; `IsSearchable bit NOT NULL`; `IsFilterable bit NOT NULL` *(technical eligibility only — does NOT auto-create Storefront facets, `DB-07`)*; `IsActive bit NOT NULL DEFAULT 1`; `SortOrder int NOT NULL DEFAULT 0`; `RowVersion` | `PK(Id)`; `AK(CatalogId, Id)`; `AK(CatalogId, Id, Scope, DataType, IsMultiValued)` *(`DB-06-A`)*; `UX(CatalogId, Code)`; `CK_Scope IN (1,2)`; `CK_DataType BETWEEN 1 AND 6` | Catalog / 3A |
| `CatalogAttributeEnumValues` *(`DB-06`)* | `Id uniqueidentifier PK`; `CatalogId uniqueidentifier NOT NULL`; `AttributeDefinitionId uniqueidentifier NOT NULL`; `Code nvarchar(100) NOT NULL`; `LabelEn nvarchar(150) NOT NULL`; `LabelAr nvarchar(150) NULL`; `SortOrder int NOT NULL DEFAULT 0`; `IsActive bit NOT NULL DEFAULT 1`; `RowVersion` | `PK(Id)`; `AK(CatalogId, AttributeDefinitionId, Code)` *(single unique index — redundant `UX` removed per §12.C)*; FK `(CatalogId, AttributeDefinitionId) → CatalogAttributeDefinitions(CatalogId, Id)` | Catalog / 3A |
| `CatalogProductTypeAttributes` *(`DB-05`)* | `CatalogId uniqueidentifier NOT NULL`; `CatalogProductTypeId uniqueidentifier NOT NULL`; `AttributeDefinitionId uniqueidentifier NOT NULL`; `IsRequired bit NOT NULL DEFAULT 0`; `SortOrder int NOT NULL DEFAULT 0` | `PK(CatalogId, CatalogProductTypeId, AttributeDefinitionId)` | Catalog / 3A |
| `ProductAttributeValues` *(`DB-06`, `DB-06-A`)* | `Id uniqueidentifier PK`; `CatalogId uniqueidentifier NOT NULL`; `ProductId uniqueidentifier NOT NULL`; `AttributeDefinitionId uniqueidentifier NOT NULL`; `Scope tinyint NOT NULL`; `DataType tinyint NOT NULL`; `IsMultiValued bit NOT NULL`; `TextValue nvarchar(500) NULL`; `DecimalValue decimal(19,6) NULL` *(generic measured-attribute precision; distinct from `decimal(18,6)` qty)*; `IntValue bigint NULL`; `BoolValue bit NULL`; `DateValue date NULL`; `EnumValueCode nvarchar(100) NULL`; `NormalizedText nvarchar(500) NULL`; `SortOrder int NOT NULL DEFAULT 0` *(multi-valued facts = individual rows)* | `PK(Id)`; `CK_Scope = 1`; `CK_OneTypedValueMatchesDataType`; composite FK to `AK(CatalogId, Id, Scope, DataType, IsMultiValued)`; optional FK to `CatalogAttributeEnumValues(CatalogId, AttributeDefinitionId, Code)` when `DataType=6`; single-value & per-type multi-value filtered UX (see §11 & §21.1) | Catalog / 3B |
| `VariantAttributeValues` *(`DB-06`, `DB-06-A`)* | Same typed columns + `IsMultiValued bit NOT NULL` as `ProductAttributeValues` + `VariantId uniqueidentifier NOT NULL` (`Scope` `CK = 2`) | `PK(Id)`; `CK_Scope = 2`; `CK_OneTypedValueMatchesDataType`; composite FK to `ProductVariants` + `CatalogAttributeDefinitions(CatalogId, Id, Scope, DataType, IsMultiValued)`; single-value & per-type multi-value filtered UX (see §21.1) | Catalog / 3B |
| `StoreAttributeDefinitions` *(`DB-06`, `DB-06-A`)* | `Id uniqueidentifier PK`; `StoreId uniqueidentifier NOT NULL`; `Code varchar(64) NOT NULL`; `DataType tinyint NOT NULL` *(Option A: `CK_DataType BETWEEN 1 AND 5` — `Enum = 6` deferred until `StoreAttributeEnumValues` is Owner-approved)*; `IsMultiValued bit NOT NULL DEFAULT 0`; `LabelEn nvarchar(120) NOT NULL`; `LabelAr nvarchar(120) NULL`; `IsFilterable bit NOT NULL`; `IsActive bit NOT NULL DEFAULT 1`; `SortOrder int NOT NULL DEFAULT 0`; `RowVersion` | `PK(Id)`; `AK(StoreId, Id)`; `AK(StoreId, Id, DataType, IsMultiValued)` *(`DB-06-A`)*; `UX(StoreId, Code)`; `CK_DataType BETWEEN 1 AND 5` | Store / 3A |
| `StoreAttributeEnumValues` *(`PROPOSED — DB-06-A`)* | `Id uniqueidentifier PK`; `StoreId uniqueidentifier NOT NULL`; `StoreAttributeDefinitionId uniqueidentifier NOT NULL`; `Code nvarchar(100) NOT NULL`; `LabelEn nvarchar(150) NOT NULL`; `LabelAr nvarchar(150) NULL`; `SortOrder int NOT NULL DEFAULT 0`; `IsActive bit NOT NULL DEFAULT 1`; `RowVersion` *(requires Owner approval if Store-level controlled enums are needed)* | `PK(Id)`; `AK(StoreId, StoreAttributeDefinitionId, Code)`; FK `(StoreId, StoreAttributeDefinitionId) → StoreAttributeDefinitions(StoreId, Id)` | Store / 3A (`PROPOSED`) |
| `StoreListingAttributeValues` *(`DB-06`, `DB-06-A`)* | `Id uniqueidentifier PK`; `StoreId uniqueidentifier NOT NULL`; `StoreListingId uniqueidentifier NOT NULL`; `StoreAttributeDefinitionId uniqueidentifier NOT NULL`; `DataType tinyint NOT NULL`; `IsMultiValued bit NOT NULL`; `TextValue nvarchar(500) NULL`; `DecimalValue decimal(19,6) NULL`; `IntValue bigint NULL`; `BoolValue bit NULL`; `DateValue date NULL`; `EnumValueCode nvarchar(100) NULL`; `NormalizedText nvarchar(500) NULL`; `SortOrder int NOT NULL DEFAULT 0` | `PK(Id)`; `CK_OneTypedValueMatchesDataType`; composite FK `(StoreId, StoreAttributeDefinitionId, DataType, IsMultiValued) → StoreAttributeDefinitions`; Filtered `UX(StoreId, StoreListingId, StoreAttributeDefinitionId) WHERE IsMultiValued = 0` + per-type multi-value filtered UX (`WHERE IsMultiValued = 1`) | Store / 3B |
| `TaxonomySchemes` *(`DB-08`)* | `Id uniqueidentifier PK`; `Code varchar(64) NOT NULL`; `NameEn nvarchar(150) NOT NULL`; `NameAr nvarchar(150) NULL`; `ProviderCode varchar(64) NULL` *(provider-neutral; e.g., `GS1_GPC`, `SHOPIFY`, `GOOGLE`, `INTERNAL`)*; `Description nvarchar(500) NULL`; `IsActive bit NOT NULL DEFAULT 1`; `CreatedAtUtc datetimeoffset(3) NOT NULL` | `PK(Id)`; `UX(Code)` | Global / 3A |
| `TaxonomyReleases` *(`DB-08`)* | `Id uniqueidentifier PK`; `SchemeId uniqueidentifier NOT NULL`; `VersionCode varchar(64) NOT NULL`; `Status tinyint NOT NULL` (`1=Draft,2=Published,3=Deprecated`); `SourceUri nvarchar(1000) NULL`; `SourceChecksum char(64) NULL`; `ImportedAtUtc datetimeoffset(3) NULL`; `PublishedAtUtc datetimeoffset(3) NULL`; `PublishedByUserId uniqueidentifier NULL` *(published releases are immutable)* | `PK(Id)`; `AK(SchemeId, Id)`; `UX(SchemeId, VersionCode)`; `CK_Status IN (1,2,3)` | Global / 3A |
| `TaxonomyNodes` *(`DB-08`, `DB-08-A`)* | `Id uniqueidentifier PK`; `SchemeId uniqueidentifier NOT NULL`; `ReleaseId uniqueidentifier NOT NULL`; `ParentNodeId uniqueidentifier NULL`; `Code varchar(128) NOT NULL`; `Path hierarchyid NOT NULL`; `Depth smallint NOT NULL`; `IsLeaf bit NOT NULL DEFAULT 1`; `SortOrder int NOT NULL DEFAULT 0` *(no mandatory CommerceVertical link)* | `PK(Id)`; `AK(SchemeId, ReleaseId, Id)`; `UX(ReleaseId, Code)`; `UX(ReleaseId, Path)`; FK `(SchemeId, ReleaseId) → TaxonomyReleases(SchemeId, Id)`; self FK `(SchemeId, ReleaseId, ParentNodeId) → TaxonomyNodes(SchemeId, ReleaseId, Id)` | Global / 3A |
| `TaxonomyNodeTranslations` *(`DB-08`)* | `NodeId uniqueidentifier NOT NULL`; `CultureCode varchar(16) NOT NULL`; `Name nvarchar(200) NOT NULL`; `FullPathLabel nvarchar(1000) NULL` | `PK(NodeId, CultureCode)`; FK `(NodeId) → TaxonomyNodes(Id)` | Global / 3A |
| `ProductClassifications` *(`DB-08`)* | `Id uniqueidentifier PK`; `CatalogId uniqueidentifier NOT NULL`; `ProductId uniqueidentifier NOT NULL`; `SchemeId uniqueidentifier NOT NULL`; `ReleaseId uniqueidentifier NOT NULL`; `NodeId uniqueidentifier NOT NULL`; `IsPrimary bit NOT NULL DEFAULT 1`; `AssignedAtUtc datetimeoffset(3) NOT NULL` *(pinned to exact Scheme + Release + Node; never silently moved on new release)* | `PK(Id)`; Filtered `UX(CatalogId, ProductId, SchemeId) WHERE IsPrimary = 1`; FK `(CatalogId, ProductId) → Products`; FK `(SchemeId, ReleaseId, NodeId) → TaxonomyNodes(SchemeId, ReleaseId, Id)` | Catalog / 3B |
| `Categories` *(existing)* | `Id uniqueidentifier PK`; `StoreId uniqueidentifier NOT NULL`; `ParentCategoryId uniqueidentifier NULL`; `Name nvarchar(150) NOT NULL`; `NameAr nvarchar(150) NULL`; `Slug nvarchar(100) NOT NULL`; `Description nvarchar(500) NULL`; `ImageUrl nvarchar(1000) NULL`; `IconKey nvarchar(80) NULL`; `IsActive bit NOT NULL`; `SortOrder int NOT NULL`; `RowVersion` | `PK(Id)`; `AK(StoreId, Id)`; `UX(StoreId, Slug)`; self FK `(StoreId, ParentCategoryId)` | Store / Existing |
| `StoreListingCategories` | `StoreId uniqueidentifier NOT NULL`; `StoreListingId uniqueidentifier NOT NULL`; `CategoryId uniqueidentifier NOT NULL`; `IsPrimary bit NOT NULL DEFAULT 0`; `SortOrder int NOT NULL DEFAULT 0` | `PK(StoreId, StoreListingId, CategoryId)` | Store / 3B |
| `FacetConfigurations` *(`DB-07`)* | `Id uniqueidentifier PK`; `MerchantAccountId uniqueidentifier NOT NULL`; `StoreId uniqueidentifier NOT NULL`; `CatalogId uniqueidentifier NULL`; `CategoryId uniqueidentifier NULL` *(NULL = Store-wide default; non-NULL overrides & may hide via `IsVisible=0`)*; `AttributeDefinitionId uniqueidentifier NULL`; `StoreAttributeDefinitionId uniqueidentifier NULL`; `BuiltInKey varchar(32) NULL` *(explicit allow-list)*; `FacetKind tinyint NOT NULL` (`1=Terms,2=Range,3=Boolean`); `Operator varchar(16) NOT NULL`; `IsVisible bit NOT NULL DEFAULT 1`; `DisplayOrder int NOT NULL DEFAULT 0`; `CollapsedByDefault bit NOT NULL DEFAULT 0`; `MaxValues int NOT NULL DEFAULT 20`; `LabelOverrideEn nvarchar(120) NULL`; `LabelOverrideAr nvarchar(120) NULL` | `PK(Id)`; `CK_CatalogAttrPair`: `(CatalogId IS NULL AND AttributeDefinitionId IS NULL) OR (CatalogId IS NOT NULL AND AttributeDefinitionId IS NOT NULL)`; `CK_ExactlyOneSource` (Catalog attr pair OR Store attr def OR BuiltInKey allow-list); `CK_FacetKind IN (1,2,3)` | Store / 3B |

### 6.4 Selling, Brand, Media, Registries & Operations
| Table | Columns (SQL Type, Null, Default/Notes) | Keys / Constraints | Scope / Stage |
|---|---|---|---|
| `StoreListings` | `Id uniqueidentifier PK`; `MerchantAccountId uniqueidentifier NOT NULL`; `StoreId uniqueidentifier NOT NULL`; `CatalogId uniqueidentifier NOT NULL`; `ProductId uniqueidentifier NOT NULL`; `StoreSku nvarchar(64) NULL`; `Price decimal(19,4) NOT NULL`; `CompareAtPrice decimal(19,4) NULL`; `Status smallint NOT NULL` (`1=Draft,2=Published,3=Archived`); `IsFeatured bit NOT NULL DEFAULT 0`; `TitleOverride nvarchar(200) NULL`; `DescriptionOverride nvarchar(2000) NULL`; `SalesUnitCode varchar(16) NOT NULL DEFAULT 'PCE'` *(`DB-10`, UN/CEFACT Rec 20)*; `InventoryUnitCode varchar(16) NOT NULL DEFAULT 'PCE'` *(`DB-10`)*; `ConversionFactor decimal(18,8) NOT NULL DEFAULT 1` *(`DB-10`: `InventoryQty = SalesQty × ConversionFactor`)*; `OrderQuantityIncrement decimal(18,6) NOT NULL DEFAULT 1` *(`DB-10`, `> 0`)*; `UnitPriceBasis varchar(16) NULL`; `CreatedAtUtc datetimeoffset(3) NOT NULL`; `RowVersion` | `PK(Id)`; `AK(StoreId, Id)`; `AK(StoreId, Id, ProductId)`; `AK(MerchantAccountId, StoreId, Id)`; `UX(StoreId, ProductId)`; `CK_Price >= 0`; `CK_CompareAt`; `CK_ConversionFactor > 0`; `CK_OrderQtyInc > 0` | Store / 3B |
| `StoreVariantOffers` | `Id uniqueidentifier PK`; `StoreId uniqueidentifier NOT NULL`; `StoreListingId uniqueidentifier NOT NULL`; `CatalogId uniqueidentifier NOT NULL`; `ProductId uniqueidentifier NOT NULL`; `VariantId uniqueidentifier NOT NULL`; `StoreSku nvarchar(64) NULL`; `Price decimal(19,4) NULL`; `CompareAtPriceMode tinyint NOT NULL` (`1=InheritListing,2=Override,3=None`); `CompareAtPrice decimal(19,4) NULL`; `IsActive bit NOT NULL DEFAULT 1`; `SortOrder int NOT NULL DEFAULT 0`; `RowVersion` | `PK(Id)`; `AK_SVO_Store_Listing_Id(StoreId, StoreListingId, Id)` *(for `StoreSkuRegistry`)*; `AK(StoreId, StoreListingId, Id, ProductId, VariantId)`; `UX(StoreId, StoreListingId, VariantId)`; `CK_Price_NullOrNonNeg`; `CK_CompareAt_Mode` (see §9) | Store / 3B |
| `Brands` *(re-owned)* | `Id uniqueidentifier PK`; `MerchantAccountId uniqueidentifier NOT NULL` *(migrated from `StoreId`)*; `Name nvarchar(120) NOT NULL`; `Slug nvarchar(120) NOT NULL`; `LogoUrl nvarchar(1000) NULL`; `Description nvarchar(500) NULL`; `IsActive bit NOT NULL DEFAULT 1`; `SortOrder int NOT NULL DEFAULT 0`; `RowVersion` | `PK(Id)`; `AK(MerchantAccountId, Id)`; `UX(MerchantAccountId, Slug)` *(post-3B)* | Account / 3B |
| `MediaAssets` | `Id uniqueidentifier PK`; `MerchantAccountId uniqueidentifier NOT NULL`; `StorageKey nvarchar(500) NOT NULL`; `PublicUrl nvarchar(1000) NOT NULL`; `ContentType varchar(100) NOT NULL`; `ByteSize bigint NOT NULL`; `WidthPx int NULL`; `HeightPx int NULL`; `FocalX decimal(5,4) NULL`; `FocalY decimal(5,4) NULL`; `Sha256Hex char(64) NULL`; `IsArchived bit NOT NULL DEFAULT 0`; `CreatedAtUtc datetimeoffset(3) NOT NULL` | `PK(Id)`; `AK(MerchantAccountId, Id)` | Account / 3A–3B |
| `ProductMedia` | `MerchantAccountId, CatalogId, ProductId, MediaAssetId` (`uniqueidentifier NOT NULL`); `SortOrder int NOT NULL`; `AltText nvarchar(250) NULL` | `PK(ProductId, MediaAssetId)`; `UX(ProductId, SortOrder)` | Account / 3B |
| `ProductVariantMedia` | `MerchantAccountId, CatalogId, ProductId, VariantId, MediaAssetId` (`uniqueidentifier NOT NULL`); `SortOrder int NOT NULL`; `AltText nvarchar(250) NULL` | `PK(VariantId, MediaAssetId)`; `UX(VariantId, SortOrder)` | Account / 3B |
| `StoreListingMedia` | `MerchantAccountId, StoreId, StoreListingId, MediaAssetId` (`uniqueidentifier NOT NULL`); `SortOrder int NOT NULL`; `AltText nvarchar(250) NULL` | `PK(StoreListingId, MediaAssetId)`; `UX(StoreListingId, SortOrder)` | Account / 3B |
| `CatalogSkuRegistry` *(`DB-11`)* | `CatalogId uniqueidentifier NOT NULL`; `NormalizedSku nvarchar(64) NOT NULL` *(fixed CI collation)*; `ProductId uniqueidentifier NOT NULL`; `VariantId uniqueidentifier NULL` | `PK(CatalogId, NormalizedSku)`; Filtered `UX(CatalogId, ProductId) WHERE VariantId IS NULL`; Filtered `UX(CatalogId, VariantId) WHERE VariantId IS NOT NULL` | Catalog / 3B |
| `StoreSkuRegistry` *(`DB-11`)* | `StoreId uniqueidentifier NOT NULL`; `NormalizedSku nvarchar(64) NOT NULL` *(fixed CI collation)*; `StoreListingId uniqueidentifier NOT NULL`; `StoreVariantOfferId uniqueidentifier NULL` | `PK(StoreId, NormalizedSku)`; Filtered `UX(StoreId, StoreListingId) WHERE StoreVariantOfferId IS NULL`; Filtered `UX(StoreId, StoreVariantOfferId) WHERE StoreVariantOfferId IS NOT NULL` | Store / 3B |
| `InventoryItems` | `Id uniqueidentifier PK`; `StoreId, StoreListingId, ProductId` (`uniqueidentifier NOT NULL`); `StoreVariantOfferId, VariantId` (`uniqueidentifier NULL`); `InventoryUnitCode varchar(16) NOT NULL DEFAULT 'PCE'` *(`DB-10`)*; `OnHand decimal(18,6) NOT NULL` *(`DB-10`)*; `Reserved decimal(18,6) NOT NULL` *(`DB-10`)*; `RowVersion` | `PK(Id)`; `CK_PairedNull`; `CK_OnHand>=0`; `CK_Reserved>=0 AND Reserved<=OnHand`; 2 Filtered UX (simple/offer) | Store / 3B |
| `InventoryAdjustments` | `Id uniqueidentifier PK`; `StoreId, StoreListingId, ProductId` (`NOT NULL`); `StoreVariantOfferId, VariantId` (`NULL`); `OrderId, OrderItemId, FulfillmentAttemptItemId` (`NULL`); `OperationType int NOT NULL`; `OnHandDelta decimal(18,6) NOT NULL` *(`DB-10`)*; `ReservedDelta decimal(18,6) NOT NULL` *(`DB-10`)*; `ReasonCode int NULL`; `ActorUserId uniqueidentifier NULL`; `OccurredAtUtc datetimeoffset(3) NOT NULL`; `Note nvarchar(500) NULL` | `PK(Id)`; `AK(StoreId, Id)`; `CK_PairedNull`; existing op-type delta checks | Store / 3B |
| `StockCountSessions` | `Id uniqueidentifier PK`; `StoreId NOT NULL`; `CountReference nvarchar(...) NOT NULL`; `Status tinyint NOT NULL`; `Note nvarchar(...) NULL`; `CreatedByUserId, CreatedAtUtc, CompletedByUserId?, CompletedAtUtc?, RowVersion` | `PK(Id)`; `AK(StoreId, Id)`; `UX(StoreId, CountReference)` | Store / Existing |
| `StockCountLines` | `Id uniqueidentifier PK`; `StoreId, StockCountSessionId, StoreListingId, ProductId` (`NOT NULL`); `StoreVariantOfferId, VariantId` (`NULL`); `ProductName nvarchar(200) NOT NULL`; `Sku nvarchar(80) NULL`; `SnapshotOnHand`, `SnapshotReserved`, `CountedOnHand?`, `VarianceAtCount?`, `LiveOnHandAtReconciliation?`, `AppliedAdjustmentDelta?`, `ObservedOnHand?`, `ObservedReserved?` *(all target `decimal(18,6)` per `DB-10`)*; `ObservedRowVersion varbinary(16) NULL`, `LineStatus tinyint`, `HasActiveLease bit`, `LeaseOwnerUserId?`, `LeaseAcquiredAtUtc?`, `LeaseExpiresAtUtc?`, `VarianceReasonCode?`, `InventoryAdjustmentId?` | `PK(Id)`; `CK_PairedNull`; 2 Filtered UX active-lease indexes | Store / 3B |
| `Carts` | `Id uniqueidentifier PK`; `StoreId NOT NULL`; `CustomerId NOT NULL`; `UpdatedAtUtc datetimeoffset(3) NOT NULL`; `RowVersion` | `PK(Id)`; `AK(StoreId, Id)`; `UX(StoreId, CustomerId)` | Store / Existing |
| `CartItems` | `Id uniqueidentifier PK`; `StoreId, CartId, StoreListingId, ProductId` (`NOT NULL`); `StoreVariantOfferId, VariantId` (`NULL`); `Quantity decimal(18,6) NOT NULL` *(`DB-10`)*; `RowVersion` | `PK(Id)`; `CK_PairedNull`; `CK_Quantity > 0`; 2 Filtered UX | Store / 3B |
| `CheckoutRequests` *(existing)* | `Id, StoreId, CustomerId, IdempotencyKey, RequestHash, Status, ClaimToken, LeaseExpiresAtUtc, ExpiresAtUtc, CompletedAtUtc?, OrderId?, RowVersion` | Existing durable idempotency table | Store / Existing |
| `Orders` *(existing)* | `Id PK, StoreId, CustomerId, CustomerPhone?, OrderNumber, FulfillmentMode, OrderStatus, FulfillmentStatus, PaymentStatus, CurrencyCode char(3), Subtotal/DeliveryFee/Total decimal(19,4), DeliveryZoneId?, DeliveryZoneName?, DeliveryAddress?, CancellationReason?, CheckoutIdempotencyKey (BIN2), CheckoutRequestHash char(64)?, CreatedAtUtc, ReservationExpiresAtUtc, Version, RowVersion` | `PK(Id)`; `AK(StoreId, Id)`; `UX(StoreId, OrderNumber)`; Filtered `UX` idempotency key | Store / Existing |
| `OrderItems` *(A+B)* | See **Section 7** for full owner-approved snapshot + traceability data dictionary | `PK(Id)`; `AK(StoreId, Id)`; `AK(StoreId, OrderId, Id)`; `CK_PairedNull` | Store / 3B |
| `OrderItemSelectedOptions` *(`F-04`)* | `Id uniqueidentifier PK`; `StoreId uniqueidentifier NOT NULL`; `OrderItemId uniqueidentifier NOT NULL`; `OptionNameSnapshot nvarchar(100) NOT NULL`; `OptionValueSnapshot nvarchar(150) NOT NULL`; `SortOrder int NOT NULL DEFAULT 0` | `PK(Id)`; FK `(StoreId, OrderItemId) → OrderItems(StoreId, Id)`; immutability trigger (`F-04`) | Store / 3B |
| `OrderItemDiscountAllocations` *(`F-04`)* | `Id uniqueidentifier PK`; `StoreId uniqueidentifier NOT NULL`; `OrderItemId uniqueidentifier NOT NULL`; `PromotionCodeSnapshot nvarchar(64) NULL`; `DiscountLabelSnapshot nvarchar(150) NOT NULL`; `AllocatedAmount decimal(19,4) NOT NULL`; `SortOrder int NOT NULL DEFAULT 0` | `PK(Id)`; `CK_AllocatedAmount >= 0`; FK `(StoreId, OrderItemId) → OrderItems(StoreId, Id)`; immutability trigger (`F-04`) | Store / 3B |
| `OrderStatusHistories` *(existing)* | `Id PK, StoreId, OrderId, ActorUserId?, ActorRole, From/To OrderStatus, From/To FulfillmentStatus, Note?, OccurredAtUtc` | `PK(Id)`; FK `(StoreId, OrderId)` | Store / Existing |
| `FulfillmentAttempts` & `Items` *(existing)* | Existing delivery attempt lifecycle & disposition rows (`RowVersion`, `UX_FulfillmentAttempts_StoreId_OrderId_Active`) | Existing composite `(StoreId, OrderId, ...)` FKs | Store / Existing |
| `CustomerReturns` & `CustomerReturnItems` | **`OPEN — DISCOVERY REQUIRED`** for `RestockedVariantId` → `StoreVariantOffer` mapping in Stage 3B; current `EligibleRefundAmount`/`UnitPrice` `decimal(18,3)` & `CurrencyCode nvarchar(8)` flagged in §17 | Existing `AK(StoreId, Id)`, composite FKs | Store / 3B |

---

## 7. Complete `OrderItem` Historical Snapshot Data Dictionary (`DB-12 / F-04`: `OWNER-RESOLVED — DESIGN APPROVED; IMPLEMENTATION VALIDATION PENDING`)

A completed `OrderItem` **must remain fully interpretable without joining mutable `Products`, `ProductVariants`, `StoreListings`, or `StoreVariantOffers`**. The approved model combines **immutable purchase-time snapshots + restrictive Combined A+B composite traceability FKs + set-based SQL Server immutability triggers**.

| Column | SQL Type | Null | Category | Source | Mutable Post-Order? |
|---|---|---|---|---|---|
| `Id`, `StoreId`, `OrderId` | `uniqueidentifier` | NO | Key / Trace | Order creation | **No** |
| `CatalogId`, `ProductId`, `StoreListingId` | `uniqueidentifier` | NO | Traceability FK (`RESTRICT`) | Active catalog/listing | **No** |
| `VariantId`, `StoreVariantOfferId` | `uniqueidentifier` | YES | Traceability FK (`RESTRICT`) | Active variant/offer (`CK_PairedNull`) | **No** |
| `ProductNameSnapshot` | `nvarchar(200)` | NO | Snapshot | `StoreListing.TitleOverride ?? Product.Name` | **No** |
| `CatalogSkuSnapshot` | `nvarchar(64)` | YES | Snapshot (`DB-11`) | Exact sold identity only: Simple → `Product.CatalogSku`; Variant → `ProductVariant.CatalogSku` (**no fallback**; keep `NULL` if missing) | **No** |
| `StoreSkuSnapshot` | `nvarchar(64)` | YES | Snapshot (`DB-11`) | Exact sold identity only: Simple → `StoreListing.StoreSku`; Variant → `StoreVariantOffer.StoreSku` (**no fallback**; keep `NULL` if missing) | **No** |
| `VariantSummarySnapshot` | `nvarchar(400)` | YES | Snapshot | `ProductVariant.OptionSummary` | **No** |
| `SalesUnitCode` | `varchar(16)` | NO | Snapshot (`DB-10`/`DB-10-B`) | Effective checkout context: `OfferOverride ?? ListingDefault` (`StoreVariantOffers.SalesUnitCode ?? StoreListings.SalesUnitCode`; UN/CEFACT Rec 20) | **No** |
| `InventoryUnitCode` | `varchar(16)` | YES | Snapshot (`DB-10`/`DB-10-B`) | Effective checkout context: `OfferOverride ?? ListingDefault` (`StoreVariantOffers.InventoryUnitCode ?? StoreListings.InventoryUnitCode`) | **No** |
| `ConversionFactorSnapshot` | `decimal(18,8)` | NO | Snapshot (`DB-10`/`DB-10-B`) | Effective checkout context: `OfferOverride ?? ListingDefault` at checkout | **No** |
| `Quantity` | `decimal(18,6)` | NO | Snapshot (`DB-10`) | Checkout sales quantity | **No** |
| `ConvertedInventoryQuantity` | `decimal(18,6)` | NO | Snapshot (`DB-10`) | `Quantity × ConversionFactorSnapshot` at checkout | **No** |
| `EffectiveUnitPriceSnapshot` | `decimal(19,4)` | NO | Snapshot | `Offer.Price ?? Listing.Price` | **No** |
| `EffectiveCompareAtPriceSnapshot` | `decimal(19,4)` | YES | Snapshot | Resolved `EffectiveCompareAtPrice` | **No** |
| `DiscountAllocation` | `decimal(19,4)` | NO | Snapshot (summary) | Sum of `OrderItemDiscountAllocations` (`0` in MVP) | **No** |
| `TaxAmount` | `decimal(19,4)` | NO | Snapshot | `0` in MVP (future tax engine) | **No** |
| `LineTotal` | `decimal(19,4)` | NO | Snapshot | Computed & verified at checkout | **No** |
| `InventoryReservationStatus` | `int` | NO | Operational | Existing lifecycle (`1..5`) | **Yes** (state machine) |

- **Order-level currency:** Retain `CurrencyCode char(3)` on the `Orders` header; do **not** duplicate `CurrencyCode` on every `OrderItem` without a separately approved multi-currency-per-line requirement.
- **Structured repeatable child snapshots (relational, NOT authoritative JSON):**
  - `OrderItemSelectedOptions` preserves purchase-time selected Variant option name/value rows.
  - `OrderItemDiscountAllocations` preserves purchase-time per-promotion discount allocations.
- **Combined A+B traceability FKs (`ON DELETE RESTRICT / NO ACTION`):** `(StoreId, OrderId) → Orders`, `(CatalogId, ProductId) → Products`, `(CatalogId, ProductId, VariantId) → ProductVariants` (nullable), `(StoreId, StoreListingId, ProductId) → StoreListings`, `(StoreId, StoreListingId, StoreVariantOfferId, ProductId, VariantId) → StoreVariantOffers` (nullable; `CK_PairedNull`).
- **Database-enforced snapshot immutability:** C# `private set` is **NOT** a database security boundary. Stage 3B installs set-based SQL Server triggers on `OrderItems`, `OrderItemSelectedOptions`, and `OrderItemDiscountAllocations` that: (1) reject any `UPDATE` touching immutable snapshot columns; (2) reject `DELETE` of persisted rows; (3) allow **only** valid `InventoryReservationStatus` operational transitions on `OrderItems`; (4) handle multi-row statements atomically. Configure `UseSqlOutputClause(false)` **only** on affected trigger-enabled tables.
- **Archived source entities:** Referenced `Products`, `ProductVariants`, `StoreListings`, and `StoreVariantOffers` are logically retired/archived; physical deletion is blocked while historical Orders reference them.
- **Backfill safety:** Never fabricate missing historical facts. Preserve existing snapshots; backfill ownership deterministically where provable; report unresolved rows, preserve legacy references, and block legacy FK removal until resolved or covered by an owner-approved exception.
- **Required tests (`F-04`):** Product/Listing/Offer edits do not alter historic `OrderItems`; retired source entities remain traceable; direct SQL snapshot `UPDATE` rejected; direct SQL `OrderItem` `DELETE` rejected; multi-row snapshot mutation rejected atomically; `InventoryReservationStatus` transitions succeed; return/refund logic uses historical purchase values; simple-to-variant conversion preserves historical `OrderItems`; backfill reconciliation reports all unresolved rows.

---

## 8. Nullable Composite FK Semantics & Same-Row `CHECK`

In SQL Server (and EF Core), **a nullable composite foreign key skips validation if ANY participating FK column is `NULL`**. For optional variant-offer references combining `VariantId` and `StoreVariantOfferId`:

```sql
-- Design example (NOT executable DDL)
CONSTRAINT CK_<table>_VariantOffer_PairedNullability CHECK (
    ([VariantId] IS NULL AND [StoreVariantOfferId] IS NULL)
    OR ([VariantId] IS NOT NULL AND [StoreVariantOfferId] IS NOT NULL)
)
```

Applied to: **`InventoryItems`**, **`InventoryAdjustments`**, **`CartItems`**, **`StockCountLines`**, and **`OrderItems`**.
- **Important limitation:** This same-row `CHECK` prevents partial-null bypass (`VariantId` set with `StoreVariantOfferId IS NULL` or vice versa). It does **NOT** prove a simple listing has zero active offers — that cross-table invariant is enforced transactionally via `UPDLOCK, HOLDLOCK` on `StoreListings`.
- **Do NOT apply blindly:** Historical tables (`OrderItems`, `InventoryAdjustments`, `StockCountLines`) preserve rows as they existed at event time even after simple→variant conversion; active tables (`InventoryItems`, `CartItems`) obey current-state rules.

---

## 9. Pricing Integrity (`StoreListings` & `StoreVariantOffers`)

- `EffectivePrice = StoreVariantOffer.Price ?? StoreListing.Price`
- `EffectiveCompareAtPrice`: `CompareAtPriceMode = 1 (InheritListing) → StoreListing.CompareAtPrice`; `2 (Override) → StoreVariantOffer.CompareAtPrice`; `3 (None) → NULL`.
- `IsOnSale` iff `EffectiveCompareAtPrice IS NOT NULL AND EffectiveCompareAtPrice > EffectivePrice`.
- **Same-row `CHECK` constraints:**
  - `StoreListings`: `[Price] >= 0` and `([CompareAtPrice] IS NULL OR [CompareAtPrice] > [Price])`.
  - `StoreVariantOffers`: `[CompareAtPriceMode] IN (1, 2, 3)`, `([Price] IS NULL OR [Price] >= 0)`, and `([CompareAtPriceMode] = 2 AND [CompareAtPrice] IS NOT NULL AND ([Price] IS NULL OR [CompareAtPrice] > [Price])) OR ([CompareAtPriceMode] IN (1, 3) AND [CompareAtPrice] IS NULL)`.
- **Cross-table case (`Offer.Price IS NULL` with `CompareAtPriceMode = Override`):** SQL Server `CHECK` cannot read the parent `StoreListing.Price`. Validation that `Offer.CompareAtPrice > StoreListing.Price` is **transactional/Application-enforced** both when creating/updating the offer **and** whenever `StoreListing.Price` changes (either reject the listing price change or flag affected offers).

---

## 10. Complete Key & Composite Foreign Key Matrix

*Design rule: Every AK exists **only** where targeted by at least one dependent FK. All cross-tenant/historical ownership FKs use `DeleteBehavior.Restrict`. Target relationships below are **design specifications (not source-verified live DB objects)** unless explicitly marked `CURRENT`.*

| Dependent Table | Ordered FK Columns | Principal Table | Ordered Principal Key (Type) | Nullability | Delete | Ownership Invariant | Stage | Status |
|---|---|---|---|---|---|---|---|---|
| `Stores` | `(MerchantAccountId)` | `MerchantAccounts` | `(Id)` (`PK`) | NOT NULL | `Restrict` | Every Store belongs to 1 account | 1 | `ACCEPTED ADR` |
| `StoreSettings` | `(StoreId)` / `(CurrencyCode)` | `Stores` / `Currencies` | `(Id)` / `(Code)` (`PK`) | NOT NULL | `Restrict` | 1:1 Store settings & active ISO currency | Existing | `CURRENT` |
| `MerchantAccountMemberships` | `(MerchantAccountId)` / `(UserId)` | `MerchantAccounts` / `AspNetUsers` | `(Id)` (`PK`) | NOT NULL | `Restrict` | Valid account & global user | 2 | `ACCEPTED ADR` |
| `StoreMemberships` | `(MerchantAccountId, MerchantAccountMembershipId)` | `MerchantAccountMemberships` | `(MerchantAccountId, Id)` (`AK`) | NOT NULL | `Restrict` | Child membership matches parent account | 2 | `ACCEPTED ADR` |
| `StoreMemberships` | `(MerchantAccountId, StoreId)` | `Stores` | `(MerchantAccountId, Id)` (`AK`) | NOT NULL | `Restrict` | Store belongs to same account | 2 | `ACCEPTED ADR` |
| `StoreCustomerProfiles` | `(StoreId)` / `(AppUserId)` | `Stores` / `AspNetUsers` | `(Id)` (`PK`) | `AppUserId` NULL | `Restrict` | Guest or linked Store-isolated customer | 2 | `ACCEPTED ADR` |
| `StoreSupportedVerticals` | `(StoreId)` / `(VerticalId)` | `Stores` / `CommerceVerticals` | `(Id)` (`PK`) | NOT NULL | `Cascade`/`Restrict` | Store allow-list of verticals | 3A | `ACCEPTED ADR` |
| `StoreVerticalProfiles` | `(StoreId, PrimaryVerticalId)` | `StoreSupportedVerticals` | `(StoreId, VerticalId)` (`PK`) | NOT NULL | `Restrict` | Primary vertical is enabled for Store | 3A | `ACCEPTED ADR` |
| `Catalogs` | `(MerchantAccountId)` / `(PrimaryVerticalId)` | `MerchantAccounts` / `CommerceVerticals` | `(Id)` (`PK`) | NOT NULL | `Restrict` | Account-owned vertical-classified Catalog | 3A | `ACCEPTED ADR` |
| `StoreCatalogs` | `(MerchantAccountId, StoreId)` | `Stores` | `(MerchantAccountId, Id)` (`AK`) | NOT NULL | `Restrict` | Store belongs to same account | 3A | `ACCEPTED ADR` |
| `StoreCatalogs` | `(MerchantAccountId, CatalogId)` | `Catalogs` | `(MerchantAccountId, Id)` (`AK`) | NOT NULL | `Restrict` | Prohibits cross-account Catalog sharing | 3A | `ACCEPTED ADR` |
| `CatalogProductMappings` | `(StoreId, ProductId)` / `(MerchantAccountId, StoreId, CatalogId)` | `Products` / `StoreCatalogs` | `(StoreId, Id)` (`AK`) / `(MerchantAccountId, StoreId, CatalogId)` (`PK`) | NOT NULL | `Restrict` | Transitional 1:1 Product→Catalog backfill | 3A | `ACCEPTED ADR` (transitional) |
| `CatalogVariantMappings` | `(StoreId, ProductId, VariantId)` / `(ProductId, CatalogId, MerchantAccountId)` | `ProductVariants` / `CatalogProductMappings` | `(StoreId, ProductId, Id)` (`AK`) / `(ProductId, CatalogId, MerchantAccountId)` (`AK`) | NOT NULL | `Restrict` | Transitional Variant→Product Catalog parity | 3A | `ACCEPTED ADR` (transitional) |
| `MerchantBrandMappings` | `(SourceStoreId, SourceBrandId)` / `(MerchantAccountId, SourceStoreId)` | `Brands` / `Stores` | `(StoreId, Id)` (`AK`) / `(MerchantAccountId, Id)` (`AK`) | NOT NULL | `Restrict` | Transitional source-side Brand ownership | 3A | `ACCEPTED ADR` (transitional) |
| `MerchantBrandMappings` | `(MerchantAccountId, TargetBrandId)` | `Brands` | `(MerchantAccountId, Id)` (`AK`) | NOT NULL | `Restrict` | Deferred target-side Brand ownership | 3B | `ACCEPTED ADR` (transitional) |
| `CatalogProductTypes` | `(CatalogId)` | `Catalogs` | `(Id)` (`PK`) | NOT NULL | `Restrict` | Type belongs to single Catalog | 3A | `OWNER_APPROVED (DB-05)` |
| `CatalogAttributeDefinitions` | `(CatalogId)` | `Catalogs` | `(Id)` (`PK`) | NOT NULL | `Restrict` | Canonical attr def belongs to single Catalog | 3A | `ACCEPTED ADR` |
| `CatalogAttributeEnumValues` | `(CatalogId, AttributeDefinitionId)` | `CatalogAttributeDefinitions` | `(CatalogId, Id)` (`AK`) | NOT NULL | `Restrict` | Controlled enum belongs to same-Catalog attr def | 3A | `OWNER_APPROVED (DB-06)` |
| `CatalogProductTypeAttributes` | `(CatalogId, CatalogProductTypeId)` / `(CatalogId, AttributeDefinitionId)` | `CatalogProductTypes` / `CatalogAttributeDefinitions` | `(CatalogId, Id)` (`AK`) | NOT NULL | `Cascade`/`Restrict` | Type binds only same-Catalog attributes | 3A | `OWNER_APPROVED (DB-05)` |
| `StoreAttributeDefinitions` | `(StoreId)` | `Stores` | `(Id)` (`PK`) | NOT NULL | `Restrict` | Store-only attr isolation | 3A | `ACCEPTED ADR` |
| `Brands` | `(MerchantAccountId)` | `MerchantAccounts` | `(Id)` (`PK`) | NOT NULL | `Restrict` | Re-owned from `StoreId` to account | 3B | `ACCEPTED ADR` |
| `MediaAssets` | `(MerchantAccountId)` | `MerchantAccounts` | `(Id)` (`PK`) | NOT NULL | `Restrict` | Account-owned reusable media | 3A/3B | `ACCEPTED ADR` |
| `Products` | `(MerchantAccountId, CatalogId)` | `Catalogs` | `(MerchantAccountId, Id)` (`AK`) | NOT NULL | `Restrict` | Product belongs to account's Catalog (`F-02` immutable) | 3B | `ACCEPTED ADR` |
| `Products` | `(CatalogId, CatalogProductTypeId)` | `CatalogProductTypes` | `(CatalogId, Id)` (`AK`) | NOT NULL | `Restrict` | Type belongs to same Catalog | 3B | `OWNER_APPROVED (DB-05)` |
| `Products` | `(MerchantAccountId, BrandId)` | `Brands` | `(MerchantAccountId, Id)` (`AK`) | `BrandId` NULL | `Restrict` | No cross-account Brand reference | 3B | `ACCEPTED ADR` |
| `TaxonomyReleases` | `(SchemeId)` | `TaxonomySchemes` | `(Id)` (`PK`) | NOT NULL | `Restrict` | Release belongs to single provider-neutral scheme | 3A | `OWNER_APPROVED (DB-08)` |
| `TaxonomyNodes` | `(SchemeId, ReleaseId)` / `(SchemeId, ReleaseId, ParentNodeId)` | `TaxonomyReleases` / `TaxonomyNodes` | `(SchemeId, Id)` (`AK`) / `(SchemeId, ReleaseId, Id)` (`AK`) | `ParentNodeId` NULL | `Restrict` | Same-Scheme & exact-Release tree integrity + `hierarchyid` `Path` (`DB-08-A`) | 3A | `OWNER_APPROVED (DB-08)` |
| `TaxonomyNodeTranslations` | `(NodeId)` | `TaxonomyNodes` | `(Id)` (`PK`) | NOT NULL | `Cascade` | Localized node labels per culture | 3A | `OWNER_APPROVED (DB-08)` |
| `ProductClassifications` | `(CatalogId, ProductId)` / `(SchemeId, ReleaseId, NodeId)` | `Products` / `TaxonomyNodes` | `(CatalogId, Id)` (`AK`) / `(SchemeId, ReleaseId, Id)` (`AK`) | NOT NULL | `Restrict` | Pinned exact scheme/release/node classification | 3B | `OWNER_APPROVED (DB-08)` |
| `ProductVariants` | `(CatalogId, ProductId)` | `Products` | `(CatalogId, Id)` (`AK`) | NOT NULL | `Restrict` | Variant matches parent Product's Catalog (`F-02` immutable) | 3B | `ACCEPTED ADR` |
| `ProductOptions` / `ProductOptionValues` / `ProductVariantOptionValues` | Target Catalog-scoped FKs | `Products` / `ProductVariants` / `ProductOptions` | — | — | `Restrict` | Stage 3B discovery contract | 3B | `OPEN — DISCOVERY REQUIRED` |
| `ProductAttributeValues` | `(CatalogId, ProductId)` / `(CatalogId, AttributeDefinitionId, Scope, DataType, IsMultiValued)` / `(CatalogId, AttributeDefinitionId, EnumValueCode)` | `Products` / `CatalogAttributeDefinitions` / `CatalogAttributeEnumValues` | `(CatalogId, Id)` (`AK`) / `(CatalogId, Id, Scope, DataType, IsMultiValued)` (`AK`) / `(CatalogId, AttributeDefinitionId, Code)` (`AK`) | `EnumValueCode` NULL | `Cascade`/`Restrict` | Same-Catalog, Scope=1, DataType, Cardinality & Enum match (`DB-06-A`) | 3B | `OWNER_APPROVED (DB-06)` |
| `VariantAttributeValues` | `(CatalogId, ProductId, VariantId)` / `(CatalogId, AttributeDefinitionId, Scope, DataType, IsMultiValued)` / `(CatalogId, AttributeDefinitionId, EnumValueCode)` | `ProductVariants` / `CatalogAttributeDefinitions` / `CatalogAttributeEnumValues` | `(CatalogId, ProductId, Id)` (`AK`) / `(CatalogId, Id, Scope, DataType, IsMultiValued)` (`AK`) / `(CatalogId, AttributeDefinitionId, Code)` (`AK`) | `EnumValueCode` NULL | `Cascade`/`Restrict` | Same-Catalog, Scope=2, DataType, Cardinality & Enum match (`DB-06-A`) | 3B | `OWNER_APPROVED (DB-06)` |
| `StoreListings` | `(MerchantAccountId, StoreId, CatalogId)` | `StoreCatalogs` | `(MerchantAccountId, StoreId, CatalogId)` (`PK`) | NOT NULL | `Restrict` | Listing requires attached StoreCatalog | 3B | `ACCEPTED ADR` |
| `StoreListings` | `(MerchantAccountId, CatalogId, ProductId)` | `Products` | `(MerchantAccountId, CatalogId, Id)` (`AK`) | NOT NULL | `Restrict` | Product belongs to attached Catalog | 3B | `ACCEPTED ADR` |
| `StoreVariantOffers` | `(StoreId, StoreListingId, ProductId)` | `StoreListings` | `(StoreId, Id, ProductId)` (`AK`) | NOT NULL | `Restrict` | Offer matches parent listing Product | 3B | `ACCEPTED ADR` |
| `StoreVariantOffers` | `(CatalogId, ProductId, VariantId)` | `ProductVariants` | `(CatalogId, ProductId, Id)` (`AK`) | NOT NULL | `Restrict` | Offer references Variant of same Product | 3B | `ACCEPTED ADR` |
| `Categories` | `(StoreId, ParentCategoryId)` | `Categories` | `(StoreId, Id)` (`AK`) | `ParentCategoryId` NULL | `Restrict` | Same-Store category hierarchy | Existing | `CURRENT` |
| `StoreListingCategories` | `(StoreId, StoreListingId)` / `(StoreId, CategoryId)` | `StoreListings` / `Categories` | `(StoreId, Id)` (`AK`) | NOT NULL | `Cascade`/`Restrict` | Same-Store category placement | 3B | `ACCEPTED ADR` |
| `StoreListingAttributeValues` | `(StoreId, StoreListingId)` / `(StoreId, StoreAttributeDefinitionId, DataType, IsMultiValued)` | `StoreListings` / `StoreAttributeDefinitions` | `(StoreId, Id)` (`AK`) / `(StoreId, Id, DataType, IsMultiValued)` (`AK`) | NOT NULL | `Cascade`/`Restrict` | Store-only attr isolation + DataType & cardinality match (`DB-06-A`; `Enum = 6` deferred until `StoreAttributeEnumValues` FK is approved) | 3B | `ACCEPTED ADR` + `DB-06-A` |
| `FacetConfigurations` | `(MerchantAccountId, StoreId)` / `(MerchantAccountId, StoreId, CatalogId)` / `(CatalogId, AttributeDefinitionId)` / `(StoreId, StoreAttributeDefinitionId)` / `(StoreId, CategoryId)` | `Stores` / `StoreCatalogs` / `CatalogAttributeDefinitions` / `StoreAttributeDefinitions` / `Categories` | `(MerchantAccountId, Id)` (`AK`) / `(MerchantAccountId, StoreId, CatalogId)` (`PK`) / `(CatalogId, Id)` (`AK`) / `(StoreId, Id)` (`AK`) / `(StoreId, Id)` (`AK`) | Catalog/Store/Cat pairs NULL by source | `Restrict` | Same-Store & attached-Catalog facet integrity (`CK_CatalogAttrPair` + `CK_ExactlyOneSource`) | 3B | `OWNER_APPROVED (DB-07)` |
| `ProductMedia` | `(MerchantAccountId, CatalogId, ProductId)` / `(MerchantAccountId, MediaAssetId)` | `Products` / `MediaAssets` | `(MerchantAccountId, CatalogId, Id)` / `(MerchantAccountId, Id)` (`AK`) | NOT NULL | `Cascade`/`Restrict` | Same-account Product media | 3B | `ACCEPTED ADR` |
| `ProductVariantMedia` | `(MerchantAccountId, CatalogId, ProductId)` + `(CatalogId, ProductId, VariantId)` + `(MerchantAccountId, MediaAssetId)` | `Products` + `ProductVariants` + `MediaAssets` | Exact AKs above | NOT NULL | `Restrict`/`Cascade`/`Restrict` | Proves Variant & Media share account | 3B | `ACCEPTED ADR` |
| `StoreListingMedia` | `(MerchantAccountId, StoreId, StoreListingId)` / `(MerchantAccountId, MediaAssetId)` | `StoreListings` / `MediaAssets` | `(MerchantAccountId, StoreId, Id)` / `(MerchantAccountId, Id)` (`AK`) | NOT NULL | `Cascade`/`Restrict` | Same-account listing media override | 3B | `ACCEPTED ADR` |
| `CatalogSkuRegistry` | `(CatalogId, ProductId)` / `(CatalogId, ProductId, VariantId)` | `Products` / `ProductVariants` | `(CatalogId, Id)` (`AK`) / `(CatalogId, ProductId, Id)` (`AK`) | `VariantId` NULL | `Cascade` | Exact AK match; cross-table Catalog SKU uniqueness | 3B | `OWNER_APPROVED (DB-11)` |
| `StoreSkuRegistry` | `(StoreId, StoreListingId)` / `(StoreId, StoreListingId, StoreVariantOfferId)` | `StoreListings` / `StoreVariantOffers` | `(StoreId, Id)` (`AK`) / **`AK_SVO_Store_Listing_Id(StoreId, StoreListingId, Id)`** (`AK`) | `StoreVariantOfferId` NULL | `Cascade` | Option A exact AK match; cross-table Store SKU uniqueness | 3B | `OWNER_APPROVED (DB-11)` |
| `InventoryItems` | `(StoreId, StoreListingId, ProductId)` / `(StoreId, StoreListingId, StoreVariantOfferId, ProductId, VariantId)` | `StoreListings` / `StoreVariantOffers` | Exact AKs (`CK_PairedNull`) | Offer/Variant NULL | `Restrict` | Option A sellable stock identity | 3B | `ACCEPTED ADR` |
| `InventoryAdjustments` | `(StoreId, StoreListingId, ProductId)` / `(StoreId, StoreListingId, StoreVariantOfferId, ProductId, VariantId)` + `(StoreId, OrderId)` / `(StoreId, OrderId, OrderItemId)` | `StoreListings` / `StoreVariantOffers` / `Orders` / `OrderItems` | Exact AKs (`CK_PairedNull`) | Offer/Variant/Order NULL by op | `Restrict` | Historical ledger traceability + paired variant nullability | 3B | `ACCEPTED ADR` |
| `StockCountLines` | `(StoreId, StockCountSessionId)` / `(StoreId, StoreListingId, ProductId)` / Offer AK / `(StoreId, InventoryAdjustmentId)` | `StockCountSessions` / `StoreListings` / `StoreVariantOffers` / `InventoryAdjustments` | Exact AKs (`CK_PairedNull`) | Offer/Variant/Adj NULL | `Cascade`/`Restrict` | Stock observation traceability | 3B | `ACCEPTED ADR` |
| `CartItems` | `(StoreId, CartId)` / `(StoreId, StoreListingId, ProductId)` / Offer AK | `Carts` / `StoreListings` / `StoreVariantOffers` | Exact AKs (`CK_PairedNull`) | Offer/Variant NULL | `Cascade`/`Restrict` | Active cart sellable identity | 3B | `ACCEPTED ADR` |
| `CheckoutRequests` | `(StoreId, OrderId)` | `Orders` | `(StoreId, Id)` (`AK`) | `OrderId` NULL | `Restrict` | Durable checkout idempotency link | Existing | `CURRENT` |
| `Orders` | `(StoreId)` / `(CurrencyCode)` / `(StoreId, DeliveryZoneId)` | `Stores` / `Currencies` / `DeliveryZones` | `(Id)` / `(Code)` / `(StoreId, Id)` (`AK`) | `DeliveryZoneId` NULL | `Restrict` | Same-Store order & delivery zone | Existing | `CURRENT` |
| `OrderItems` *(A+B)* | `(StoreId, OrderId)` / `(CatalogId, ProductId)` / `(CatalogId, ProductId, VariantId)` / `(StoreId, StoreListingId, ProductId)` / Offer AK | `Orders` / `Products` / `ProductVariants` / `StoreListings` / `StoreVariantOffers` | Exact AKs (`CK_PairedNull`) | Offer/Variant NULL | `Restrict` | Combined historical traceability (`F-04`) | 3B | `OWNER_APPROVED (DB-12/F-04; impl pending)` |
| `OrderItemSelectedOptions` | `(StoreId, OrderItemId)` | `OrderItems` | `(StoreId, Id)` (`AK`) | NOT NULL | `Restrict` | Immutable relational selected-option snapshot | 3B | `OWNER_APPROVED (DB-12/F-04)` |
| `OrderItemDiscountAllocations` | `(StoreId, OrderItemId)` | `OrderItems` | `(StoreId, Id)` (`AK`) | NOT NULL | `Restrict` | Immutable relational discount allocation snapshot | 3B | `OWNER_APPROVED (DB-12/F-04)` |
| `OrderStatusHistories` / `FulfillmentAttempts` | `(StoreId, OrderId)` | `Orders` | `(StoreId, Id)` (`AK`) | NOT NULL | `Restrict` | Same-Store order lifecycle history | Existing | `CURRENT` |
| `CustomerReturns` | `(StoreId)` / `(StoreId, OrderId)` | `Stores` / `Orders` | `(Id)` / `(StoreId, Id)` (`AK`) | NOT NULL | `Restrict` | Same-Store return link | Existing | `CURRENT` |
| `CustomerReturnItems` | `(StoreId, CustomerReturnId)` / `(StoreId, OrderItemId)` / `RestockedVariantId` | `CustomerReturns` / `OrderItems` / `ProductVariants` (`StoreVariantOffers` TBD) | Exact AKs | `VariantId`/`RestockedVariantId` NULL | `Cascade`/`Restrict` | Return & restock target | 3B | `OPEN — DISCOVERY REQUIRED` |

---

## 11. Attribute Storage Integrity & Facet Filtering (`DB-06` & `DB-07`: `OWNER_APPROVED_BY_EXPLICIT_CONVERSATION`)

- **Hybrid Typed Relational (`DB-06`):** Authoritative commercial attributes are stored in typed relational columns across `ProductAttributeValues`, `VariantAttributeValues`, and `StoreListingAttributeValues`. Unrestricted JSON or untyped EAV is **prohibited** for authoritative commercial attributes.
- **Database-enforced Scope + DataType + Cardinality integrity (`DB-06-A`):** `CatalogAttributeDefinitions` exposes `AK(CatalogId, Id, Scope, DataType, IsMultiValued)` referenced by `ProductAttributeValues` (`Scope CHECK = 1`) and `VariantAttributeValues` (`Scope CHECK = 2`), and `StoreAttributeDefinitions` exposes `AK(StoreId, Id, DataType, IsMultiValued)` referenced by `StoreListingAttributeValues` — so SQL Server enforces **Scope + DataType + `IsMultiValued` consistency** directly without triggers or cross-table `CHECK`.
- **Controlled enumerations (`CatalogAttributeEnumValues`):** Authoritative Catalog enum values live in `CatalogAttributeEnumValues` (supporting bilingual localized labels), NOT exclusively inside JSON. For Store-owned attributes, Option A restricts `StoreAttributeDefinitions.DataType` to `1..5` (deferring `Enum = 6` until `StoreAttributeEnumValues` is formally approved).
- **Multi-valued attributes:** Stored as individual relational rows with explicit cardinality/uniqueness: `WHERE IsMultiValued = 0` enforces one row per `(owner, attributeDefinition)`; `WHERE IsMultiValued = 1` enforces uniqueness via **6 per-type filtered unique indexes** (`EnumValueCode`, `NormalizedText`, `DecimalValue`, `IntValue`, `BoolValue`, `DateValue`, each `IS NOT NULL`) across all 3 value tables (`18` total — see §14 and §21.1). Never store authoritative multi-valued commercial facts as JSON arrays.
- **JSON boundary:** Bounded JSON is permitted **only** for non-authoritative metadata (`ValidationRulesJson`, `DisplayConfigJson`, layout/presentation settings).
- **Facet filtering (`DB-07`):** `CatalogAttributeDefinition.IsFilterable` indicates technical eligibility only and does **NOT** automatically create Storefront facets. `FacetConfigurations` provides Store-wide defaults (`CategoryId IS NULL`) and Category-specific overrides (including explicit hide via `IsVisible = 0`). Each row references **exactly one** source: Catalog attribute pair (`CatalogId`, `AttributeDefinitionId`), Store attribute (`StoreAttributeDefinitionId`), or explicit allow-listed `BuiltInKey`. `FacetKind` (`Terms` / `Range` / `Boolean`) must match source `DataType`. Filtering uses **OR within a facet, AND across facets**, **same eligible active Variant/`StoreVariantOffer`** for variant-level predicates (e.g., `Size = M AND Color = Black` must match one offer), and default facet counts of **`COUNT(DISTINCT StoreListingId)`**. Attributes from different Catalogs are never auto-merged.
- **Indexing:** Workload-driven only; validate against SQL Server 2022 execution plans before finalizing physical attribute indexes.

---

## 12. Unit of Measure (UoM) & Quantity Model (`DB-10`: `OWNER_APPROVED_BY_EXPLICIT_CONVERSATION`)

| Concept | Storage / Precision | Purpose |
|---|---|---|
| `NetContentValue` / `NetContentUnit` | `Products` (`decimal(18,6)` / `varchar(16)`) | Package content (e.g., `500 GRM`, `1 KGM`); strictly separate from Sales/Inventory qty |
| `SalesUnitCode` | `StoreListings` (`varchar(16)`, UN/CEFACT Rec 20) | Selling unit (examples: `KGM`, `GRM`, `LTR`, `MTR`, `PCE` — non-exhaustive) |
| `InventoryUnitCode` | `StoreListings` / `InventoryItems` (`varchar(16)`) | Stock-keeping unit (UN/CEFACT Rec 20) |
| `ConversionFactor` | `StoreListings` (`decimal(18,8)`, `> 0`) | Product-specific deterministic factor: **`InventoryQuantity = SalesQuantity × ConversionFactor`** |
| `OrderQuantityIncrement` | `StoreListings` (`decimal(18,6)`, `> 0`) | Permitted purchase step (e.g., `1 PCE`, `0.001 KGM`, `0.250 MTR`, `6 PCE`) |
| `UnitPriceBasis` | `StoreListings` (`varchar(16) NULL`) | Display reference (e.g., `per 1 kg`, `per 100 ml`) |

- **Approved quantity precision (`DB-10`):** **`decimal(18,6)`** across order quantities, reserved, on-hand, inventory adjustments, stock counts, cart items, and historical quantity snapshots. *(Supersedes the earlier `decimal(18,3)` recommendation.)*
- **Monetary precision (strictly separate):** **`decimal(19,4)`**. Never conflate money and quantity precision.
- **Floating-point prohibited:** Use C# `decimal` and SQL Server `decimal` exclusively — never `float` or `double`. Preserve purchased `SalesUnitCode` and `ConversionFactorSnapshot` on historical `OrderItems`; never silently retroactively round historical quantities after a conversion-factor change.

---

## 13. SKU Registry (`DB-11`) & Ownership Immutability (`DB-12 / F-02`)

### 13.1 Verified Current Implementation (`20261215123408` & `20261215135257`)
Verified directly from `AddProductSkuRegistry.cs`, `BackfillProductSkuRegistry.cs`, `ProductConfiguration.cs`, and `ProductVariantConfiguration.cs`:
- **Normalization expression:** `UPPER(LTRIM(RTRIM([Sku])))`; rows where `[Sku]` is `NULL` or `LEN(LTRIM(RTRIM([Sku]))) = 0` are ignored.
- **Trigger events:** `AFTER INSERT, UPDATE, DELETE` with `SET NOCOUNT ON;`.
- **Early-return condition:** `IF EXISTS (SELECT 1 FROM inserted) AND EXISTS (SELECT 1 FROM deleted) AND NOT UPDATE([Sku]) RETURN;`.
- **Multi-row update/delete behavior:** Deletes registry rows matching `deleted`, deletes registry rows matching `inserted` (by owner keys and `VariantId IS NULL` / `IS NOT NULL`), then inserts normalized non-empty SKUs from `inserted`. Duplicate normalized SKUs within a Store fail with SQL Server PK violation (`2627`) and roll back the statement transaction.
- **EF Core requirement:** `table.UseSqlOutputClause(false)` is required on both `Products` and `ProductVariants` because SQL Server disallows DML `OUTPUT` without `INTO` on tables with enabled triggers.
- **Migration `Down()` behavior:** `BackfillProductSkuRegistry.Down()` drops both triggers (`DROP TRIGGER IF EXISTS`) while retaining `ProductSkuRegistry` rows to avoid deleting live ownership data on rollback.

> **Critical Mutability Risk (Verified Finding → addressed by `DB-12 / F-02`):** Both existing triggers return early when `UPDATE([Sku])` is false. In C#, `Product.StoreId` and `ProductVariant.StoreId`/`ProductId` have `private set` with no public mutators — **however, there is NO SQL Server immutability trigger preventing direct SQL `UPDATE` of `StoreId` or `ProductId` independently of `Sku`**.

### 13.2 Target Dual SKU Registry (`DB-11`: `OWNER_APPROVED_BY_EXPLICIT_CONVERSATION`)
Preserve the two existing `ProductSkuRegistry` triggers throughout Stage 3A; replace them only during approved Stage 3B cutover. Target splits into two independent SKU namespaces (keeping actual SKU values on their source entities, and keeping `GTIN`/`MPN` strictly separate):
- **`CatalogSkuRegistry`:** `CatalogId uniqueidentifier NOT NULL`, `NormalizedSku nvarchar(64) NOT NULL` *(fixed CI collation)*, `ProductId uniqueidentifier NOT NULL`, `VariantId uniqueidentifier NULL`. `PK(CatalogId, NormalizedSku)`. Filtered `UX(CatalogId, ProductId) WHERE VariantId IS NULL`; Filtered `UX(CatalogId, VariantId) WHERE VariantId IS NOT NULL`. Composite FKs: `(CatalogId, ProductId) → Products`, `(CatalogId, ProductId, VariantId) → ProductVariants` (`ON DELETE CASCADE`).
- **`StoreSkuRegistry`:** `StoreId uniqueidentifier NOT NULL`, `NormalizedSku nvarchar(64) NOT NULL` *(fixed CI collation)*, `StoreListingId uniqueidentifier NOT NULL`, `StoreVariantOfferId uniqueidentifier NULL`. `PK(StoreId, NormalizedSku)`. Filtered `UX(StoreId, StoreListingId) WHERE StoreVariantOfferId IS NULL`; Filtered `UX(StoreId, StoreVariantOfferId) WHERE StoreVariantOfferId IS NOT NULL`. Composite FKs: `(StoreId, StoreListingId) → StoreListings(StoreId, Id)`, `(StoreId, StoreListingId, StoreVariantOfferId) → StoreVariantOffers(StoreId, StoreListingId, Id)` (**dedicated `AK_SVO_Store_Listing_Id`, Option A**; `ON DELETE CASCADE`).
- **Nullable Owner FKs (preferred):** Do **NOT** use polymorphic `OwnerType + OwnerId` as the sole ownership mechanism.
- **Deterministic normalization & triggers:** Trim + case-insensitive comparison + fixed SQL Server collation matching .NET normalization + allowed character/Unicode policy; empty/whitespace SKUs produce zero registry rows. Maintain via **set-based DML triggers** on `Products`, `ProductVariants`, `StoreListings`, and `StoreVariantOffers` (multi-row safe; `UseSqlOutputClause(false)` only on affected tables; measure trigger overhead).
- **Historical `OrderItem` SKU rule:** Capture exact sold identity SKU only (Simple → `Product.CatalogSku` + `StoreListing.StoreSku`; Variant → `ProductVariant.CatalogSku` + `StoreVariantOffer.StoreSku`). **Never** fall back from a missing Variant/Offer SKU to parent Product/Listing SKU; preserve `NULL`.

### 13.3 Canonical Ownership Immutability (`DB-12 / F-02`: `OWNER-RESOLVED — DESIGN APPROVED; IMPLEMENTATION VALIDATION PENDING`)
- **Immutable identity tuples:**
  - `Products`: `(Id, MerchantAccountId, CatalogId)`
  - `ProductVariants`: `(CatalogId, ProductId, Id)`
- **Enforcement layers:** Exclude ownership fields from ordinary update contracts/mutators; preserve composite AKs/FKs with **no `ON UPDATE CASCADE`**; enforce in SQL Server via a **set-based `AFTER UPDATE` trigger** comparing `deleted` vs `inserted` so **actual value changes fail atomically** while **no-op assignments** (setting a column to its existing value) succeed.
- **Migration timing:** Install the immutability trigger **only after** Stage 3B ownership backfill and reconciliation complete.
- **Wrong-Catalog correction:** Never update `CatalogId`. Create a new `Product` in the correct Catalog, copy only safe non-historical data, create required `StoreListings`, retain old identities for historical Orders/inventory/audit, and archive the old identity.
- **Required tests (`F-02`):** Ordinary updates succeed; direct SQL and `ExecuteUpdate` ownership changes rejected; no-op assignments allowed; multi-row ownership change fails atomically; `ProductVariant` ownership changes rejected; composite FKs/AKs remain valid.

---

## 14. Complete Index Register (Non-Deferred Target Tables)

*All proposed indexes below are **design specifications**, NOT measured query-plan results. Validate against real SQL Server execution plans before Stage 3B sign-off. EF Core convention FK indexes should be audited so redundant left-prefix indexes are not created.*

| Table | Index Name | Ordered Keys | Filter / Includes | Unique | Kind | Workload / Overlap Notes |
|---|---|---|---|---|---|---|
| `MerchantAccounts` | `PK_MerchantAccounts` | `(Id)` | — | Yes | PK | Tenant root lookup |
| `Stores` | `PK_Stores` / `AK_Stores_MerchantAccountId_Id` / `UX_Stores_Slug` | `(Id)` / `(MerchantAccountId, Id)` / `(Slug)` | — | Yes | PK/AK/UX | Slug resolution & account FK target |
| `StoreSettings` | `UX_StoreSettings_StoreId` | `(StoreId)` | — | Yes | UX | 1:1 Store settings lookup |
| `MerchantAccountMemberships` | `AK_MAM_Merchant_Id` / `UX_MAM_Merchant_User` | `(MerchantAccountId, Id)` / `(MerchantAccountId, UserId)` | — | Yes | AK/UX | Parent FK target & membership check |
| `StoreMemberships` | `UX_SM_Store_MAM` | `(StoreId, MerchantAccountMembershipId)` | — | Yes | UX | Active Store auth check |
| `StoreCustomerProfiles` | `UX_SCP_Store_AppUser` | `(StoreId, AppUserId)` | `WHERE AppUserId IS NOT NULL` | Yes | Filtered UX | Registered customer lookup |
| `CommerceVerticals` | `UX_CommerceVerticals_Code` | `(Code)` | — | Yes | UX | Code lookup |
| `StoreSupportedVerticals` | `PK_StoreSupportedVerticals` | `(StoreId, VerticalId)` | — | Yes | PK | Profile FK & allow-list check |
| `StoreVerticalProfiles` | `PK_StoreVerticalProfiles` | `(StoreId)` | — | Yes | PK | 1:1 Store vertical profile |
| `Catalogs` | `AK_Catalogs_MerchantAccountId_Id` | `(MerchantAccountId, Id)` | — | Yes | AK | Account FK target |
| `StoreCatalogs` | `PK_StoreCatalogs` | `(MerchantAccountId, StoreId, CatalogId)` | — | Yes | PK | Attachment lookup & Listing FK target |
| `StoreCatalogs` | `UX_StoreCatalogs_StoreId_IsDefault` | `(StoreId)` | `WHERE IsDefault = 1` | Yes | Filtered UX | At most 1 Default per Store |
| `StoreCatalogs` | `UX_StoreCatalogs_MerchantAccountId_CatalogId_IsDefault` | `(MerchantAccountId, CatalogId)` | `WHERE IsDefault = 1` | Yes | Filtered UX | At most 1 Store marks Catalog Default (`ADR-019` D3) |
| `CatalogProductTypes` | `AK_CPT_Catalog_Id` / `UX_CPT_Catalog_Code` | `(CatalogId, Id)` / `(CatalogId, Code)` | — | Yes | AK/UX | Product FK target & code uniqueness |
| `CatalogAttributeDefinitions` | `AK_CAD_Catalog_Id` | `(CatalogId, Id)` | — | Yes | AK | Principal candidate key supporting `FacetConfigurations` & `CatalogAttributeEnumValues` FKs (`OWNER_APPROVED` / Stage 3A) |
| `CatalogAttributeDefinitions` | `AK_CAD_Catalog_Id_Scope_Type_Card` / `UX_CAD_Catalog_Code` | `(CatalogId, Id, Scope, DataType, IsMultiValued)` / `(CatalogId, Code)` | — | Yes | AK/UX | Typed attr + cardinality FK target & code uniqueness (`DB-06-A`) |
| `CatalogAttributeEnumValues` | `AK_CAEV_Catalog_Attr_Code` | `(CatalogId, AttributeDefinitionId, Code)` | — | Yes | AK | Controlled enum FK target & uniqueness (single index; duplicate `UX` removed per §12.C) |
| `CatalogProductTypeAttributes` | `PK_CPTA` | `(CatalogId, CatalogProductTypeId, AttributeDefinitionId)` | — | Yes | PK | Authoring form load |
| `ProductAttributeValues` | `IX_PAV_Catalog_Attr_Enum` | `(CatalogId, AttributeDefinitionId, EnumValueCode, ProductId)` | `WHERE EnumValueCode IS NOT NULL` | No | Explicit | Enum facet filter (proposed) |
| `ProductAttributeValues` | `IX_PAV_Catalog_Attr_Dec` | `(CatalogId, AttributeDefinitionId, DecimalValue, ProductId)` | `WHERE DecimalValue IS NOT NULL` | No | Explicit | Numeric range filter (proposed) |
| `ProductAttributeValues` | `UX_PAV_SingleValue` | `(CatalogId, ProductId, AttributeDefinitionId)` | `WHERE IsMultiValued = 0` | Yes | Filtered UX | Single-valued attribute cardinality (`DB-06-A`) |
| `ProductAttributeValues` | `UX_PAV_MV_Enum` / `_Text` / `_Dec` / `_Int` / `_Bool` / `_Date` *(6 indexes)* | `(CatalogId, ProductId, AttributeDefinitionId, <typedCol>)` | `WHERE IsMultiValued = 1 AND <typedCol> IS NOT NULL` | Yes | Filtered UX | Multi-valued distinctness per type (`EnumValueCode`, `NormalizedText`, `DecimalValue`, `IntValue`, `BoolValue`, `DateValue`; §21.1) |
| `VariantAttributeValues` | `IX_VAV_Catalog_Attr_Enum` | `(CatalogId, AttributeDefinitionId, EnumValueCode, VariantId)` | `WHERE EnumValueCode IS NOT NULL` | No | Explicit | Variant-aware enum facet (proposed) |
| `VariantAttributeValues` | `IX_VAV_Catalog_Attr_Dec` | `(CatalogId, AttributeDefinitionId, DecimalValue, VariantId)` | `WHERE DecimalValue IS NOT NULL` | No | Explicit | Variant-aware numeric filter (proposed) |
| `VariantAttributeValues` | `UX_VAV_SingleValue` | `(CatalogId, ProductId, VariantId, AttributeDefinitionId)` | `WHERE IsMultiValued = 0` | Yes | Filtered UX | Single-valued variant attribute cardinality (`DB-06-A`) |
| `VariantAttributeValues` | `UX_VAV_MV_Enum` / `_Text` / `_Dec` / `_Int` / `_Bool` / `_Date` *(6 indexes)* | `(CatalogId, ProductId, VariantId, AttributeDefinitionId, <typedCol>)` | `WHERE IsMultiValued = 1 AND <typedCol> IS NOT NULL` | Yes | Filtered UX | Multi-valued distinctness per type (`EnumValueCode`, `NormalizedText`, `DecimalValue`, `IntValue`, `BoolValue`, `DateValue`; §21.1) |
| `StoreAttributeDefinitions` | `AK_SAD_Store_Id` / `AK_SAD_Store_Id_Type_Card` / `UX_SAD_Store_Code` | `(StoreId, Id)` / `(StoreId, Id, DataType, IsMultiValued)` / `(StoreId, Code)` | — | Yes | AK/UX | Store-only attr FK targets (`DB-06-A`) |
| `StoreListingAttributeValues` | `UX_SLAV_SingleValue` | `(StoreId, StoreListingId, StoreAttributeDefinitionId)` | `WHERE IsMultiValued = 0` | Yes | Filtered UX | Single-valued Store attr cardinality (`DB-06-A`) |
| `StoreListingAttributeValues` | `UX_SLAV_MV_Enum` / `_Text` / `_Dec` / `_Int` / `_Bool` / `_Date` *(6 indexes)* | `(StoreId, StoreListingId, StoreAttributeDefinitionId, <typedCol>)` | `WHERE IsMultiValued = 1 AND <typedCol> IS NOT NULL` | Yes | Filtered UX | Multi-valued distinctness per type (`EnumValueCode`, `NormalizedText`, `DecimalValue`, `IntValue`, `BoolValue`, `DateValue`; §21.1) |
| `TaxonomySchemes` | `UX_TaxonomySchemes_Code` | `(Code)` | — | Yes | UX | Scheme lookup (`OWNER_APPROVED`, `DB-08`) |
| `TaxonomyReleases` | `AK_TaxonomyReleases_Scheme_Id` / `UX_TaxonomyReleases_Scheme_Version` | `(SchemeId, Id)` / `(SchemeId, VersionCode)` | — | Yes | AK/UX | Release uniqueness & version lookup (`DB-08`) |
| `TaxonomyNodes` | `AK_TaxonomyNodes_Scheme_Release_Id` | `(SchemeId, ReleaseId, Id)` | — | Yes | AK | Same-Scheme/Release self-FK & `ProductClassifications` target (`DB-08-A`) |
| `TaxonomyNodes` | `UX_TaxonomyNodes_Release_Code` / `UX_TaxonomyNodes_Release_Path` | `(ReleaseId, Code)` / `(ReleaseId, Path)` | — | Yes | UX | Code lookup & `hierarchyid` subtree queries (`DB-08`, validate via exec plan) |
| `TaxonomyNodes` | `IX_TaxonomyNodes_Release_Parent_Sort` | `(ReleaseId, ParentNodeId, SortOrder)` | — | No | Explicit | Child-node tree navigation (`DB-08`, validate via exec plan) |
| `TaxonomyNodeTranslations` | `PK_TaxonomyNodeTranslations` | `(NodeId, CultureCode)` | — | Yes | PK | Localized label lookup (`DB-08`) |
| `ProductClassifications` | `UX_ProductClassifications_Primary_Per_Scheme` | `(CatalogId, ProductId, SchemeId)` | `WHERE IsPrimary = 1` | Yes | Filtered UX | At most 1 primary node per Scheme per Product (`DB-08`) |
| `Categories` | `AK_Categories_StoreId_Id` / `UX_Categories_StoreId_Slug` | `(StoreId, Id)` / `(StoreId, Slug)` | — | Yes | AK/UX | Existing category keys |
| `StoreListingCategories` | `PK_SLC` / `IX_SLC_Store_Cat_Listing` | `(StoreId, StoreListingId, CategoryId)` / `(StoreId, CategoryId, StoreListingId)` | — | Yes/No | PK/Explicit | Listing→Cat & Cat→Listing browse |
| `FacetConfigurations` | `IX_FacetConfigs_Store_Cat_Order` | `(StoreId, CategoryId, IsVisible, DisplayOrder)` | — | No | Explicit | Storefront filter sidebar load |
| `FacetConfigurations` | `UX_FC_Store_CatalogAttr` | `(StoreId, CatalogId, AttributeDefinitionId)` | `WHERE CategoryId IS NULL AND CatalogId IS NOT NULL` *(requires `CK_ExactlyOneSource` + `CK_CatalogAttrPair`)* | Yes | Filtered UX | Unique Store-wide Catalog-attr facet (`DB-07-A`) |
| `FacetConfigurations` | `UX_FC_Cat_CatalogAttr` | `(StoreId, CategoryId, CatalogId, AttributeDefinitionId)` | `WHERE CategoryId IS NOT NULL AND CatalogId IS NOT NULL` *(requires `CK_ExactlyOneSource` + `CK_CatalogAttrPair`)* | Yes | Filtered UX | Unique Category override Catalog-attr facet (`DB-07-A`) |
| `FacetConfigurations` | `UX_FC_Store_StoreAttr` | `(StoreId, StoreAttributeDefinitionId)` | `WHERE CategoryId IS NULL AND StoreAttributeDefinitionId IS NOT NULL` *(requires `CK_ExactlyOneSource`)* | Yes | Filtered UX | Unique Store-wide Store-attr facet (`DB-07-A`) |
| `FacetConfigurations` | `UX_FC_Cat_StoreAttr` | `(StoreId, CategoryId, StoreAttributeDefinitionId)` | `WHERE CategoryId IS NOT NULL AND StoreAttributeDefinitionId IS NOT NULL` *(requires `CK_ExactlyOneSource`)* | Yes | Filtered UX | Unique Category override Store-attr facet (`DB-07-A`) |
| `FacetConfigurations` | `UX_FC_Store_BuiltIn` | `(StoreId, BuiltInKey)` | `WHERE CategoryId IS NULL AND BuiltInKey IS NOT NULL` *(requires `CK_ExactlyOneSource`)* | Yes | Filtered UX | Unique Store-wide built-in facet (`DB-07-A`) |
| `FacetConfigurations` | `UX_FC_Cat_BuiltIn` | `(StoreId, CategoryId, BuiltInKey)` | `WHERE CategoryId IS NOT NULL AND BuiltInKey IS NOT NULL` *(requires `CK_ExactlyOneSource`)* | Yes | Filtered UX | Unique Category override built-in facet (`DB-07-A`) |
| `Products` | `AK_Products_CatalogId_Id` / `AK_Products_Merchant_Cat_Id` | `(CatalogId, Id)` / `(MerchantAccountId, CatalogId, Id)` | — | Yes | AK | Target ownership FKs |
| `Products` | `UX_Products_Catalog_Sku` | `(CatalogId, CatalogSku)` | `WHERE CatalogSku IS NOT NULL` | Yes | Filtered UX | Catalog SKU lookup |
| `ProductVariants` | `AK_PV_Catalog_Product_Id` / `UX_PV_Catalog_Product_Comb` / `UX_PV_Catalog_Sku` | `(CatalogId, ProductId, Id)` / `(CatalogId, ProductId, CombinationKey)` / `(CatalogId, CatalogSku)` | SKU `WHERE CatalogSku IS NOT NULL` | Yes | AK/UX/Filtered | Variant lookup & uniqueness |
| `StoreListings` | `UX_SL_Store_Product` / `AK_SL_Store_Id_Product` / `AK_SL_Merchant_Store_Id` | `(StoreId, ProductId)` / `(StoreId, Id, ProductId)` / `(MerchantAccountId, StoreId, Id)` | — | Yes | UX/AK | Listing uniqueness & FK targets |
| `StoreListings` | `IX_StoreListings_Store_Status_Price_Id` | `(StoreId, Status, Price, Id)` | `INCLUDE (CompareAtPrice, ProductId, IsFeatured)` | No | Explicit | Storefront listing & price sort |
| `StoreListings` | `IX_StoreListings_Store_Featured` | **`(StoreId, Id)`** | **`WHERE Status = 2 AND IsFeatured = 1`** | No | Explicit | Featured query (`Status`/`IsFeatured` excluded from key) |
| `StoreVariantOffers` | `AK_SVO_Store_Listing_Id` | `(StoreId, StoreListingId, Id)` | — | Yes | AK | Principal candidate key supporting `StoreSkuRegistry` FK (`PROPOSED` / Stage 3B) |
| `StoreVariantOffers` | `AK_SVO_Store_Listing_Id_Prod_Var` / `UX_SVO_Store_Listing_Variant` | `(StoreId, StoreListingId, Id, ProductId, VariantId)` / `(StoreId, StoreListingId, VariantId)` | — | Yes | AK/UX | Offer FK target & uniqueness |
| `StoreVariantOffers` | `IX_SVO_Store_Listing_Active` | `(StoreId, StoreListingId, IsActive, SortOrder)` | `INCLUDE (VariantId, Price, CompareAtPriceMode, CompareAtPrice)` | No | Explicit | PDP offer resolution |
| `Brands` | `AK_Brands_Merchant_Id` / `UX_Brands_Merchant_Slug` | `(MerchantAccountId, Id)` / `(MerchantAccountId, Slug)` | — | Yes | AK/UX | Post-3B Brand ownership |
| `MediaAssets` | `AK_MediaAssets_Merchant_Id` | `(MerchantAccountId, Id)` | — | Yes | AK | Media link FK target |
| `ProductMedia` | `PK_ProductMedia` | `(ProductId, MediaAssetId)` | — | Yes | PK | Product gallery lookup (`PROPOSED`) |
| `ProductMedia` | `UX_ProductMedia_Product_SortOrder` | `(ProductId, SortOrder)` | — | Yes | UX | Ordered Product gallery (`PROPOSED`) |
| `ProductVariantMedia` | `PK_ProductVariantMedia` | `(VariantId, MediaAssetId)` | — | Yes | PK | Variant gallery lookup (`PROPOSED`) |
| `ProductVariantMedia` | `UX_ProductVariantMedia_Variant_SortOrder` | `(VariantId, SortOrder)` | — | Yes | UX | Ordered Variant gallery (`PROPOSED`) |
| `StoreListingMedia` | `PK_StoreListingMedia` | `(StoreListingId, MediaAssetId)` | — | Yes | PK | Listing override gallery (`PROPOSED`) |
| `StoreListingMedia` | `UX_StoreListingMedia_Listing_SortOrder` | `(StoreListingId, SortOrder)` | — | Yes | UX | Ordered listing gallery (`PROPOSED`) |
| `CatalogSkuRegistry` | `PK_CatalogSkuRegistry` | `(CatalogId, NormalizedSku)` | — | Yes | PK | Catalog SKU uniqueness (`PROPOSED`) |
| `CatalogSkuRegistry` | `UX_CatalogSkuRegistry_ProductOwner` | `(CatalogId, ProductId)` | `WHERE VariantId IS NULL` | Yes | Filtered UX | Simple product SKU owner (`PROPOSED`) |
| `CatalogSkuRegistry` | `UX_CatalogSkuRegistry_VariantOwner` | `(CatalogId, VariantId)` | `WHERE VariantId IS NOT NULL` | Yes | Filtered UX | Variant SKU owner (`PROPOSED`) |
| `StoreSkuRegistry` | `PK_StoreSkuRegistry` | `(StoreId, NormalizedSku)` | — | Yes | PK | Store SKU uniqueness (`PROPOSED`) |
| `StoreSkuRegistry` | `UX_StoreSkuRegistry_ListingOwner` | `(StoreId, StoreListingId)` | `WHERE StoreVariantOfferId IS NULL` | Yes | Filtered UX | Simple listing SKU owner (`PROPOSED`) |
| `StoreSkuRegistry` | `UX_StoreSkuRegistry_OfferOwner` | `(StoreId, StoreVariantOfferId)` | `WHERE StoreVariantOfferId IS NOT NULL` | Yes | Filtered UX | Offer SKU owner (`PROPOSED`) |
| `InventoryItems` | `UX_InventoryItems_Store_Listing_Simple` | `(StoreId, StoreListingId)` | `WHERE StoreVariantOfferId IS NULL` | Yes | Filtered UX | Simple stock identity (`ACCEPTED ADR`) |
| `InventoryItems` | `UX_InventoryItems_Store_Offer` | `(StoreId, StoreVariantOfferId)` | `WHERE StoreVariantOfferId IS NOT NULL` | Yes | Filtered UX | Offer stock identity (`ACCEPTED ADR`) |
| `InventoryItems` | `IX_InventoryItems_Store_Listing_Avail` | `(StoreId, StoreListingId, StoreVariantOfferId)` | `INCLUDE (OnHand, Reserved)` | No | Explicit | Availability lookup (`PROPOSED`) |
| `InventoryAdjustments` | `AK_InventoryAdjustments_StoreId_Id` | `(StoreId, Id)` | — | Yes | AK | StockCountLine FK target (`CURRENT`) |
| `InventoryAdjustments` | `IX_InventoryAdjustments_StoreId_OccurredAtUtc` | `(StoreId, OccurredAtUtc)` | — | No | Explicit | Audit ledger history (`CURRENT`) |
| `InventoryAdjustments` | `UX_InventoryAdjustments_OrderItem_WriteOff` | `(StoreId, OrderItemId)` | `WHERE OperationType IN (1, 2)` | Yes | Filtered UX | At most 1 write-off per line (`CURRENT`) |
| `InventoryAdjustments` | `UX_InventoryAdjustments_OrderItem_Commit` | `(StoreId, OrderItemId)` | `WHERE OperationType = 6` | Yes | Filtered UX | At most 1 commit per line (`CURRENT`) |
| `StockCountSessions` | `AK_StockCountSessions_StoreId_Id` | `(StoreId, Id)` | — | Yes | AK | StockCountLine FK target (`CURRENT`) |
| `StockCountSessions` | `UX_StockCountSessions_StoreId_CountReference` | `(StoreId, CountReference)` | — | Yes | UX | Reference uniqueness (`CURRENT`) |
| `StockCountSessions` | `IX_StockCountSessions_StoreId_Status_CreatedAtUtc` | `(StoreId, Status, CreatedAtUtc)` | — | No | Explicit | Merchant session list (`CURRENT`) |
| `StockCountLines` | `IX_StockCountLines_StoreId_SessionId` | `(StoreId, StockCountSessionId)` | — | No | Explicit | Lines by session (`CURRENT`) |
| `StockCountLines` | `IX_StockCountLines_StoreId_ActiveLease` | `(StoreId, HasActiveLease, LeaseExpiresAtUtc)` | — | No | Explicit | Lease expiration sweep (`CURRENT`) |
| `StockCountLines` | `UX_StockCountLines_ActiveLease_Simple` | `(StoreId, StoreListingId)` | `WHERE StoreVariantOfferId IS NULL AND HasActiveLease = 1` | Yes | Filtered UX | Single active count lease (`ACCEPTED ADR` target) |
| `StockCountLines` | `UX_StockCountLines_ActiveLease_Offer` | `(StoreId, StoreListingId, StoreVariantOfferId)` | `WHERE StoreVariantOfferId IS NOT NULL AND HasActiveLease = 1` | Yes | Filtered UX | Single active offer lease (`ACCEPTED ADR` target) |
| `Carts` | `AK_Carts_StoreId_Id` | `(StoreId, Id)` | — | Yes | AK | CartItems FK target (`CURRENT`) |
| `Carts` | `UX_Carts_StoreId_CustomerId` | `(StoreId, CustomerId)` | — | Yes | UX | 1 cart per customer per Store (`CURRENT`) |
| `CartItems` | `UX_CartItems_StoreId_CartId_ListingId_Simple` | `(StoreId, CartId, StoreListingId)` | `WHERE StoreVariantOfferId IS NULL` | Yes | Filtered UX | Unique simple line (`ACCEPTED ADR` target) |
| `CartItems` | `UX_CartItems_StoreId_CartId_OfferId` | `(StoreId, CartId, StoreVariantOfferId)` | `WHERE StoreVariantOfferId IS NOT NULL` | Yes | Filtered UX | Unique offer line (`ACCEPTED ADR` target) |
| `Orders` | `AK_Orders_StoreId_Id` | `(StoreId, Id)` | — | Yes | AK | Dependent order FK target (`CURRENT`) |
| `Orders` | `UX_Orders_StoreId_OrderNumber` | `(StoreId, OrderNumber)` | — | Yes | UX | Unique order number per Store (`CURRENT`) |
| `Orders` | `UX_Orders_StoreId_CustomerId_CheckoutIdempotencyKey` | `(StoreId, CustomerId, CheckoutIdempotencyKey)` | `WHERE CheckoutIdempotencyKey IS NOT NULL` | Yes | Filtered UX | Durable checkout idempotency (`CURRENT`) |
| `Orders` | `IX_Orders_StoreId_CustomerId_CreatedAtUtc` | `(StoreId, CustomerId, CreatedAtUtc)` | — | No | Explicit | Customer order history (`CURRENT`) |
| `Orders` | `IX_Orders_StoreId_CreatedAtUtc_Id` | `(StoreId, CreatedAtUtc DESC, Id ASC)` | — | No | Explicit | Merchant order list pagination (`CURRENT`) |
| `Orders` | `IX_Orders_Pending_ReservationExpiresAtUtc_Id` | `(OrderStatus, ReservationExpiresAtUtc, Id)` | `WHERE OrderStatus = 1` | No | Explicit | Expired reservation sweep (`CURRENT`) |
| `OrderItems` | `AK_OrderItems_StoreId_Id` | `(StoreId, Id)` | — | Yes | AK | ReturnItem FK target (`CURRENT`) |
| `OrderItems` | `AK_OrderItems_StoreId_OrderId_Id` | `(StoreId, OrderId, Id)` | — | Yes | AK | Adjustment/Attempt FK target (`CURRENT`) |
| `OrderItems` | `IX_OrderItems_StoreId_ProductId` | `(StoreId, ProductId)` | — | No | Explicit | Legacy/product sales lookup (`CURRENT`) |
| `OrderItems` | `IX_OrderItems_StoreId_StoreListingId` | `(StoreId, StoreListingId)` | — | No | Explicit | `OPEN — QUERY WORKLOAD REQUIRED` (`PROPOSED`) |
| `OrderItemSelectedOptions` | `IX_OISO_Store_OrderItem_Sort` | `(StoreId, OrderItemId, SortOrder)` | — | No | Explicit | Load selected-option snapshots (`OWNER_APPROVED`, `F-04`) |
| `OrderItemDiscountAllocations` | `IX_OIDA_Store_OrderItem_Sort` | `(StoreId, OrderItemId, SortOrder)` | — | No | Explicit | Load discount-allocation snapshots (`OWNER_APPROVED`, `F-04`) |
| `FulfillmentAttempts` | `AK_FulfillmentAttempts_StoreId_OrderId_Id` | `(StoreId, OrderId, Id)` | — | Yes | AK | AttemptItem FK target (`CURRENT`) |
| `FulfillmentAttempts` | `UX_FulfillmentAttempts_StoreId_OrderId_Active` | `(StoreId, OrderId)` | `WHERE IsActive = 1` | Yes | Filtered UX | Single active attempt (`CURRENT`) |
| `FulfillmentAttempts` | `UX_FulfillmentAttempts_StoreId_OrderId_AttemptNumber` | `(StoreId, OrderId, AttemptNumber)` | `WHERE AttemptNumber IS NOT NULL` | Yes | Filtered UX | Sequential attempt number (`CURRENT`) |
| `FulfillmentAttempts` | `UX_FulfillmentAttempts_StoreId_OrderId_RetryIdempotencyKey` | `(StoreId, OrderId, RetryIdempotencyKey)` | `WHERE RetryIdempotencyKey IS NOT NULL` | Yes | Filtered UX | Retry idempotency (`CURRENT`) |
| `FulfillmentAttemptItems` | `AK_FulfillmentAttemptItems_StoreId_Id` | `(StoreId, Id)` | — | Yes | AK | Adjustment FK target (`CURRENT`) |
| `FulfillmentAttemptItems` | `UX_FulfillmentAttemptItems_Attempt_OrderItem` | `(StoreId, FulfillmentAttemptId, OrderItemId)` | — | Yes | UX | Unique line per attempt (`CURRENT`) |
| `CustomerReturns` | `AK_CustomerReturns_StoreId_Id` | `(StoreId, Id)` | — | Yes | AK | ReturnItem FK target (`CURRENT`) |
| `CustomerReturns` | `UX_CustomerReturns_StoreId_ReturnNumber` | `(StoreId, ReturnNumber)` | — | Yes | UX | Unique return number per Store (`CURRENT`) |
| `CustomerReturns` | `IX_CustomerReturns_StoreId_OrderId_CreatedAtUtc` | `(StoreId, OrderId, CreatedAtUtc)` | — | No | Explicit | Returns by order (`CURRENT`) |
| `CustomerReturns` | `UX_CustomerReturns_StoreId_OrderId_CreateIdempotencyKey` | `(StoreId, OrderId, CreateIdempotencyKey)` | `WHERE CreateIdempotencyKey IS NOT NULL` | Yes | Filtered UX | Return creation idempotency (`CURRENT`) |
| `CustomerReturnItems` | `IX_CustomerReturnItems_StoreId_OrderItemId` | `(StoreId, OrderItemId)` | — | No | Explicit | Returns per order item (`CURRENT`) |

---

## 15. Tenant & Store Query Isolation

- **Composite FKs ≠ Query Isolation:** Composite FKs prevent invalid *cross-tenant links on write*, but do **not** prevent an unauthorized `SELECT` omitting `WHERE StoreId = @StoreId`.
- **Current finding:** **`0` `HasQueryFilter` usages** in `src/`.
- **Required controls (Stage 2):** Resource-based authorization, explicit tenant predicates on all LINQ/raw SQL/`ExecuteUpdate`/`ExecuteDelete`/`GetDbConnection` paths, and 2-merchant multi-store isolation regression tests. SQL Server Row-Level Security (RLS) remains deferred to Stage 4 evaluation.

---

## 16. JSON & SQL Server 2022 vs. 2025 Compatibility

- **CI baseline is SQL Server 2022.** SQL Server 2025 (`17.x`, compatibility level `170`) is **not** a mandatory baseline without owner approval.
- **EF Core 10 JSON:** Supports mapping complex types to native `json` on SQL Server 2025 / Azure SQL (and `nvarchar(max)` on SQL Server 2022).
- **JSON indexing:** JSON is **not** unindexable — SQL Server 2022 supports persisted computed-column B-tree indexes via `JSON_VALUE`, while SQL Server 2025 adds native `CREATE JSON INDEX`. However, EF Core 10 does not yet provide fluent `HasIndex()` on nested complex-type JSON paths (deferred to EF Core 11). Therefore, **typed relational storage remains preferred for filterable/integrity-sensitive attributes**, with bounded JSON used for validation schemas/metadata.

---

## 17. Reclassified Current-Schema Differences

| Item | Current Source Definition | Classification | Risk / Validation Needed |
|---|---|---|---|
| `CustomerReturns.EligibleRefundAmount`, `CustomerReturnItems.UnitPrice`, `CashReconciliationSessions` (`CountedRemittedAmount`, `ExpectedAmount`, `VarianceAmount`), & `CodCollectionLedgerEntries` (`CollectedAmount`, `ExpectedAmount`) | `decimal(18,3)` vs `decimal(19,4)` on `Orders`/`OrderItems`/`Products` (`Currency.MaxSupportedMinorUnit = 4`) | **Confirmed monetary precision risk** *(expanded by `2026-12-28` `/documentation-audit`)* | Could truncate 4-decimal currencies; audit existing rows across all 4 tables before aligning to `decimal(19,4)`. |
| `CustomerReturns.CurrencyCode`, `CashReconciliationSessions.CurrencyCode`, & `CodCollectionLedgerEntries.CurrencyCode` | `nvarchar(8)` vs `char(3)` on `Orders`/`StoreSettings` | **Type/length divergence** *(expanded by `2026-12-28` `/documentation-audit`)* | Verify no non-ISO values exist; align to `char(3)` if appropriate. |
| `StockCountLines.Sku` | `nvarchar(80)` vs `nvarchar(64)` on `Products`/`ProductVariants`/`OrderItems` | **Wider snapshot field (not confirmed defect)** | Intentional headroom or historical drift — confirm before narrowing (do NOT truncate existing snapshots). |

---

## 18. Reference Research & Official Citations (`2026-12-28`)

- **EF Core 10 & .NET:** [What's New](https://learn.microsoft.com/en-us/ef/core/what-is-new/ef-core-10.0/whatsnew), [Keys & Alternate Keys](https://learn.microsoft.com/en-us/ef/core/modeling/keys?view=efcore-10.0), [Foreign & Principal Keys](https://learn.microsoft.com/en-us/ef/core/modeling/relationships/foreign-and-principal-keys?view=efcore-10.0), [Indexes](https://learn.microsoft.com/en-us/ef/core/modeling/indexes?view=efcore-10.0), [Transactions](https://learn.microsoft.com/en-us/ef/core/saving/transactions?view=efcore-10.0), [SQL Server Triggers & OUTPUT (`UseSqlOutputClause`)](https://learn.microsoft.com/en-us/ef/core/providers/sql-server/misc#savechanges-triggers-and-the-output-clause), [Concurrency](https://learn.microsoft.com/en-us/ef/core/saving/concurrency?view=efcore-10.0), [.NET `System.Decimal` Precision](https://learn.microsoft.com/en-us/dotnet/standard/floating-point#format-and-parse-values), [`Decimal.Round` & `MidpointRounding`](https://learn.microsoft.com/en-us/dotnet/api/system.decimal.round).
- **SQL Server:** [CREATE TABLE (CHECK limits)](https://learn.microsoft.com/en-us/sql/t-sql/statements/create-table-transact-sql), [Precision, scale, and length (Transact-SQL)](https://learn.microsoft.com/en-us/sql/t-sql/data-types/precision-scale-and-length-transact-sql?view=sql-server-ver17), [`sp_getapplock`](https://learn.microsoft.com/en-us/sql/relational-databases/system-stored-procedures/sp-getapplock-transact-sql?view=sql-server-ver17), [Foreign Key Relationships](https://learn.microsoft.com/en-us/sql/relational-databases/tables/create-foreign-key-relationships?view=sql-server-ver17), [Filtered Indexes](https://learn.microsoft.com/en-us/sql/relational-databases/indexes/create-filtered-indexes?view=sql-server-ver17), [DML Triggers (`inserted`/`deleted`)](https://learn.microsoft.com/en-us/sql/t-sql/statements/create-trigger-transact-sql), [`hierarchyid` Data Type](https://learn.microsoft.com/en-us/sql/t-sql/data-types/hierarchyid-data-type-method-reference), [JSON Data & Indexes](https://learn.microsoft.com/en-us/sql/t-sql/statements/create-json-index-transact-sql), [decimal and numeric](https://learn.microsoft.com/en-us/sql/t-sql/data-types/decimal-and-numeric-transact-sql?view=sql-server-ver17), [Transaction Locking](https://learn.microsoft.com/en-us/sql/relational-databases/sql-server-transaction-locking-and-row-versioning-guide?view=sql-server-ver17).
- **Commerce platforms & standards:** [commercetools Product Types](https://docs.commercetools.com/api/projects/productTypes), [commercetools Product Selections](https://docs.commercetools.com/api/projects/product-selections), [Shopify Standard Product Taxonomy](https://shopify.github.io/product-taxonomy/), [Shopify ProductVariant](https://shopify.dev/docs/api/admin-graphql/latest/objects/ProductVariant), [Adobe Commerce Attribute Sets](https://experienceleague.adobe.com/en/docs/commerce-admin/catalog/product-attributes/attributes-sets), [Saleor Product Overview](https://docs.saleor.io/docs/3.x/developer/products/overview), [Vendure Products & Facets](https://docs.vendure.io/guides/core-concepts/products/), [GS1 Global Product Classification](https://www.gs1.org/standards/gpc), [UN/CEFACT Recommendation 20](https://unece.org/trade/uncefact/cl-recommendations).

---

## 19. Final Architecture Decision Register

| ID | Decision / Fact | Status |
|---|---|---|
| DB-01 | Model C ownership, `StoreCatalog` exclusive Default (2 filtered UX), Option A `InventoryItems` | `ACCEPTED ADR` (`ADR-019` D1–D6; **D3 UNCHANGED**) |
| DB-02 | Current schema counts (`49` tables, `76` FKs, `45` composite, `64` checks, `2` triggers, `53` migrations) | `CURRENT IMPLEMENTATION FACT` |
| DB-03 | `CustomerReturns`, `CashReconciliationSessions`, & `CodCollectionLedgerEntries` `decimal(18,3)` & `nvarchar(8)` divergence | `CURRENT IMPLEMENTATION FACT` / Remediation `RECOMMENDATION` |
| DB-04 | `StockCountLines.Sku` `nvarchar(80)` wider snapshot field | `CURRENT IMPLEMENTATION FACT` (not confirmed defect) |
| DB-05 | `CatalogProductTypes` (`AK(CatalogId, Id)`) mandatory per `Product` incl. `General` fallback; optional copy-on-provision templates | `OWNER_APPROVED_BY_EXPLICIT_CONVERSATION` (`2026-12-28`) |
| DB-06 | Hybrid Typed Relational attributes + `AK(CatalogId, Id, Scope, DataType, IsMultiValued)` + `CatalogAttributeEnumValues` + relational multi-valued rows + bounded JSON | `OWNER_APPROVED_BY_EXPLICIT_CONVERSATION` (`2026-12-28`) |
| DB-07 | Separate `FacetConfigurations` (Store/Category override, explicit hide, allow-list source, `FacetKind`) + variant-aware same-offer filtering + `COUNT(DISTINCT StoreListingId)` | `OWNER_APPROVED_BY_EXPLICIT_CONVERSATION` (`2026-12-28`) |
| DB-08 | Provider-neutral, versioned `TaxonomySchemes` / `TaxonomyReleases` / `TaxonomyNodes` (`ParentNodeId` + `hierarchyid`) / `TaxonomyNodeTranslations` / `ProductClassifications` | `OWNER_APPROVED_BY_EXPLICIT_CONVERSATION` (`2026-12-28`) |
| DB-09 | Same-`MerchantAccount` non-default Catalog sharing; **Default Catalog exclusivity preserved (`ADR-019` D3 UNCHANGED)**; cross-account sharing rejected; MerchantAccount-level auth for canonical edits | `OWNER_APPROVED_BY_EXPLICIT_CONVERSATION` (`2026-12-28`) |
| DB-10 | Unified **`decimal(18,6)`** quantity precision *(replaces `decimal(18,3)`)*, separate **`decimal(19,4)`** money, `SalesUnit`/`InventoryUnit` (UN/CEFACT Rec 20), `ConversionFactor decimal(18,8)`, `OrderQuantityIncrement decimal(18,6)` | `OWNER_APPROVED_BY_EXPLICIT_CONVERSATION` (`2026-12-28`) |
| DB-11 | Dual SKU namespaces (`CatalogSkuRegistry` + `StoreSkuRegistry`), relational owner FKs, set-based triggers, no fallback on OrderItem SKU snapshot, separate GTIN/MPN | `OWNER_APPROVED_BY_EXPLICIT_CONVERSATION` (`2026-12-28`) |
| DB-12 | `F-02` (immutable `Product`/`ProductVariant` ownership trigger post-backfill), `F-03` (atomic Draft Store Default Catalog provisioning), `F-04` (immutable `OrderItems` snapshots + relational child tables + Combined A+B `RESTRICT` FKs + set-based triggers) | `OWNER-RESOLVED — DESIGN APPROVED; IMPLEMENTATION VALIDATION PENDING` (`2026-12-28`) |
| DB-13 | `SalesChannels`, `StockLocations`, `Regions/Markets`, `ProductGroups`, `ProductModifiers`, `Collections`, `StoreExperienceConfigurations`, full external taxonomy mapping engine | `DEFERRED` |
| DB-14 | Pure JSON for filterable/integrity-sensitive facts; per-vertical DB schemas; generic rule engine; multiple Default Catalog owners for one Catalog | `REJECTED` |

---

## 20. Open / Intentionally Unresolved Contracts & Next Steps

- **Stage 3B discovery required (`OPEN — DISCOVERY REQUIRED`):** `ProductOptions`, `ProductOptionValues`, `ProductVariantOptionValues`, `ProductImages → MediaAssets`, and `CustomerReturnItems.RestockedVariantId`.
- **Remaining open technical / proposed physical contracts (requiring separate Owner approval before implementation):** `StoreAttributeEnumValues` (`DB-06-A`), taxonomy published-release trigger vs. permission model (`DB-08-A`), `OrderItem` snapshot-sealed finalization marker (`F-04-A`), decimal conversion rounding policy (`DB-10-A`), Offer-level UoM conversion override (`DB-10-B`), `Manufacturer` identity (string vs. entity) & `MPN` scope, external taxonomy provider integration contracts, and workload-measured index validation against SQL Server 2022 execution plans.
- **Implementation & migration validation pending (`DB-05`–`DB-12`):** Design approval does **NOT** mark Stage 3A/3B complete or verify any DB trigger, constraint, index, or migration.
- **Unverified:** Live SQL Server schema parity & `AspNetUsers` duplicate-email collision count.
- **Governance (unchanged):** **`ADR-019` D3 UNCHANGED**, **`M0-OP4 = CLOSED`**, **`M0 = HOLD`**, **`M1 = BLOCKED`**, **`PRODUCTION_READINESS = BLOCKED`**. No migrations, DDL, or implementation are authorized.

---

## 21. Corrective Deep Integrity, Cardinality, Lifecycle, Precision & Performance Review (`2026-12-28`)

> **Governance note:** All findings below tighten the **physical design** without modifying or reopening owner-approved decisions `DB-05`–`DB-12` or accepted `ADR-018`/`ADR-019`. Items marked **`PROPOSED — OWNER APPROVAL REQUIRED`** represent new lower-level physical contracts surfaced during this audit and are **not** yet approved or implemented.

### 21.1 `DB-06-A` — Multi-Valued Attribute Cardinality & Store Enumerations

- **Root cause:** Prior `UX_SLAV_Store_Listing_Def(StoreId, StoreListingId, StoreAttributeDefinitionId)` blocked multi-valued rows, and `IsMultiValued` was enforced only by application convention.
- **Corrected relational design (SQL Server-enforced without cross-table `CHECK`):**
  - `CatalogAttributeDefinitions` exposes `AK(CatalogId, Id, Scope, DataType, IsMultiValued)`; `StoreAttributeDefinitions` exposes `AK(StoreId, Id, DataType, IsMultiValued)`.
  - `ProductAttributeValues`, `VariantAttributeValues`, and `StoreListingAttributeValues` carry `IsMultiValued bit NOT NULL` (plus `DataType` / `Scope` as applicable) and reference those exact composite AKs — making cardinality mismatch structurally impossible.
  - **Single-valued filtered UX (`WHERE IsMultiValued = 0`):** one row per `(owner, attributeDefinition)`.
  - **Multi-valued per-type filtered UX (`WHERE IsMultiValued = 1` AND `<typedCol> IS NOT NULL`):** one distinct value per `(owner, attributeDefinition, <typedCol>)` across: `Enum` (`EnumValueCode`), `Text` (`NormalizedText`), `Decimal` (`DecimalValue`), `Int` (`IntValue`), `Bool` (`BoolValue`), and `Date` (`DateValue`).
  - **Generic measured-attribute precision (`ProductAttributeValues.DecimalValue decimal(19,6)`):** intentionally distinct from approved **`decimal(18,6)`** commercial quantity precision (`DB-10`) because physical measurements (e.g., voltage, wattage, weight, dimensions) can require an extra integer digit independently of sellable quantity.
  - **Store attribute enumerations (`PROPOSED — OWNER APPROVAL REQUIRED`):** Do **not** reuse `CatalogAttributeEnumValues` across ownership boundaries. Option A (safe default until Owner approval): restrict `StoreAttributeDefinitions.DataType` to `1..5` (defer `Enum = 6` for Store-only attributes). Option B (if approved later): add `StoreAttributeEnumValues` (`AK(StoreId, StoreAttributeDefinitionId, Code)`) and a corresponding composite FK on `StoreListingAttributeValues`.
  - **Redundant key removed:** `CatalogAttributeEnumValues` keeps `AK(CatalogId, AttributeDefinitionId, Code)` only (duplicate `UX` removed).

### 21.2 `DB-08-A` — Taxonomy Release, Tree & Immutability Integrity

- **Scheme/Release consistency:** `TaxonomyNodes(SchemeId, ReleaseId) → TaxonomyReleases(SchemeId, Id)` proves the node's `SchemeId` owns its `ReleaseId`. Self-FK `(SchemeId, ReleaseId, ParentNodeId) → TaxonomyNodes(SchemeId, ReleaseId, Id)` keeps parent and child in the exact same Scheme and Release.
- **`hierarchyid` tree invariant (NOT guaranteed by the data type alone):**
  - Root nodes: `ParentNodeId IS NULL`, `Path = hierarchyid::GetRoot()`, `Depth = 0` (single root per Release, or explicit virtual root convention).
  - Child nodes: `Child.Path.GetAncestor(1) = Parent.Path` and `Depth = Path.GetLevel()`.
  - Subtree reparenting must atomically rewrite all descendant `Path` and `Depth` values. Maximum supported depth must be enforced in Domain/publication validation.
- **Published Release immutability (`PROPOSED PHYSICAL CONTRACT — Stage 3A/3B brief`):**
  - Set-based SQL Server triggers (plus restricted write permissions in production) protect `TaxonomyReleases`, `TaxonomyNodes`, and `TaxonomyNodeTranslations`: once a Release leaves `Draft (1)`:
    - Reject `INSERT`/`UPDATE`/`DELETE` on `TaxonomyNodes` and `TaxonomyNodeTranslations` belonging to that Release.
    - Reject `Published (2) → Draft (1)` or `Deprecated (3) → Draft/Published` transitions.
    - Permit `Published (2) → Deprecated (3)` **without** mutating any `ProductClassifications` rows.
- **Atomic publication transaction contract:** (1) verify Release is `Draft`; (2) validate hierarchy & `GetAncestor(1)` / `Depth` parity; (3) validate parent-child same-Scheme/Release integrity; (4) validate unique node codes & `Path`; (5) validate required translations; (6) transition `Status = 2 (Published)` and set `PublishedAtUtc`/`PublishedByUserId`; (7) subsequent mutations fail closed.

### 21.3 `DB-12 / F-04-A` — Snapshot Finalization & Late Child `INSERT` Protection

- **Verified gap:** Blocking `UPDATE` and `DELETE` on `OrderItems`, `OrderItemSelectedOptions`, and `OrderItemDiscountAllocations` does **NOT** prevent a late `INSERT` of a new child snapshot row after order creation.
- **Current source fact (`Order.cs`):** `Order.Create(...)` builds `Order.Items` synchronously in `OrderStatus = Pending` and requires `store.IsPubliclyAccessible`. `Pending` status alone does **not** prove child snapshot assembly is finished if child rows are persisted separately.
- **Candidate enforcement mechanisms (`PROPOSED IMPLEMENTATION CONTRACT — OWNER APPROVAL REQUIRED`):**
  1. **Explicit snapshot-sealed marker** (`IsSnapshotSealed bit` / `SnapshotSealedAtUtc`): strongest DB-checkable boundary; triggers reject child `INSERT` once parent `OrderItem.IsSnapshotSealed = 1`. Requires Owner approval for adding a new column.
  2. **Controlled DB write path** (stored procedure / restricted DML role): no direct `INSERT` grants for app login post-creation; higher operational friction with EF Core `SaveChanges`.
  3. **Atomic creation transaction + finalization boundary** (combined with Option 1): assemble `Order`, `OrderItems`, `OrderItemSelectedOptions`, and `OrderItemDiscountAllocations` in one transaction, then flip sealed state before commit.
- **Trigger behavior (design example — NOT executable DDL):** Set-based, multi-row safe; compare `inserted` vs. `deleted` so harmless no-op updates succeed; reject snapshot-column `UPDATE` and all `DELETE`s; reject late child `INSERT`s post-finalization; permit **only** valid `InventoryReservationStatus` transitions on `OrderItems`.

### 21.4 `DB-10-A` — Decimal Conversion & Rounding Policy

- **Verified SQL Server arithmetic (`Microsoft Learn`):** Multiplying `decimal(18,6) × decimal(18,8)` produces exact result type **`decimal(37,14)`** (`p = 18 + 18 + 1 = 37 <= 38`, `s = 6 + 8 = 14`).
- **Default truncation/rounding risk:** Converting `decimal(37,14)` back to `decimal(18,6)` in SQL Server **rounds silently by default** (no error on scale loss; overflow raises error `8115` when `ARITHABORT`/`ANSI_WARNINGS` is `ON`).
- **Policy options (`PROPOSED — OWNER APPROVAL REQUIRED`):**
  - **Option A — Exact representability:** Reject conversions whose product has non-zero digits beyond scale `6`. Zero drift; may block fractional ratios (e.g., `1/3`).
  - **Option B — Explicit deterministic quantization:** Round at a single domain boundary with an explicitly approved mode (avoid universal blind `MidpointRounding.AwayFromZero` across positive/negative adjustments to prevent directional bias).
  - **Option C — Higher-precision intermediate + controlled posting:** Carry exact `decimal(37,14)` (or domain `decimal`) during calculation and quantize only at inventory posting with explicit reconciliation residuals.
- Must define behavior for: positive quantities, negative adjustments, midpoint values, repeated sale/reversal cycles, conversion-factor edits, returns using historical factors, and C# vs. SQL Server parity.

### 21.5 `DB-10-B` — Variant-Specific Commercial Unit Conversion

- **Problem:** A single `StoreListing`-level `ConversionFactor` cannot represent distinct packaging variants under one Listing (e.g., single `PCE` vs. 6-pack vs. 12-pack, or `500 GRM` vs. `1 KGM`).
- **Proposed design (`PROPOSED — OWNER APPROVAL REQUIRED`):** Keep Listing-level `SalesUnitCode`, `InventoryUnitCode`, `ConversionFactor decimal(18,8)`, and `OrderQuantityIncrement decimal(18,6)` as the default; allow **nullable Offer-level override** columns on `StoreVariantOffers` (all-or-nothing paired nullability `CHECK`) only when an offer genuinely differs in sales packaging. At checkout, copy the effective resolved conversion context onto `OrderItems`. Keep physical `NetContent` strictly separate.

### 21.6 `DB-07-A` — `FacetConfigurations` Uniqueness & Override Semantics

- **SQL Server NULL-semantics rule:** Separate **filtered unique indexes** are required per source type × scope because SQL Server treats multiple `NULL`s as equal inside a standard `UNIQUE` index:
  1. `UX_FC_Store_CatalogAttr` (`StoreId, CatalogId, AttributeDefinitionId`) `WHERE CategoryId IS NULL AND CatalogId IS NOT NULL`
  2. `UX_FC_Cat_CatalogAttr` (`StoreId, CategoryId, CatalogId, AttributeDefinitionId`) `WHERE CategoryId IS NOT NULL AND CatalogId IS NOT NULL`
  3. `UX_FC_Store_StoreAttr` (`StoreId, StoreAttributeDefinitionId`) `WHERE CategoryId IS NULL AND StoreAttributeDefinitionId IS NOT NULL`
  4. `UX_FC_Cat_StoreAttr` (`StoreId, CategoryId, StoreAttributeDefinitionId`) `WHERE CategoryId IS NOT NULL AND StoreAttributeDefinitionId IS NOT NULL`
  5. `UX_FC_Store_BuiltIn` (`StoreId, BuiltInKey`) `WHERE CategoryId IS NULL AND BuiltInKey IS NOT NULL`
  6. `UX_FC_Cat_BuiltIn` (`StoreId, CategoryId, BuiltInKey`) `WHERE CategoryId IS NOT NULL AND BuiltInKey IS NOT NULL`
- **Constraint dependency:** The correctness of these 6 filtered unique indexes depends on **`CK_ExactlyOneSource`** and **`CK_CatalogAttrPair`** being active (guaranteeing no row populates two sources simultaneously or provides a partial Catalog-attribute pair).
- **Deterministic override precedence:** `Category-specific > Store-wide default`. An explicit hidden Category override (`IsVisible = 0`) **never** falls back to a visible Store-wide default. Inactive attribute definitions, detached Catalogs, and archived Categories are excluded from active facet projection.

### 21.7 Trigger Density & EF Core 10 `UseSqlOutputClause(false)` Review

| Table | Trigger Responsibilities | Consolidation Guidance |
|---|---|---|
| `Products` | `CatalogSkuRegistry` maintenance + `F-02` ownership immutability | Evaluate single set-based `AFTER INSERT, UPDATE, DELETE` trigger post-backfill (distinct logical blocks, no cursor/recursion) |
| `ProductVariants` | `CatalogSkuRegistry` maintenance + `F-02` ownership immutability | Same pattern as `Products` |
| `StoreListings` | `StoreSkuRegistry` maintenance | Single set-based trigger |
| `StoreVariantOffers` | `StoreSkuRegistry` maintenance | Single set-based trigger |
| `OrderItems` | `F-04` snapshot immutability + `DELETE` block (+ reservation-status guard) | Single set-based trigger |
| `OrderItemSelectedOptions` | `F-04` child snapshot immutability + late `INSERT` block | Single set-based trigger |
| `OrderItemDiscountAllocations` | `F-04` child snapshot immutability + late `INSERT` block | Single set-based trigger |
| `TaxonomyReleases` / `TaxonomyNodes` / `TaxonomyNodeTranslations` | `DB-08-A` published-release immutability | Proposed per-table set-based triggers (validate vs. restricted write permissions) |

- **Verified EF Core 10 behavior (`Microsoft Learn`):** `UseSqlOutputClause(false)` disables the EF Core 7+ `OUTPUT`/`MERGE` DML strategy on that specific table and reverts to the EF Core 6.0-style batched technique (temp tables/explicit batching). **Batching is NOT completely disabled**, though throughput is lower than `OUTPUT`/`MERGE`. Apply per trigger-enabled table only — never globally.
- **Reproducible benchmark plan (no fabricated numbers):** Measure elapsed time, SQL command count, logical reads, CPU, transaction duration, lock waits, deadlocks, rows/sec, and generated SQL across: (1) single Product create/update; (2) Variant multi-row insert; (3) StoreListing bulk import; (4) Offer bulk import; (5) SKU collision; (6) multi-row ownership mutation rejection; (7) multi-item Order creation; (8) Order child snapshot insert; (9) multi-row snapshot update rejection; (10) `InventoryReservationStatus` transitions.

### 21.8 Dynamic Facet Scalability & Evolution Path

- **Initial architecture remains relational-first** (no external search engine in current scope).
- **Measured triggers (no arbitrary product-count threshold):** Track P50/P95/P99 latency, listing/variant/attribute cardinality, distinct facet count, concurrent requests, logical reads, CPU, spill warnings, actual vs. estimated rows, `COUNT(DISTINCT StoreListingId)` cost, and same-Offer `EXISTS` cost.
- **Evolution path:** (1) Optimized relational queries & workload-driven indexes → (2) Purpose-built SQL Read Model / indexed projection → (3) External Search Engine (only when justified by measured latency, indexing requirements, and operational cost).

### 21.9 Consolidated Future Stage 3B Acceptance Matrix

*All rows below are **future acceptance requirements** — none have been executed or passed.*

| Area | Required Validation |
|---|---|
| `DB-06-A` Cardinality | Single-valued definition rejects second value; multi-valued permits multiple distinct rows; value row cannot contradict definition `IsMultiValued` |
| `DB-06-A` Uniqueness | Duplicate multi-values follow per-type filtered unique indexes |
| `DB-06-A` Store / Enum | Store attributes stay Store-scoped; Enum value belongs to exact attribute definition |
| `DB-08-A` Scheme / Tree | Node cannot reference another Scheme's Release; parent belongs to same Scheme & Release; `ParentNodeId` matches `hierarchyid` `Path` & `Depth`; root rules enforced |
| `DB-08-A` Publication | Draft editable; Published Release rejects `UPDATE`/`DELETE` and late `INSERT` on Nodes/Translations; `Published → Draft` blocked |
| `F-04-A` Lifecycle | Snapshot assembly atomic; late child `INSERT` after finalization rejected; snapshot `UPDATE`/`DELETE` rejected; valid `InventoryReservationStatus` transitions succeed |
| `DB-10-A` Precision | C# and SQL conversion parity; positive/negative midpoint behavior; zero cumulative drift under supported operations |
| `DB-10-B` Variant | Offer-level packaging conversion works correctly without conflating `NetContent` |
| `DB-07-A` Facets | Duplicate Store-wide and Category overrides rejected; hidden Category override (`IsVisible = 0`) stays hidden; variant predicates match same eligible Offer |
| Triggers / EF Core | Multi-row DML safe; `UseSqlOutputClause(false)` generated SQL verified; trigger overhead & facet execution plans benchmarked |

---

## 22. Final Physical Database Design Corrective Closure (`2026-12-28`)

> **Governance note:** All contracts in §22 tighten physical design precision without altering `DB-05`–`DB-12`, `ADR-018`, or `ADR-019` D3. Items marked **`PROPOSED — PENDING OWNER APPROVAL`** require separate Owner sign-off before any implementation. **No DDL, migrations, or code changes are authorized.**

### 22.1 Workstream A (`DB-08-A`) — Taxonomy Publication Concurrency & Tree Integrity

- **Serialization protocol (recommended: parent `TaxonomyReleases` lock `WITH (UPDLOCK, HOLDLOCK)` + set-based DML immutability triggers — `PROPOSED — PENDING OWNER APPROVAL`):**
  - *Why not validation-then-update alone:* Under `READ COMMITTED` / `RCSI`, a concurrent `INSERT` into `TaxonomyNodes` or `TaxonomyNodeTranslations` can commit between hierarchy validation and `Status = 2 (Published)`, smuggling unvalidated rows into a published release.
  - *Mandatory common lock protocol:* **Every** write touching a release (publication, `Node` `INSERT`/`UPDATE`/`DELETE`, `Translation` `INSERT`/`UPDATE`/`DELETE`, subtree reparent) **must** first lock the parent `TaxonomyReleases` row inside its transaction:
    ```sql
    -- Design example (NOT executable DDL)
    SELECT Id, Status FROM dbo.TaxonomyReleases WITH (UPDLOCK, HOLDLOCK)
    WHERE Id = @ReleaseId;
    ```
  - *Lock order:* Always `TaxonomyReleases` → `TaxonomyNodes` (ascending `Path` / `Id`) → `TaxonomyNodeTranslations` to minimize deadlock risk.
  - *Defense against direct SQL / `ExecuteUpdate` / `ExecuteDelete` / bulk DML:* Set-based `AFTER INSERT, UPDATE, DELETE` triggers check the parent `TaxonomyReleases.Status` (acquiring compatible shared/update protection within the statement transaction) and reject mutations when `Status <> 1 (Draft)`, even in multi-row statements mixing Draft and Published rows.
  - *Alternative evaluated:* Transaction-owned `sys.sp_getapplock` (`RetailFlow:TaxonomyRelease:{releaseId:N}`) serializes app-layer calls without row-lock escalation, **but cannot block direct SQL DML** unless combined with triggers or restricted permissions.
- **Release status transitions:**
  - `Draft (1) → Published (2)`: **Allowed** only after serialized validation + atomic metadata commit (`PublishedAtUtc`, `PublishedByUserId`).
  - `Published (2) → Deprecated (3)`: **Allowed** (retirement only; **never** mutates `ProductClassifications`).
  - `Published (2) → Draft (1)`, `Deprecated (3) → Draft (1)`, `Deprecated (3) → Published (2)`: **Rejected**.
  - `Deprecated (3) → Deprecated (3)`: No-op if values unchanged.
- **Post-publish immutable Release columns:** `SchemeId`, `VersionCode`, `SourceUri`, `SourceChecksum`, `ImportedAtUtc`, `PublishedAtUtc`, `PublishedByUserId`. Only `Status` (`2 → 3`) may change after publication.
- **Root physical convention (unambiguous single rule):** **Single virtual root node per Release** is recommended (`ParentNodeId IS NULL`, `Path = hierarchyid::GetRoot()` (`/`), `Depth = 0`, `Code = '__ROOT__'`). All top-level domain categories are children at `Depth = 1` (`/1/`, `/2/`, ...). This guarantees `UX(ReleaseId, Path)` has no colliding roots and simplifies subtree queries.
- **Parent / Path / Depth enforcement:** Relational FKs cannot prove `Child.Path.GetAncestor(1) = Parent.Path`, and same-row `CHECK` constraints cannot inspect parent rows. Enforcement boundary: **Domain/Application publication validator + serialized parent lock** (plus optional set-based trigger for direct SQL protection).
- **Subtree operations & `IsLeaf`:** Moving a subtree rewrites `Path` and `Depth` for all descendants atomically while holding the parent `TaxonomyReleases` lock and enforcing max depth. **`IsLeaf` trade-off:** Persisting `IsLeaf` risks stale flags after child inserts/deletes unless maintained in the same serialized transaction; computing it dynamically via `NOT EXISTS (child)` avoids drift at higher read cost (benchmark before fixing as persisted vs. derived).
- **Future acceptance tests (12):** Publication racing with Node `INSERT`, Node `UPDATE`, Translation `INSERT`, and subtree reparent; direct SQL mutation against Published Release; multi-row DML mixing Draft + Published; `Published → Deprecated`; `Deprecated → Published` rejection; failed publication rollback; duplicate publication attempt; root/path/depth consistency; deadlock retry behavior.

### 22.2 Workstream B (`DB-07-A`) — `FacetKind` × Source `DataType` Compatibility & Operators

| Source `DataType` | Permitted `FacetKind` | Allowed `Operator` Values | Multi-Valued? | Scope / Offer Matching | Default Count |
|---|---|---|---|---|---|
| `Enum (6)` *(Catalog only; Store Option A defers)* | `Terms (1)` | `IN` (OR within facet, AND across) | Yes (individual rows) | Product or Variant (`EXISTS` same eligible active Offer) | `COUNT(DISTINCT StoreListingId)` |
| `Text (1)` | `Terms (1)` | `IN` | Yes (via `NormalizedText`) | Product, Variant, or Listing | `COUNT(DISTINCT StoreListingId)` |
| `Decimal (2)` | `Range (2)` | `BETWEEN`, `GTE`, `LTE` | No (typical) / Yes | Product, Variant, or Listing | `COUNT(DISTINCT StoreListingId)` |
| `Int (3)` | `Range (2)` or `Terms (1)` | `BETWEEN`/`GTE`/`LTE` or `IN` | Yes / No | Product, Variant, or Listing | `COUNT(DISTINCT StoreListingId)` |
| `Bool (4)` | `Boolean (3)` | `EQ` | No | Product, Variant, or Listing | `COUNT(DISTINCT StoreListingId)` |
| `Date (5)` | `Range (2)` | `BETWEEN`, `GTE`, `LTE` | No | Product, Variant, or Listing | `COUNT(DISTINCT StoreListingId)` |
| **Built-in allow-list (`BuiltInKey`)** | `price` → `Range (2)`; `brand` → `Terms (1)`; `category` → `Terms (1)`; `in_stock` → `Boolean (3)`; `on_sale` → `Boolean (3)` | Per `FacetKind` above | Explicit per built-in | StoreListing / effective Offer | `COUNT(DISTINCT StoreListingId)` |

- **Physical enforcement boundary:** `CHECK` constraints enforce `CK_FacetKind IN (1,2,3)`, `CK_Operator` allow-list compatible with `FacetKind`, `CK_ExactlyOneSource`, `CK_CatalogAttrPair`, and `CK_BuiltInKey` allow-list. **Cross-table `DataType` ↔ `FacetKind` compatibility** is enforced at write time by the Domain/Application configuration service (and optionally via a carried `SourceDataType` column + composite FK if direct-SQL enforcement is later required).
- **Display setting applicability:** `MaxValues` applies to **`Terms` facets only**; `IsVisible`, `DisplayOrder`, and `CollapsedByDefault` apply to **all** facet kinds.
- **Lifecycle rules:** Write-time validation verifies Catalog is attached to Store and definition is active; runtime projection excludes inactive definitions, detached Catalogs, and archived Categories.
- **Overrides:** Preserve all 6 `UX_FC_*` filtered unique indexes (§14 & §21.6); `Category-specific > Store-wide default`; explicit `IsVisible = 0` suppresses inherited Store-wide facets and never falls back.

### 22.3 Workstream C (`DB-10-A`) — Mathematical SQL Server vs. `.NET System.Decimal` Range Analysis

Verified against official Microsoft documentation (`Precision, scale, and length` & `.NET System.Decimal`):
- **Max `decimal(18,6)` quantity:** `999,999,999,999.999999` (`12` int + `6` frac = `18` digits; $< 10^{12}$).
- **Max `decimal(18,8)` conversion factor:** `9,999,999,999.99999999` (`10` int + `8` frac = `18` digits; $< 10^{10}$).
- **Max mathematical product:** $< 10^{22}$ (`22` int + `14` frac = `36` significant digits). SQL Server returns exact type **`decimal(37,14)`** (`p = 18+18+1 = 37 <= 38`, `s = 6+8 = 14`).
- **`.NET System.Decimal` limits:** **`28–29` significant digits**, range `±7.9228162514264337593543950335 × 10²⁸`.
  - **Magnitude:** $10^{22} < 7.92 \times 10^{28}$ → `.NET decimal` will **not** overflow on magnitude for any `decimal(18,6) × decimal(18,8)` product.
  - **Precision gap:** A product with `> 28–29` significant digits **loses trailing fractional digits silently** in `.NET decimal` (whereas SQL Server `decimal(37,14)` holds all `36`).
  - **Posted result guarantee:** Every valid posted **`decimal(18,6)`** inventory result has at most **`18` significant digits** (`≤ 10¹² − 10⁻⁶`), so it is **100% exactly representable in `.NET System.Decimal`**.
- **Rounding default mismatch:** `System.Decimal.Round(d, 6)` defaults to **`MidpointRounding.ToEven`** (banker's rounding), whereas SQL Server default conversion from `decimal(37,14)` to `decimal(18,6)` rounds **half away from zero**. Explicit rounding mode is therefore mandatory for C# / SQL parity.
- **Policy status (`PROPOSED — PENDING OWNER APPROVAL`):**
  - *Option A (Exact Representability):* Reject non-zero digits beyond scale `6`. Guarantees zero drift but rejects non-terminating/fine ratios.
  - *Option B (Explicit Deterministic Quantization — recommended candidate):* Quantize once at domain boundary with an explicitly named mode (evaluate `ToEven` vs. `AwayFromZero` for positive/negative adjustments) — **never** rely on `Decimal.Round` defaults.
  - *Option C (Higher-Precision Intermediate):* Compute in SQL Server `decimal(37,14)` and quantize on posting. Higher complexity; preserves full intermediate digits when inputs exceed 28 significant digits.
- **Cumulative drift note:** Under any quantized policy (Options B/C), **zero cumulative drift across repeated sale/reversal cycles cannot be guaranteed** unless residuals are tracked or reversals replay the exact stored historical `ConvertedInventoryQuantity`.

### 22.4 Workstream D (`DB-10-B`) — Four-Column Offer-Level Packaging Override Contract

- **Exact 4-column all-or-nothing tuple `CHECK` (design example — NOT executable DDL):**
  - On `StoreVariantOffers`, if approved, the four nullable columns (`SalesUnitCode`, `InventoryUnitCode`, `ConversionFactor decimal(18,8)`, `OrderQuantityIncrement decimal(18,6)`) must be **either ALL `NULL` (inherit Listing default) OR ALL `NOT NULL` (complete valid override)** — NOT a 2-column paired-nullability check:
    ```sql
    -- Design example (NOT executable DDL)
    CONSTRAINT CK_SVO_ConversionOverride_AllOrNone CHECK (
        (SalesUnitCode IS NULL AND InventoryUnitCode IS NULL AND ConversionFactor IS NULL AND OrderQuantityIncrement IS NULL)
        OR (SalesUnitCode IS NOT NULL AND InventoryUnitCode IS NOT NULL AND ConversionFactor > 0 AND OrderQuantityIncrement > 0)
    )
    ```
- **Inventory semantics:** Inventory continues to be owned per `(StoreId, StoreListingId, StoreVariantOfferId?)` in `InventoryUnitCode`. For a 6-pack Offer stocked in base pieces (`PCE`), `ConversionFactor = 6` decrements `6` inventory units per `1` purchased offer unit.
- **Deterministic resolution:** `EffectiveConversionContext = OfferOverride ?? ListingDefault`. Reconciled with `F-04`: Section 7 now captures the **effective resolved context at checkout**, never blindly reading mutable Listing defaults. Existing historical Orders are never recalculated. **`DB-10-B` remains `PROPOSED — PENDING OWNER APPROVAL`.**

### 22.5 Workstream E (`DB-12 / F-04-A`) — Verified `CheckoutService` Flow & Snapshot Finalization

- **Verified actual source flow (`Order.cs` & `CheckoutService.cs`):**
  1. `Order.Create(...)` constructs `Order` and `OrderItems` synchronously in memory **before** the DB transaction (`OrderStatus = Pending`; requires `store.IsPubliclyAccessible`).
  2. `BeginTransactionAsync(IsolationLevel.ReadCommitted)` starts.
  3. `InventoryCountLockGuard.AcquireLocksAndEnsureNoActiveCountLockAsync(...)`.
  4. `cart.Touch(...)` + `SaveChangesAsync` #1 (acquires `Cart` U/X lock, advances `RowVersion`).
  5. `_dbContext.Orders.Add(order)` + `EnqueueOrderPlaced(...)` + `_dbContext.CartItems.RemoveRange(cart.Items)` + `SaveChangesAsync` #2.
  6. Fenced `CheckoutRequests.ExecuteUpdateAsync(...)` (`Status = Completed`, `OrderId = order.Id`).
  7. `CommitAsync` if `fencedRows == 1`, else `RollbackAsync`.
- **Recommended mechanism (`PROPOSED — PENDING OWNER APPROVAL`):** **Option A — Order-level seal marker** (`Orders.SnapshotSealedAtUtc datetimeoffset(3) NULL`) is simpler and cleaner than per-item flags (`Option B`) or stored-procedure-only writes (`Option C`) because the entire `Order` aggregate is created atomically in one transaction.
- **Required unsealed → sealed persistence order (compatible with child `INSERT` triggers):**
  1. Insert `Order` **unsealed** (`SnapshotSealedAtUtc = NULL`) + `OrderItems` + `OrderItemSelectedOptions` + `OrderItemDiscountAllocations` inside the transaction.
  2. Validate snapshot completeness.
  3. Acquire `UPDLOCK, HOLDLOCK` on the owning `Orders` row (preventing race with any concurrent child `INSERT`) and set `SnapshotSealedAtUtc = SYSUTCDATETIME()`.
  4. Run fenced `CheckoutRequests.ExecuteUpdateAsync(...)` and `CommitAsync`.
- **Trigger semantics (set-based, multi-row safe, no execution-order dependency):**
  - `Orders`: reject `UPDATE` clearing/changing `SnapshotSealedAtUtc` once `NOT NULL` (unsealing permanently prohibited); allow harmless no-op updates.
  - `OrderItems`: reject late `INSERT` if parent `Orders.SnapshotSealedAtUtc IS NOT NULL`; reject snapshot-column `UPDATE` and `DELETE`; permit valid `InventoryReservationStatus` transitions.
  - `OrderItemSelectedOptions` & `OrderItemDiscountAllocations`: reject `INSERT` if owning `Orders.SnapshotSealedAtUtc IS NOT NULL`; reject all `UPDATE` and `DELETE`.

### 22.6 Workstream F (`DB-06-A`) — Typed Values, `NormalizedText` & Enum Integrity

- **Exact `CK_OneTypedValueMatchesDataType`:** Each `DataType` (`1=Text, 2=Decimal, 3=Int, 4=Bool, 5=Date, 6=Enum`) must populate **only** its corresponding value column (plus `NormalizedText` for `Text`), with all other typed columns `NULL`.
- **`NormalizedText` integrity:** For `DataType = 1 (Text)`, `NormalizedText` must be `NOT NULL` (same-row `CHECK` verifies `TextValue IS NOT NULL AND NormalizedText IS NOT NULL`). Normalization rules (trim, case folding, whitespace collapsing, Unicode NFC/collation) must match between .NET and SQL Server; consider a persisted computed column if SQL-native normalization covers the approved rule set.
- **Enum integrity:** `CatalogAttributeEnumValues` belongs to the exact same `CatalogId` and `AttributeDefinitionId` (verify `DataType = 6` at write time / via composite AK including `DataType` if direct-SQL enforcement is desired); retired enum values remain valid for existing historical rows while blocked for new assignments. Store-owned attributes remain locked to **`DataType BETWEEN 1 AND 5`** (Option A) until `StoreAttributeEnumValues` is Owner-approved.
- **Multi-valued index write overhead:** The `18` per-type filtered unique indexes (`6 × 3 tables`, §14) enforce strict distinctness per type; benchmark write amplification during bulk catalog imports before finalizing physical deployment.

### 22.7 Workstream G — EF Core 10, Trigger Consolidation & Enhanced Benchmark Plan

- **Verified EF Core 10 behavior (`Microsoft Learn`):** `UseSqlOutputClause(false)` disables the EF Core 7+ `OUTPUT`/`MERGE` modification strategy **on that configured table only** and falls back to the EF Core 6.0-style batched strategy (temp table / explicit batching). **Batching is not completely disabled**, though roundtrip/statement shape differs and throughput is typically lower than `OUTPUT`/`MERGE`.
- **Trigger consolidation:** Consolidate same-table responsibilities (e.g., `Products`: SKU registry + `F-02` immutability) into one set-based `AFTER INSERT, UPDATE, DELETE` trigger with explicit internal logical ordering (no reliance on SQL Server trigger execution order, no cursors, no recursion, atomic rollback on error, no-op safe).
- **Enhanced benchmark plan parameters (future acceptance — zero fabricated numbers):** SQL Server 2022 CI container + EF Core `10.0.16`; small/medium/large datasets; single-row vs. 100/1,000-row batch imports; cold & warm cache; concurrent checkout/import load. Capture: command count, generated SQL, roundtrips, CPU, logical reads, duration (`P50/P95/P99`), lock waits, deadlocks, rows/sec, and consolidated vs. separate trigger overhead.
