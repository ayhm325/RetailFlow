# RetailFlow — Model C Physical Database Architecture Design (Draft)

> **Status:** **`DRAFT — FOR INDEPENDENT ENGINEERING REVIEW — NOT OWNER APPROVED — NO IMPLEMENTATION AUTHORIZED`**
> **Date:** `2026-12-28` *(Phase 2.0.4 Final Index and Baseline Consistency)*
> **Reference Verification Date:** `2026-12-28`
> **Governance Status (unchanged):** `ADR-018 = ACCEPTED (2026-12-27)` | `ADR-019 = ACCEPTED (2026-12-24)` | `M0-OP4 = CLOSED` | `M0 = HOLD` | `M1 = BLOCKED` | `PRODUCTION_READINESS = BLOCKED`
> **Open Findings (unchanged):** `F-02 = OPEN`, `F-03 = OPEN`, `F-04 = OPEN`
> **Important:** This is a **design specification**, NOT executable DDL, NOT an EF Core migration, and NOT authorization to modify source code or any database. Live database schema state remains **Unverified**.

---

## 1. Executive Summary

This corrected Phase 2.0.1 draft translates RetailFlow's accepted **Model C** architecture ([ADR-018](../02-architecture/adr/ADR-018-Multi-Vertical-Commerce-Core-and-Catalog.md) + [ADR-019](../02-architecture/adr/ADR-019-ADR-018-Model-C-Amendment.md)) and Phase 1.4/1.4.3 target specifications ([ADR-018-Target-Domain-Model.md](../00-governance/ADR-018-Target-Domain-Model.md)) into a complete, integrity-hardened **Physical Database Architecture Design** for SQL Server and EF Core `10.0.16`.

Phase 2.0.1 corrections over Phase 2.0:
- Restores **all 6 accepted `StoreCatalog` invariants** and both filtered unique indexes (`(StoreId) WHERE IsDefault = 1` and `(MerchantAccountId, CatalogId) WHERE IsDefault = 1`), plus required validation/concurrency test cases.
- Documents exact **nullable composite FK semantics** (`InventoryItems`, `CartItems`, `StockCountLines`, `OrderItems`) and same-row paired-nullability `CHECK` expressions.
- Completes the **OrderItem historical snapshot data dictionary** (`F-04` remains `OPEN`), **full table-by-table data dictionary** (marking Stage 3B discovery contracts explicitly as `OPEN — DISCOVERY REQUIRED`), **PK/AK/UX register**, **Composite FK matrix**, and **Index register** (fixing the Featured Listing filtered index key order).
- Resolves **`StoreVariantOffer.Price IS NULL` with `CompareAtPriceMode = Override`** cross-table pricing semantics (transactional/app-enforced, not SQL `CHECK`).
- Grounds the **SKU registry architecture** in the actual trigger SQL from `20261215135257_BackfillProductSkuRegistry.cs`.
- Corrects **SQL Server 2022 (CI) vs. SQL Server 2025 JSON compatibility** and **reclassifies the 3 current-schema differences** accurately.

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
| Phase 2.0.3 checkpoint divergence | `0` behind, `3` ahead of `origin/main` | `git rev-list --left-right --count origin/main...HEAD` |
| Prior architecture source review baseline | `dcedfe40c5f0656a5e61fe27f29702c6c612fb42` (zero backend/DB/Domain delta vs `54bb5f0`) | `git log -5 --oneline` |
| Committed documentation state | All 6 Phase 1.4.3 `doc/` files and Phase 2.0.1 draft are **committed and pushed** on `docs/model-c-domain-and-db-architecture-design` (clean working tree before Phase 2.0.2) | `git status --short` |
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
  ├── ProductTaxonomies (Stage 3A — RECOMMENDED)
  ├── PlatformProductTypeTemplates (Stage 3A — RECOMMENDED)
  └── PlatformAttributeTemplates (Stage 3A)

Commercial Tenant Boundary (MerchantAccount 1:N Store)
  ├── MerchantAccounts (Stage 1)
  ├── MerchantAccountMemberships (Stage 2)
  ├── Brands (re-owned Store → MerchantAccount in Stage 3B)
  ├── MediaAssets (Stage 3A/3B)
  └── Catalogs (Stage 3A)
        ├── CatalogProductTypes (Stage 3A — RECOMMENDED)
        ├── CatalogAttributeDefinitions (Stage 3A)
        ├── CatalogProductTypeAttributes (Stage 3A — RECOMMENDED)
        ├── Products (re-owned in Stage 3B)
        │     ├── ProductOptions & ProductOptionValues (Stage 3B discovery)
        │     ├── ProductVariants & ProductVariantOptionValues (Stage 3B)
        │     ├── ProductAttributeValues / VariantAttributeValues (Stage 3B)
        │     └── ProductMedia / ProductVariantMedia (Stage 3B)
        └── CatalogSkuRegistry (Stage 3B — PROPOSED)

Store Operational Boundary (StoreId retained on all operational tables)
  ├── Stores (existing; + MerchantAccountId in Stage 1)
  ├── StoreSettings (existing)
  ├── StoreMemberships (Stage 2)
  ├── StoreCustomerProfiles (Stage 2)
  ├── StoreSupportedVerticals & StoreVerticalProfiles (Stage 3A)
  ├── StoreCatalogs (Stage 3A; IsDefault bit)
  ├── Categories (existing)
  ├── StoreAttributeDefinitions (Stage 3A)
  ├── FacetConfigurations (Stage 3B — RECOMMENDED)
  ├── StoreListings (Stage 3B)
  │     ├── StoreVariantOffers (Stage 3B)
  │     ├── StoreListingCategories (Stage 3B)
  │     ├── StoreListingAttributeValues (Stage 3B)
  │     └── StoreListingMedia (Stage 3B)
  ├── StoreSkuRegistry (Stage 3B — PROPOSED)
  ├── InventoryItems, InventoryAdjustments, StockCountSessions/Lines (Stage 3B)
  ├── Carts, CartItems, CheckoutRequests (Stage 3B)
  ├── Orders, OrderItems (Combined A+B), OrderStatusHistories, FulfillmentAttempts/Items (Stage 3B)
  └── CustomerReturns, CustomerReturnItems (Stage 3B discovery)
```

*Deferred (excluded from Stage 1–3B DDL):* `SalesChannels`, `StockLocations`, `Regions/Markets` (Stage 4); `ProductGroups`/`ProductGroupMembers` (post-Stage 3B); `ProductModifiers`, `Collections`, Promotions engine, `StoreExperienceConfigurations`.

---

## 5. Accepted `StoreCatalog` & Vertical Compatibility Invariants (`ADR-019` D3 & `ADR-018` D2)

1. **Every active `Store` has exactly one Default `Catalog`** (`StoreCatalogs.IsDefault bit NOT NULL DEFAULT (0)`).
2. **A `Catalog` may be Default for at most one `Store` within the same `MerchantAccount`** *(accepted `ADR-019` D3 — relaxing this is **`ADR AMENDMENT REQUIRED`**, NOT adopted here)*.
3. **A `Store` may attach additional `Catalog`s as non-default** (`IsDefault = 0`) from the same `MerchantAccount`.
4. **Every attached `Catalog` must have its `PrimaryVerticalId` in that `Store`'s `StoreSupportedVerticals`.**
5. **The Default `Catalog`'s `PrimaryVerticalId` must match `StoreVerticalProfiles.PrimaryVerticalId`.**
6. **Lifecycle transactional behavior:**
   - *Attach:* verify same `MerchantAccountId` (FK) + `PrimaryVerticalId ∈ StoreSupportedVerticals` (tx/app); never auto-publishes products.
   - *Detach:* block removing the only Default `Catalog` from an active `Store`; require replacement first.
   - *Default transfer across two `Store`s:* lock **both** `Stores` parent rows in deterministic ascending `Id` order inside one transaction; rollback cleanly leaves both valid.
   - *Vertical change:* audited operation that provisions/attaches a compatible replacement Default `Catalog` atomically without mutating any shared `Catalog`'s `PrimaryVerticalId` or historical records.

**Both accepted filtered unique indexes are preserved:**
- `UX_StoreCatalogs_StoreId_IsDefault` on `(StoreId) WHERE IsDefault = 1` *(at most one default per `Store`)*
- `UX_StoreCatalogs_MerchantAccountId_CatalogId_IsDefault` on `(MerchantAccountId, CatalogId) WHERE IsDefault = 1` *(at most one `Store` designates a given `Catalog` as Default within its `MerchantAccount`)*

> **Enforcement boundary:** Neither filtered index proves *existence* of a Default `Catalog` for every active `Store`, and SQL `CHECK` constraints cannot query other tables for vertical compatibility. Both rules are **transactional Domain/Application invariants**.

**Required validation & concurrency tests (12 Default-Catalog tests + vertical compatibility):**
1. Create Store with exactly one Default Catalog.
2. Attach additional non-default Catalog without changing Default.
3. Atomic Default replacement on active Store.
4. Reject removing the only Default from an active Store.
5. Concurrent Default-switch operations serialize safely.
6. Reject Store activation without exactly one Default.
7. Reject same Catalog as Default for two Stores in one `MerchantAccount`.
8. Allow same Catalog attached to a second Store as non-default.
9. Reject cross-`MerchantAccount` Catalog attachment (DB FK).
10. Atomic Default ownership transfer locking both `Stores` rows (`Id ASC`).
11. Rollback on failed transfer leaves both Stores valid.
12. Shared canonical Product edit does not alter Store prices, stock, or publication.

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
| `Products` *(cutover)* | `Id uniqueidentifier PK`; `MerchantAccountId uniqueidentifier NOT NULL`; `CatalogId uniqueidentifier NOT NULL`; `CatalogProductTypeId uniqueidentifier NOT NULL` *(proposed)*; `TaxonomyNodeId uniqueidentifier NULL` *(proposed)*; `BrandId uniqueidentifier NULL`; `Name nvarchar(200) NOT NULL`; `Description nvarchar(2000) NULL`; `CatalogSku nvarchar(64) NULL`; `Gtin varchar(14) NULL`; `Mpn nvarchar(100) NULL`; `HasVariants bit NOT NULL DEFAULT 0`; `SalesUnitCode varchar(16) NOT NULL DEFAULT 'EA'` *(proposed)*; `NetContentValue decimal(18,3) NULL`; `NetContentUnit varchar(16) NULL`; `CreatedAtUtc datetimeoffset(3) NOT NULL`; `RowVersion` *(legacy selling cols dropped only after 3B parity)* | `PK(Id)`; `AK(CatalogId, Id)`; `AK(MerchantAccountId, CatalogId, Id)`; Filtered `UX(CatalogId, CatalogSku) WHERE CatalogSku IS NOT NULL` | Catalog / 3B |
| `ProductVariants` *(cutover)* | `Id uniqueidentifier PK`; `CatalogId uniqueidentifier NOT NULL`; `ProductId uniqueidentifier NOT NULL`; `CatalogSku nvarchar(64) NULL`; `Gtin varchar(14) NULL`; `Mpn nvarchar(100) NULL`; `CombinationKey nvarchar(400) NOT NULL`; `OptionSummary nvarchar(400) NOT NULL`; `IsActive bit NOT NULL DEFAULT 1`; `SortOrder int NOT NULL DEFAULT 0`; `RowVersion` | `PK(Id)`; `AK(CatalogId, ProductId, Id)`; `UX(CatalogId, ProductId, CombinationKey)`; Filtered `UX(CatalogId, CatalogSku) WHERE CatalogSku IS NOT NULL` | Catalog / 3B |
| `ProductOptions` | **`OPEN — DISCOVERY REQUIRED`** *(current: `Id, StoreId, ProductId, Name nvarchar(80), NormalizedName nvarchar(80), SortOrder`; target migrates ownership to `CatalogId` in Stage 3B brief)* | Current `AK(StoreId, ProductId, Id)` | Catalog / 3B |
| `ProductOptionValues` | **`OPEN — DISCOVERY REQUIRED`** *(controlled reusable values per `ProductOption`; contract finalized in Stage 3B brief)* | Target `PK(Id)` | Catalog / 3B |
| `ProductVariantOptionValues` | **`OPEN — DISCOVERY REQUIRED`** *(current: `Id, StoreId, ProductId, VariantId, OptionId, Value nvarchar(100), NormalizedValue nvarchar(100)`; target re-keys to `CatalogId` / `OptionValueId` in Stage 3B brief)* | Current `UX(StoreId, VariantId, OptionId)` | Catalog / 3B |
| `PlatformProductTypeTemplates` *(proposed)* | `Id uniqueidentifier PK`; `VerticalId uniqueidentifier NOT NULL`; `Code varchar(64) NOT NULL`; `Name nvarchar(150) NOT NULL`; `Version int NOT NULL DEFAULT 1`; `HasVariantsDefault bit NOT NULL DEFAULT 0`; `RequiresShipping bit NOT NULL DEFAULT 1`; `IsActive bit NOT NULL DEFAULT 1` | `PK(Id)`; `UX(VerticalId, Code, Version)` | Global / 3A |
| `PlatformAttributeTemplates` | `Id uniqueidentifier PK`; `VerticalId uniqueidentifier NOT NULL`; `Code varchar(64) NOT NULL`; `Scope tinyint NOT NULL`; `DataType tinyint NOT NULL`; `UnitCode varchar(24) NULL`; `LabelEn nvarchar(120) NOT NULL`; `LabelAr nvarchar(120) NULL`; `ValidationRulesJson nvarchar(max) NULL`; `Version int NOT NULL DEFAULT 1`; `IsActive bit NOT NULL DEFAULT 1` | `PK(Id)`; `UX(VerticalId, Code, Version)`; `CK_Json (ValidationRulesJson IS NULL OR ISJSON(ValidationRulesJson)=1)` | Global / 3A |
| `CatalogProductTypes` *(proposed)* | `Id uniqueidentifier PK`; `CatalogId uniqueidentifier NOT NULL`; `Code varchar(64) NOT NULL`; `Name nvarchar(150) NOT NULL`; `NameAr nvarchar(150) NULL`; `HasVariantsDefault bit NOT NULL DEFAULT 0`; `RequiresShipping bit NOT NULL DEFAULT 1`; `SourceTemplateId uniqueidentifier NULL`; `SourceTemplateVersion int NULL`; `IsActive bit NOT NULL DEFAULT 1`; `RowVersion` | `PK(Id)`; `AK(CatalogId, Id)`; `UX(CatalogId, Code)` | Catalog / 3A |
| `CatalogAttributeDefinitions` | `Id uniqueidentifier PK`; `CatalogId uniqueidentifier NOT NULL`; `Code varchar(64) NOT NULL`; `Scope tinyint NOT NULL` (`1=Product,2=Variant`); `DataType tinyint NOT NULL` (`1=Text,2=Decimal,3=Int,4=Bool,5=Date,6=Enum`); `IsMultiValued bit NOT NULL DEFAULT 0`; `UnitCode varchar(24) NULL`; `LabelEn nvarchar(120) NOT NULL`; `LabelAr nvarchar(120) NULL`; `ValidationRulesJson nvarchar(max) NULL`; `IsSearchable bit NOT NULL`; `IsFilterable bit NOT NULL`; `IsActive bit NOT NULL DEFAULT 1`; `SortOrder int NOT NULL DEFAULT 0`; `RowVersion` | `PK(Id)`; `AK(CatalogId, Id, Scope, DataType)` *(proposed hardening)*; `UX(CatalogId, Code)`; `CK_Scope IN (1,2)`; `CK_DataType BETWEEN 1 AND 6` | Catalog / 3A |
| `CatalogProductTypeAttributes` *(proposed)* | `CatalogId uniqueidentifier NOT NULL`; `CatalogProductTypeId uniqueidentifier NOT NULL`; `AttributeDefinitionId uniqueidentifier NOT NULL`; `IsRequired bit NOT NULL DEFAULT 0`; `SortOrder int NOT NULL DEFAULT 0` | `PK(CatalogId, CatalogProductTypeId, AttributeDefinitionId)` | Catalog / 3A |
| `ProductAttributeValues` | `Id uniqueidentifier PK`; `CatalogId uniqueidentifier NOT NULL`; `ProductId uniqueidentifier NOT NULL`; `AttributeDefinitionId uniqueidentifier NOT NULL`; `Scope tinyint NOT NULL`; `DataType tinyint NOT NULL`; `TextValue nvarchar(500) NULL`; `DecimalValue decimal(19,4) NULL`; `IntValue bigint NULL`; `BoolValue bit NULL`; `DateValue date NULL`; `EnumValueCode nvarchar(100) NULL`; `NormalizedText nvarchar(500) NULL` | `PK(Id)`; `CK_Scope = 1`; `CK_OneTypedValueMatchesDataType`; composite FK to `AK(CatalogId, Id, Scope, DataType)` *(see §11)* | Catalog / 3B |
| `VariantAttributeValues` | Same typed columns as `ProductAttributeValues` + `VariantId uniqueidentifier NOT NULL` (`Scope` `CK = 2`) | `PK(Id)`; `CK_Scope = 2`; `CK_OneTypedValueMatchesDataType`; composite FK to `ProductVariants` + `CatalogAttributeDefinitions` | Catalog / 3B |
| `StoreAttributeDefinitions` | `Id uniqueidentifier PK`; `StoreId uniqueidentifier NOT NULL`; `Code varchar(64) NOT NULL`; `DataType tinyint NOT NULL`; `LabelEn nvarchar(120) NOT NULL`; `LabelAr nvarchar(120) NULL`; `IsFilterable bit NOT NULL`; `IsActive bit NOT NULL DEFAULT 1`; `SortOrder int NOT NULL DEFAULT 0`; `RowVersion` | `PK(Id)`; `AK(StoreId, Id)`; `UX(StoreId, Code)` | Store / 3A |
| `StoreListingAttributeValues` | `Id uniqueidentifier PK`; `StoreId uniqueidentifier NOT NULL`; `StoreListingId uniqueidentifier NOT NULL`; `StoreAttributeDefinitionId uniqueidentifier NOT NULL`; `TextValue nvarchar(500) NULL`; `DecimalValue decimal(19,4) NULL`; `IntValue bigint NULL`; `BoolValue bit NULL`; `DateValue date NULL`; `EnumValueCode nvarchar(100) NULL` | `PK(Id)`; `UX(StoreId, StoreListingId, StoreAttributeDefinitionId)` (single-valued default) | Store / 3B |
| `ProductTaxonomies` *(proposed)* | `Id uniqueidentifier PK`; `ParentId uniqueidentifier NULL FK`; `VerticalId uniqueidentifier NOT NULL`; `Code varchar(64) NOT NULL`; `NameEn nvarchar(150) NOT NULL`; `NameAr nvarchar(150) NULL`; `IsActive bit NOT NULL DEFAULT 1`; `SortOrder int NOT NULL DEFAULT 0` | `PK(Id)`; `UX(Code)` | Global / 3A |
| `Categories` *(existing)* | `Id uniqueidentifier PK`; `StoreId uniqueidentifier NOT NULL`; `ParentCategoryId uniqueidentifier NULL`; `Name nvarchar(150) NOT NULL`; `NameAr nvarchar(150) NULL`; `Slug nvarchar(100) NOT NULL`; `Description nvarchar(500) NULL`; `ImageUrl nvarchar(1000) NULL`; `IconKey nvarchar(80) NULL`; `IsActive bit NOT NULL`; `SortOrder int NOT NULL`; `RowVersion` | `PK(Id)`; `AK(StoreId, Id)`; `UX(StoreId, Slug)`; self FK `(StoreId, ParentCategoryId)` | Store / Existing |
| `StoreListingCategories` | `StoreId uniqueidentifier NOT NULL`; `StoreListingId uniqueidentifier NOT NULL`; `CategoryId uniqueidentifier NOT NULL`; `IsPrimary bit NOT NULL DEFAULT 0`; `SortOrder int NOT NULL DEFAULT 0` | `PK(StoreId, StoreListingId, CategoryId)` | Store / 3B |
| `FacetConfigurations` *(proposed)* | `Id uniqueidentifier PK`; `MerchantAccountId uniqueidentifier NOT NULL`; `StoreId uniqueidentifier NOT NULL`; `CatalogId uniqueidentifier NULL`; `CategoryId uniqueidentifier NULL`; `AttributeDefinitionId uniqueidentifier NULL`; `StoreAttributeDefinitionId uniqueidentifier NULL`; `BuiltInKey varchar(32) NULL`; `Operator varchar(16) NOT NULL`; `IsVisible bit NOT NULL DEFAULT 1`; `DisplayOrder int NOT NULL DEFAULT 0`; `CollapsedByDefault bit NOT NULL DEFAULT 0`; `MaxValues int NOT NULL DEFAULT 20`; `LabelOverrideEn nvarchar(120) NULL`; `LabelOverrideAr nvarchar(120) NULL` | `PK(Id)`; `CK_CatalogAttrPair`: `(CatalogId IS NULL AND AttributeDefinitionId IS NULL) OR (CatalogId IS NOT NULL AND AttributeDefinitionId IS NOT NULL)`; `CK_ExactlyOneSource` (Catalog attr pair OR Store attr def OR BuiltInKey) | Store / 3B |

### 6.4 Selling, Brand, Media, Registries & Operations
| Table | Columns (SQL Type, Null, Default/Notes) | Keys / Constraints | Scope / Stage |
|---|---|---|---|
| `StoreListings` | `Id uniqueidentifier PK`; `MerchantAccountId uniqueidentifier NOT NULL`; `StoreId uniqueidentifier NOT NULL`; `CatalogId uniqueidentifier NOT NULL`; `ProductId uniqueidentifier NOT NULL`; `StoreSku nvarchar(64) NULL`; `Price decimal(19,4) NOT NULL`; `CompareAtPrice decimal(19,4) NULL`; `Status smallint NOT NULL` (`1=Draft,2=Published,3=Archived`); `IsFeatured bit NOT NULL DEFAULT 0`; `TitleOverride nvarchar(200) NULL`; `DescriptionOverride nvarchar(2000) NULL`; `SalesUnitCode varchar(16) NOT NULL DEFAULT 'EA'` *(proposed)*; `QuantityPrecision tinyint NOT NULL DEFAULT 0` *(proposed)*; `UnitPriceBasis varchar(16) NULL`; `CreatedAtUtc datetimeoffset(3) NOT NULL`; `RowVersion` | `PK(Id)`; `AK(StoreId, Id)`; `AK(StoreId, Id, ProductId)`; `AK(MerchantAccountId, StoreId, Id)`; `UX(StoreId, ProductId)`; `CK_Price >= 0`; `CK_CompareAt` | Store / 3B |
| `StoreVariantOffers` | `Id uniqueidentifier PK`; `StoreId uniqueidentifier NOT NULL`; `StoreListingId uniqueidentifier NOT NULL`; `CatalogId uniqueidentifier NOT NULL`; `ProductId uniqueidentifier NOT NULL`; `VariantId uniqueidentifier NOT NULL`; `StoreSku nvarchar(64) NULL`; `Price decimal(19,4) NULL`; `CompareAtPriceMode tinyint NOT NULL` (`1=InheritListing,2=Override,3=None`); `CompareAtPrice decimal(19,4) NULL`; `IsActive bit NOT NULL DEFAULT 1`; `SortOrder int NOT NULL DEFAULT 0`; `RowVersion` | `PK(Id)`; `AK_SVO_Store_Listing_Id(StoreId, StoreListingId, Id)` *(for `StoreSkuRegistry`)*; `AK(StoreId, StoreListingId, Id, ProductId, VariantId)`; `UX(StoreId, StoreListingId, VariantId)`; `CK_Price_NullOrNonNeg`; `CK_CompareAt_Mode` (see §9) | Store / 3B |
| `Brands` *(re-owned)* | `Id uniqueidentifier PK`; `MerchantAccountId uniqueidentifier NOT NULL` *(migrated from `StoreId`)*; `Name nvarchar(120) NOT NULL`; `Slug nvarchar(120) NOT NULL`; `LogoUrl nvarchar(1000) NULL`; `Description nvarchar(500) NULL`; `IsActive bit NOT NULL DEFAULT 1`; `SortOrder int NOT NULL DEFAULT 0`; `RowVersion` | `PK(Id)`; `AK(MerchantAccountId, Id)`; `UX(MerchantAccountId, Slug)` *(post-3B)* | Account / 3B |
| `MediaAssets` | `Id uniqueidentifier PK`; `MerchantAccountId uniqueidentifier NOT NULL`; `StorageKey nvarchar(500) NOT NULL`; `PublicUrl nvarchar(1000) NOT NULL`; `ContentType varchar(100) NOT NULL`; `ByteSize bigint NOT NULL`; `WidthPx int NULL`; `HeightPx int NULL`; `FocalX decimal(5,4) NULL`; `FocalY decimal(5,4) NULL`; `Sha256Hex char(64) NULL`; `IsArchived bit NOT NULL DEFAULT 0`; `CreatedAtUtc datetimeoffset(3) NOT NULL` | `PK(Id)`; `AK(MerchantAccountId, Id)` | Account / 3A–3B |
| `ProductMedia` | `MerchantAccountId, CatalogId, ProductId, MediaAssetId` (`uniqueidentifier NOT NULL`); `SortOrder int NOT NULL`; `AltText nvarchar(250) NULL` | `PK(ProductId, MediaAssetId)`; `UX(ProductId, SortOrder)` | Account / 3B |
| `ProductVariantMedia` | `MerchantAccountId, CatalogId, ProductId, VariantId, MediaAssetId` (`uniqueidentifier NOT NULL`); `SortOrder int NOT NULL`; `AltText nvarchar(250) NULL` | `PK(VariantId, MediaAssetId)`; `UX(VariantId, SortOrder)` | Account / 3B |
| `StoreListingMedia` | `MerchantAccountId, StoreId, StoreListingId, MediaAssetId` (`uniqueidentifier NOT NULL`); `SortOrder int NOT NULL`; `AltText nvarchar(250) NULL` | `PK(StoreListingId, MediaAssetId)`; `UX(StoreListingId, SortOrder)` | Account / 3B |
| `CatalogSkuRegistry` *(proposed)* | `CatalogId uniqueidentifier NOT NULL`; `NormalizedSku nvarchar(64) NOT NULL`; `ProductId uniqueidentifier NOT NULL`; `VariantId uniqueidentifier NULL` | `PK(CatalogId, NormalizedSku)`; Filtered `UX(CatalogId, ProductId) WHERE VariantId IS NULL`; Filtered `UX(CatalogId, VariantId) WHERE VariantId IS NOT NULL` | Catalog / 3B |
| `StoreSkuRegistry` *(proposed)* | `StoreId uniqueidentifier NOT NULL`; `NormalizedSku nvarchar(64) NOT NULL`; `StoreListingId uniqueidentifier NOT NULL`; `StoreVariantOfferId uniqueidentifier NULL` | `PK(StoreId, NormalizedSku)`; Filtered `UX(StoreId, StoreListingId) WHERE StoreVariantOfferId IS NULL`; Filtered `UX(StoreId, StoreVariantOfferId) WHERE StoreVariantOfferId IS NOT NULL` | Store / 3B |
| `InventoryItems` | `Id uniqueidentifier PK`; `StoreId, StoreListingId, ProductId` (`uniqueidentifier NOT NULL`); `StoreVariantOfferId, VariantId` (`uniqueidentifier NULL`); `OnHand int` *(or proposed `decimal(18,3)`)* `NOT NULL`; `Reserved int` *(or proposed `decimal(18,3)`)* `NOT NULL`; `RowVersion` | `PK(Id)`; `CK_PairedNull`; `CK_OnHand>=0`; `CK_Reserved>=0 AND Reserved<=OnHand`; 2 Filtered UX (simple/offer) | Store / 3B |
| `InventoryAdjustments` | `Id uniqueidentifier PK`; `StoreId, StoreListingId, ProductId` (`NOT NULL`); `StoreVariantOfferId, VariantId` (`NULL`); `OrderId, OrderItemId, FulfillmentAttemptItemId` (`NULL`); `OperationType int NOT NULL`; `OnHandDelta`, `ReservedDelta` (`int` or proposed `decimal(18,3)`); `ReasonCode int NULL`; `ActorUserId uniqueidentifier NULL`; `OccurredAtUtc datetimeoffset(3) NOT NULL`; `Note nvarchar(500) NULL` | `PK(Id)`; `AK(StoreId, Id)`; `CK_PairedNull`; existing op-type delta checks | Store / 3B |
| `StockCountSessions` | `Id uniqueidentifier PK`; `StoreId NOT NULL`; `CountReference nvarchar(...) NOT NULL`; `Status tinyint NOT NULL`; `Note nvarchar(...) NULL`; `CreatedByUserId, CreatedAtUtc, CompletedByUserId?, CompletedAtUtc?, RowVersion` | `PK(Id)`; `AK(StoreId, Id)`; `UX(StoreId, CountReference)` | Store / Existing |
| `StockCountLines` | `Id uniqueidentifier PK`; `StoreId, StockCountSessionId, StoreListingId, ProductId` (`NOT NULL`); `StoreVariantOfferId, VariantId` (`NULL`); `ProductName nvarchar(200) NOT NULL`; `Sku nvarchar(80) NULL`; `SnapshotOnHand`, `SnapshotReserved`, `CountedOnHand?`, `VarianceAtCount?`, `LiveOnHandAtReconciliation?`, `AppliedAdjustmentDelta?`, `ObservedOnHand?`, `ObservedReserved?`, `ObservedRowVersion varbinary(16) NULL`, `LineStatus tinyint`, `HasActiveLease bit`, `LeaseOwnerUserId?`, `LeaseAcquiredAtUtc?`, `LeaseExpiresAtUtc?`, `VarianceReasonCode?`, `InventoryAdjustmentId?` | `PK(Id)`; `CK_PairedNull`; 2 Filtered UX active-lease indexes | Store / 3B |
| `Carts` | `Id uniqueidentifier PK`; `StoreId NOT NULL`; `CustomerId NOT NULL`; `UpdatedAtUtc datetimeoffset(3) NOT NULL`; `RowVersion` | `PK(Id)`; `AK(StoreId, Id)`; `UX(StoreId, CustomerId)` | Store / Existing |
| `CartItems` | `Id uniqueidentifier PK`; `StoreId, CartId, StoreListingId, ProductId` (`NOT NULL`); `StoreVariantOfferId, VariantId` (`NULL`); `Quantity` (`int` or proposed `decimal(18,3)`) `NOT NULL`; `RowVersion` | `PK(Id)`; `CK_PairedNull`; `CK_Quantity > 0`; 2 Filtered UX | Store / 3B |
| `CheckoutRequests` *(existing)* | `Id, StoreId, CustomerId, IdempotencyKey, RequestHash, Status, ClaimToken, LeaseExpiresAtUtc, ExpiresAtUtc, CompletedAtUtc?, OrderId?, RowVersion` | Existing durable idempotency table | Store / Existing |
| `Orders` *(existing)* | `Id PK, StoreId, CustomerId, CustomerPhone?, OrderNumber, FulfillmentMode, OrderStatus, FulfillmentStatus, PaymentStatus, CurrencyCode char(3), Subtotal/DeliveryFee/Total decimal(19,4), DeliveryZoneId?, DeliveryZoneName?, DeliveryAddress?, CancellationReason?, CheckoutIdempotencyKey (BIN2), CheckoutRequestHash char(64)?, CreatedAtUtc, ReservationExpiresAtUtc, Version, RowVersion` | `PK(Id)`; `AK(StoreId, Id)`; `UX(StoreId, OrderNumber)`; Filtered `UX` idempotency key | Store / Existing |
| `OrderItems` *(A+B)* | See **Section 7** for full proposed snapshot + traceability data dictionary | `PK(Id)`; `AK(StoreId, Id)`; `AK(StoreId, OrderId, Id)`; `CK_PairedNull` | Store / 3B |
| `OrderStatusHistories` *(existing)* | `Id PK, StoreId, OrderId, ActorUserId?, ActorRole, From/To OrderStatus, From/To FulfillmentStatus, Note?, OccurredAtUtc` | `PK(Id)`; FK `(StoreId, OrderId)` | Store / Existing |
| `FulfillmentAttempts` & `Items` *(existing)* | Existing delivery attempt lifecycle & disposition rows (`RowVersion`, `UX_FulfillmentAttempts_StoreId_OrderId_Active`) | Existing composite `(StoreId, OrderId, ...)` FKs | Store / Existing |
| `CustomerReturns` & `CustomerReturnItems` | **`OPEN — DISCOVERY REQUIRED`** for `RestockedVariantId` → `StoreVariantOffer` mapping in Stage 3B; current `EligibleRefundAmount`/`UnitPrice` `decimal(18,3)` & `CurrencyCode nvarchar(8)` flagged in §17 | Existing `AK(StoreId, Id)`, composite FKs | Store / 3B |

---

## 7. Complete `OrderItem` Historical Snapshot Data Dictionary (`F-04 = OPEN`)

A completed `OrderItem` **must remain fully interpretable without joining mutable `Products`, `ProductVariants`, `StoreListings`, or `StoreVariantOffers`**.

| Column | SQL Type | Null | Category | Source | Mutable Post-Order? |
|---|---|---|---|---|---|
| `Id`, `StoreId`, `OrderId` | `uniqueidentifier` | NO | Key / Trace | Order creation | **No** |
| `CatalogId`, `ProductId`, `StoreListingId` | `uniqueidentifier` | NO | Traceability FK (`RESTRICT`) | Active catalog/listing | **No** |
| `VariantId`, `StoreVariantOfferId` | `uniqueidentifier` | YES | Traceability FK (`RESTRICT`) | Active variant/offer (`CK_PairedNull`) | **No** |
| `ProductName` | `nvarchar(200)` | NO | Snapshot | `StoreListing.TitleOverride ?? Product.Name` | **No** |
| `CatalogSkuSnapshot` | `nvarchar(64)` | YES | Snapshot | `Variant.CatalogSku ?? Product.CatalogSku` | **No** |
| `StoreSkuSnapshot` | `nvarchar(64)` | YES | Snapshot | `Offer.StoreSku ?? Listing.StoreSku` | **No** |
| `VariantSummary` | `nvarchar(400)` | YES | Snapshot | `ProductVariant.OptionSummary` | **No** |
| `SelectedOptionsJson` | `nvarchar(1000)` | YES | Snapshot | Option name/value pairs at checkout (`ISJSON`) | **No** |
| `SalesUnitCode` | `varchar(16)` | NO | Snapshot | `StoreListing.SalesUnitCode` (default `'EA'`) | **No** |
| `Quantity` | `int` *(or proposed `decimal(18,3)`)* | NO | Snapshot | Checkout cart quantity | **No** |
| `EffectiveUnitPrice` | `decimal(19,4)` | NO | Snapshot | `Offer.Price ?? Listing.Price` | **No** |
| `CurrencyCode` | `char(3)` | NO | Snapshot | `StoreSettings.CurrencyCode` | **No** |
| `CompareAtPriceSnapshot` | `decimal(19,4)` | YES | Snapshot | Resolved `EffectiveCompareAtPrice` | **No** |
| `DiscountAllocation` | `decimal(19,4)` | NO | Snapshot | `0` in MVP (future promo allocation) | **No** |
| `TaxAmount` | `decimal(19,4)` | NO | Snapshot | `0` in MVP (future tax engine) | **No** |
| `LineTotal` | `decimal(19,4)` | NO | Snapshot | Computed & verified at checkout | **No** |
| `ReservationStatus` | `int` | NO | Operational | Existing lifecycle (`1..5`) | **Yes** (state machine) |

- **Archived source entities:** Traceability FKs use `ON DELETE RESTRICT`; physical `DELETE` of referenced `Products`, `ProductVariants`, `StoreListings`, or `StoreVariantOffers` is blocked. Source entities are retired logically.
- **Immutability enforcement note:** `private set` in C# does **not** enforce DB immutability. Stage 3B must specify and test either a SQL Server trigger rejecting `UPDATE`/`DELETE` on snapshot columns or restricted runtime table permissions (plus compensating entries for `InventoryAdjustments`). **`F-04` remains `OPEN`** pending formal closure.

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
| `CatalogProductTypes` | `(CatalogId)` | `Catalogs` | `(Id)` (`PK`) | NOT NULL | `Restrict` | Type belongs to single Catalog | 3A | `PROPOSED` |
| `CatalogAttributeDefinitions` | `(CatalogId)` | `Catalogs` | `(Id)` (`PK`) | NOT NULL | `Restrict` | Canonical attr def belongs to single Catalog | 3A | `ACCEPTED ADR` |
| `CatalogProductTypeAttributes` | `(CatalogId, CatalogProductTypeId)` / `(CatalogId, AttributeDefinitionId)` | `CatalogProductTypes` / `CatalogAttributeDefinitions` | `(CatalogId, Id)` (`AK`) | NOT NULL | `Cascade`/`Restrict` | Type binds only same-Catalog attributes | 3A | `PROPOSED` |
| `StoreAttributeDefinitions` | `(StoreId)` | `Stores` | `(Id)` (`PK`) | NOT NULL | `Restrict` | Store-only attr isolation | 3A | `ACCEPTED ADR` |
| `Brands` | `(MerchantAccountId)` | `MerchantAccounts` | `(Id)` (`PK`) | NOT NULL | `Restrict` | Re-owned from `StoreId` to account | 3B | `ACCEPTED ADR` |
| `MediaAssets` | `(MerchantAccountId)` | `MerchantAccounts` | `(Id)` (`PK`) | NOT NULL | `Restrict` | Account-owned reusable media | 3A/3B | `ACCEPTED ADR` |
| `Products` | `(MerchantAccountId, CatalogId)` | `Catalogs` | `(MerchantAccountId, Id)` (`AK`) | NOT NULL | `Restrict` | Product belongs to account's Catalog | 3B | `ACCEPTED ADR` |
| `Products` | `(CatalogId, CatalogProductTypeId)` | `CatalogProductTypes` | `(CatalogId, Id)` (`AK`) | NOT NULL | `Restrict` | Type belongs to same Catalog | 3B | `PROPOSED` |
| `Products` | `(MerchantAccountId, BrandId)` | `Brands` | `(MerchantAccountId, Id)` (`AK`) | `BrandId` NULL | `Restrict` | No cross-account Brand reference | 3B | `ACCEPTED ADR` |
| `Products` | `(TaxonomyNodeId)` | `ProductTaxonomies` | `(Id)` (`PK`) | NULL | `Restrict` | Neutral internal taxonomy link | 3B | `PROPOSED` |
| `ProductVariants` | `(CatalogId, ProductId)` | `Products` | `(CatalogId, Id)` (`AK`) | NOT NULL | `Restrict` | Variant matches parent Product's Catalog | 3B | `ACCEPTED ADR` |
| `ProductOptions` / `ProductOptionValues` / `ProductVariantOptionValues` | Target Catalog-scoped FKs | `Products` / `ProductVariants` / `ProductOptions` | — | — | `Restrict` | Stage 3B discovery contract | 3B | `OPEN — DISCOVERY REQUIRED` |
| `ProductAttributeValues` | `(CatalogId, ProductId)` / `(CatalogId, AttributeDefinitionId, Scope, DataType)` | `Products` / `CatalogAttributeDefinitions` | `(CatalogId, Id)` (`AK`) / `(CatalogId, Id, Scope, DataType)` (`AK`) | NOT NULL | `Cascade`/`Restrict` | Same-Catalog, Scope=1 & DataType match | 3B | `PROPOSED` |
| `VariantAttributeValues` | `(CatalogId, ProductId, VariantId)` / `(CatalogId, AttributeDefinitionId, Scope, DataType)` | `ProductVariants` / `CatalogAttributeDefinitions` | `(CatalogId, ProductId, Id)` (`AK`) / `(CatalogId, Id, Scope, DataType)` (`AK`) | NOT NULL | `Cascade`/`Restrict` | Same-Catalog, Scope=2 & DataType match | 3B | `PROPOSED` |
| `StoreListings` | `(MerchantAccountId, StoreId, CatalogId)` | `StoreCatalogs` | `(MerchantAccountId, StoreId, CatalogId)` (`PK`) | NOT NULL | `Restrict` | Listing requires attached StoreCatalog | 3B | `ACCEPTED ADR` |
| `StoreListings` | `(MerchantAccountId, CatalogId, ProductId)` | `Products` | `(MerchantAccountId, CatalogId, Id)` (`AK`) | NOT NULL | `Restrict` | Product belongs to attached Catalog | 3B | `ACCEPTED ADR` |
| `StoreVariantOffers` | `(StoreId, StoreListingId, ProductId)` | `StoreListings` | `(StoreId, Id, ProductId)` (`AK`) | NOT NULL | `Restrict` | Offer matches parent listing Product | 3B | `ACCEPTED ADR` |
| `StoreVariantOffers` | `(CatalogId, ProductId, VariantId)` | `ProductVariants` | `(CatalogId, ProductId, Id)` (`AK`) | NOT NULL | `Restrict` | Offer references Variant of same Product | 3B | `ACCEPTED ADR` |
| `Categories` | `(StoreId, ParentCategoryId)` | `Categories` | `(StoreId, Id)` (`AK`) | `ParentCategoryId` NULL | `Restrict` | Same-Store category hierarchy | Existing | `CURRENT` |
| `StoreListingCategories` | `(StoreId, StoreListingId)` / `(StoreId, CategoryId)` | `StoreListings` / `Categories` | `(StoreId, Id)` (`AK`) | NOT NULL | `Cascade`/`Restrict` | Same-Store category placement | 3B | `ACCEPTED ADR` |
| `StoreListingAttributeValues` | `(StoreId, StoreListingId)` / `(StoreId, StoreAttributeDefinitionId)` | `StoreListings` / `StoreAttributeDefinitions` | `(StoreId, Id)` (`AK`) | NOT NULL | `Cascade`/`Restrict` | Store-only attribute isolation | 3B | `ACCEPTED ADR` |
| `FacetConfigurations` | `(MerchantAccountId, StoreId)` / `(MerchantAccountId, StoreId, CatalogId)` / `(CatalogId, AttributeDefinitionId)` / `(StoreId, StoreAttributeDefinitionId)` / `(StoreId, CategoryId)` | `Stores` / `StoreCatalogs` / `CatalogAttributeDefinitions` / `StoreAttributeDefinitions` / `Categories` | `(MerchantAccountId, Id)` (`AK`) / `(MerchantAccountId, StoreId, CatalogId)` (`PK`) / `(CatalogId, Id)` (`AK`) / `(StoreId, Id)` (`AK`) / `(StoreId, Id)` (`AK`) | Catalog/Store/Cat pairs NULL by source | `Restrict` | Same-Store & attached-Catalog facet integrity (`CK_CatalogAttrPair` + `CK_ExactlyOneSource`) | 3B | `PROPOSED` |
| `ProductMedia` | `(MerchantAccountId, CatalogId, ProductId)` / `(MerchantAccountId, MediaAssetId)` | `Products` / `MediaAssets` | `(MerchantAccountId, CatalogId, Id)` / `(MerchantAccountId, Id)` (`AK`) | NOT NULL | `Cascade`/`Restrict` | Same-account Product media | 3B | `ACCEPTED ADR` |
| `ProductVariantMedia` | `(MerchantAccountId, CatalogId, ProductId)` + `(CatalogId, ProductId, VariantId)` + `(MerchantAccountId, MediaAssetId)` | `Products` + `ProductVariants` + `MediaAssets` | Exact AKs above | NOT NULL | `Restrict`/`Cascade`/`Restrict` | Proves Variant & Media share account | 3B | `ACCEPTED ADR` |
| `StoreListingMedia` | `(MerchantAccountId, StoreId, StoreListingId)` / `(MerchantAccountId, MediaAssetId)` | `StoreListings` / `MediaAssets` | `(MerchantAccountId, StoreId, Id)` / `(MerchantAccountId, Id)` (`AK`) | NOT NULL | `Cascade`/`Restrict` | Same-account listing media override | 3B | `ACCEPTED ADR` |
| `CatalogSkuRegistry` | `(CatalogId, ProductId)` / `(CatalogId, ProductId, VariantId)` | `Products` / `ProductVariants` | `(CatalogId, Id)` (`AK`) / `(CatalogId, ProductId, Id)` (`AK`) | `VariantId` NULL | `Cascade` | Exact AK match; cross-table Catalog SKU uniqueness | 3B | `PROPOSED` |
| `StoreSkuRegistry` | `(StoreId, StoreListingId)` / `(StoreId, StoreListingId, StoreVariantOfferId)` | `StoreListings` / `StoreVariantOffers` | `(StoreId, Id)` (`AK`) / **`AK_SVO_Store_Listing_Id(StoreId, StoreListingId, Id)`** (`AK`) | `StoreVariantOfferId` NULL | `Cascade` | Option A exact AK match; cross-table Store SKU uniqueness | 3B | `PROPOSED` |
| `InventoryItems` | `(StoreId, StoreListingId, ProductId)` / `(StoreId, StoreListingId, StoreVariantOfferId, ProductId, VariantId)` | `StoreListings` / `StoreVariantOffers` | Exact AKs (`CK_PairedNull`) | Offer/Variant NULL | `Restrict` | Option A sellable stock identity | 3B | `ACCEPTED ADR` |
| `InventoryAdjustments` | `(StoreId, StoreListingId, ProductId)` / `(StoreId, StoreListingId, StoreVariantOfferId, ProductId, VariantId)` + `(StoreId, OrderId)` / `(StoreId, OrderId, OrderItemId)` | `StoreListings` / `StoreVariantOffers` / `Orders` / `OrderItems` | Exact AKs (`CK_PairedNull`) | Offer/Variant/Order NULL by op | `Restrict` | Historical ledger traceability + paired variant nullability | 3B | `ACCEPTED ADR` |
| `StockCountLines` | `(StoreId, StockCountSessionId)` / `(StoreId, StoreListingId, ProductId)` / Offer AK / `(StoreId, InventoryAdjustmentId)` | `StockCountSessions` / `StoreListings` / `StoreVariantOffers` / `InventoryAdjustments` | Exact AKs (`CK_PairedNull`) | Offer/Variant/Adj NULL | `Cascade`/`Restrict` | Stock observation traceability | 3B | `ACCEPTED ADR` |
| `CartItems` | `(StoreId, CartId)` / `(StoreId, StoreListingId, ProductId)` / Offer AK | `Carts` / `StoreListings` / `StoreVariantOffers` | Exact AKs (`CK_PairedNull`) | Offer/Variant NULL | `Cascade`/`Restrict` | Active cart sellable identity | 3B | `ACCEPTED ADR` |
| `CheckoutRequests` | `(StoreId, OrderId)` | `Orders` | `(StoreId, Id)` (`AK`) | `OrderId` NULL | `Restrict` | Durable checkout idempotency link | Existing | `CURRENT` |
| `Orders` | `(StoreId)` / `(CurrencyCode)` / `(StoreId, DeliveryZoneId)` | `Stores` / `Currencies` / `DeliveryZones` | `(Id)` / `(Code)` / `(StoreId, Id)` (`AK`) | `DeliveryZoneId` NULL | `Restrict` | Same-Store order & delivery zone | Existing | `CURRENT` |
| `OrderItems` *(A+B)* | `(StoreId, OrderId)` / `(CatalogId, ProductId)` / `(CatalogId, ProductId, VariantId)` / `(StoreId, StoreListingId, ProductId)` / Offer AK | `Orders` / `Products` / `ProductVariants` / `StoreListings` / `StoreVariantOffers` | Exact AKs (`CK_PairedNull`) | Offer/Variant NULL | `Restrict` | Combined historical traceability (`F-04`) | 3B | `ACCEPTED ADR` (`F-04 = OPEN`) |
| `OrderStatusHistories` / `FulfillmentAttempts` | `(StoreId, OrderId)` | `Orders` | `(StoreId, Id)` (`AK`) | NOT NULL | `Restrict` | Same-Store order lifecycle history | Existing | `CURRENT` |
| `CustomerReturns` | `(StoreId)` / `(StoreId, OrderId)` | `Stores` / `Orders` | `(Id)` / `(StoreId, Id)` (`AK`) | NOT NULL | `Restrict` | Same-Store return link | Existing | `CURRENT` |
| `CustomerReturnItems` | `(StoreId, CustomerReturnId)` / `(StoreId, OrderItemId)` / `RestockedVariantId` | `CustomerReturns` / `OrderItems` / `ProductVariants` (`StoreVariantOffers` TBD) | Exact AKs | `VariantId`/`RestockedVariantId` NULL | `Cascade`/`Restrict` | Return & restock target | 3B | `OPEN — DISCOVERY REQUIRED` |

---

## 11. Attribute Storage Integrity (`RECOMMENDED — OWNER APPROVAL REQUIRED`)

- **Proposed strengthening over Phase 1.4:** Phase 1.4 described cross-table `DataType` equality as Domain/Application-enforced. This draft adds `AK(CatalogId, Id, Scope, DataType)` on `CatalogAttributeDefinitions` and references `(CatalogId, AttributeDefinitionId, Scope, DataType)` from `ProductAttributeValues` (`Scope CHECK = 1`) and `VariantAttributeValues` (`Scope CHECK = 2`), so SQL Server enforces **Scope + DataType consistency** directly without triggers.
- **Single-valued vs. multi-valued:** `IsMultiValued = 0` enforces uniqueness per `(ProductId|VariantId, AttributeDefinitionId)` (filtered UX); `IsMultiValued = 1` allows multiple distinct `EnumValueCode` rows (UX includes `EnumValueCode`).
- **Allowed Enum values:** Separate `CatalogAttributeEnumValues` table is **recommended** for controlled vocabulary & bilingual labels (`OPEN` whether to include in Stage 3A or validate via `ValidationRulesJson`).
- **Status:** **`RECOMMENDED — OWNER APPROVAL REQUIRED`** (does not alter accepted `ADR-019` D4).

---

## 12. Unit of Measure (UoM) & Quantity Model (`OPEN — OWNER APPROVAL REQUIRED`)

| Concept | Storage Location | Purpose |
|---|---|---|
| `NetContentValue` / `NetContentUnit` | `Products` (or `ProductVariants`) | Package content (e.g., `500 ml`, `1 kg`) |
| `SalesUnitCode` | `StoreListings` | Selling unit (`EA`, `kg`, `g`, `L`, `ml`) |
| `InventoryUnitCode` | `InventoryItems` (or `StoreListings`) | Stock-keeping unit |
| `ConversionFactor` | `decimal(18,6)` (separate from quantity!) | Converts `SalesUnit` → `InventoryUnit` |
| `UnitPriceBasis` | `StoreListings` | Display reference (e.g., `per 1 kg`, `per 100 ml`) |
| `QuantityPrecision` | `StoreListings` (`tinyint`: `0` for `EA`, `3` for `kg`/`L`) | Allowed fractional step |

- **Precision comparison:** `int` blocks variable-weight Grocery; **`decimal(18,3)`** (`RECOMMENDED`) supports `0.001 kg = 1 g` and `0.001 L = 1 ml` (max `~10^15`); `decimal(18,4)` adds unnecessary trailing digit. Keep **`decimal(19,4)` monetary precision strictly separate**. Rounding rules (`MidpointRounding.AwayFromZero` / banker's) must be explicit in Domain before Stage 3B.

---

## 13. SKU Registry Architecture (Grounded in Actual Trigger SQL)

### 13.1 Verified Current Implementation (`20261215123408` & `20261215135257`)
Verified directly from `AddProductSkuRegistry.cs`, `BackfillProductSkuRegistry.cs`, `ProductConfiguration.cs`, and `ProductVariantConfiguration.cs`:
- **Normalization expression:** `UPPER(LTRIM(RTRIM([Sku])))`; rows where `[Sku]` is `NULL` or `LEN(LTRIM(RTRIM([Sku]))) = 0` are ignored.
- **Trigger events:** `AFTER INSERT, UPDATE, DELETE` with `SET NOCOUNT ON;`.
- **Early-return condition:** `IF EXISTS (SELECT 1 FROM inserted) AND EXISTS (SELECT 1 FROM deleted) AND NOT UPDATE([Sku]) RETURN;`.
- **Multi-row update/delete behavior:** Deletes registry rows matching `deleted`, deletes registry rows matching `inserted` (by owner keys and `VariantId IS NULL` / `IS NOT NULL`), then inserts normalized non-empty SKUs from `inserted`. Duplicate normalized SKUs within a Store fail with SQL Server PK violation (`2627`) and roll back the statement transaction.
- **EF Core requirement:** `table.UseSqlOutputClause(false)` is required on both `Products` and `ProductVariants` because SQL Server disallows DML `OUTPUT` without `INTO` on tables with enabled triggers.
- **Migration `Down()` behavior:** `BackfillProductSkuRegistry.Down()` drops both triggers (`DROP TRIGGER IF EXISTS`) while retaining `ProductSkuRegistry` rows to avoid deleting live ownership data on rollback.

> **Critical Mutability Risk (Verified Finding):** Both existing triggers return early when `UPDATE([Sku])` is false. In C#, `Product.StoreId` and `ProductVariant.StoreId`/`ProductId` have `private set` with no public mutators — **however, there is NO SQL Server immutability trigger preventing direct SQL `UPDATE` of `StoreId` or `ProductId` independently of `Sku`**. If a direct SQL/bulk operation changed owner identity columns without touching `Sku`, the trigger would skip re-registration and leave stale rows in `ProductSkuRegistry`.

### 13.2 Target Model C Physical Alternatives (`RECOMMENDED — OWNER APPROVAL REQUIRED`)
Preserve existing triggers until an approved Stage 3B cutover. Target splits into two independent SKU namespaces:
- **`CatalogSkuRegistry`:** `CatalogId uniqueidentifier NOT NULL`, `NormalizedSku nvarchar(64) NOT NULL`, `ProductId uniqueidentifier NOT NULL`, `VariantId uniqueidentifier NULL`. `PK(CatalogId, NormalizedSku)`. Filtered `UX(CatalogId, ProductId) WHERE VariantId IS NULL`; Filtered `UX(CatalogId, VariantId) WHERE VariantId IS NOT NULL`. Composite FKs: `(CatalogId, ProductId) → Products`, `(CatalogId, ProductId, VariantId) → ProductVariants` (`ON DELETE CASCADE`).
- **`StoreSkuRegistry`:** `StoreId uniqueidentifier NOT NULL`, `NormalizedSku nvarchar(64) NOT NULL`, `StoreListingId uniqueidentifier NOT NULL`, `StoreVariantOfferId uniqueidentifier NULL`. `PK(StoreId, NormalizedSku)`. Filtered `UX(StoreId, StoreListingId) WHERE StoreVariantOfferId IS NULL`; Filtered `UX(StoreId, StoreVariantOfferId) WHERE StoreVariantOfferId IS NOT NULL`. Composite FKs: `(StoreId, StoreListingId) → StoreListings(StoreId, Id)`, `(StoreId, StoreListingId, StoreVariantOfferId) → StoreVariantOffers(StoreId, StoreListingId, Id)` (**dedicated `AK_SVO_Store_Listing_Id`, Option A** — chosen over Option B denormalizing `ProductId`/`VariantId` into `StoreSkuRegistry` to avoid redundant columns while keeping an exact principal candidate key; `ON DELETE CASCADE`).
- **Nullable Owner FKs vs. Polymorphic `OwnerType + OwnerId`:** Nullable owner FKs with filtered unique indexes are **preferred** because SQL Server enforces real referential integrity (`ON DELETE CASCADE` cleans orphaned SKUs). A polymorphic `OwnerType + OwnerId` loses FK enforcement and is **not recommended**.
- **Stage 3B trigger hardening:** Drop the `NOT UPDATE([Sku])` early return when owner columns (`CatalogId`, `ProductId`, `StoreId`, `StoreListingId`) are updated, or enforce immutability of ownership columns explicitly.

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
| `CatalogAttributeDefinitions` | `AK_CAD_Catalog_Id` | `(CatalogId, Id)` | — | Yes | AK | Principal candidate key supporting `FacetConfigurations` FK (`PROPOSED` / Stage 3A) |
| `CatalogAttributeDefinitions` | `AK_CAD_Catalog_Id_Scope_Type` / `UX_CAD_Catalog_Code` | `(CatalogId, Id, Scope, DataType)` / `(CatalogId, Code)` | — | Yes | AK/UX | Typed attr FK target & code uniqueness |
| `CatalogProductTypeAttributes` | `PK_CPTA` | `(CatalogId, CatalogProductTypeId, AttributeDefinitionId)` | — | Yes | PK | Authoring form load |
| `ProductAttributeValues` | `IX_PAV_Catalog_Attr_Enum` | `(CatalogId, AttributeDefinitionId, EnumValueCode, ProductId)` | `WHERE EnumValueCode IS NOT NULL` | No | Explicit | Enum facet filter (proposed) |
| `ProductAttributeValues` | `IX_PAV_Catalog_Attr_Dec` | `(CatalogId, AttributeDefinitionId, DecimalValue, ProductId)` | `WHERE DecimalValue IS NOT NULL` | No | Explicit | Numeric range filter (proposed) |
| `ProductAttributeValues` | `UX_PAV_SingleValue` | `(CatalogId, ProductId, AttributeDefinitionId)` | Single-valued attrs (app/design) | Yes | Filtered UX | Duplicate single-value prevention |
| `VariantAttributeValues` | `IX_VAV_Catalog_Attr_Enum` | `(CatalogId, AttributeDefinitionId, EnumValueCode, VariantId)` | `WHERE EnumValueCode IS NOT NULL` | No | Explicit | Variant-aware enum facet (proposed) |
| `VariantAttributeValues` | `IX_VAV_Catalog_Attr_Dec` | `(CatalogId, AttributeDefinitionId, DecimalValue, VariantId)` | `WHERE DecimalValue IS NOT NULL` | No | Explicit | Variant-aware numeric filter (proposed) |
| `StoreAttributeDefinitions` | `AK_SAD_Store_Id` / `UX_SAD_Store_Code` | `(StoreId, Id)` / `(StoreId, Code)` | — | Yes | AK/UX | Store-only attr FK target |
| `StoreListingAttributeValues` | `UX_SLAV_Store_Listing_Def` | `(StoreId, StoreListingId, StoreAttributeDefinitionId)` | — | Yes | UX | Store merchandising attrs |
| `ProductTaxonomies` | `UX_ProductTaxonomies_Code` | `(Code)` | — | Yes | UX | Taxonomy lookup |
| `Categories` | `AK_Categories_StoreId_Id` / `UX_Categories_StoreId_Slug` | `(StoreId, Id)` / `(StoreId, Slug)` | — | Yes | AK/UX | Existing category keys |
| `StoreListingCategories` | `PK_SLC` / `IX_SLC_Store_Cat_Listing` | `(StoreId, StoreListingId, CategoryId)` / `(StoreId, CategoryId, StoreListingId)` | — | Yes/No | PK/Explicit | Listing→Cat & Cat→Listing browse |
| `FacetConfigurations` | `IX_FacetConfigs_Store_Cat_Order` | `(StoreId, CategoryId, IsVisible, DisplayOrder)` | — | No | Explicit | Storefront filter sidebar load |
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
| `CustomerReturns.EligibleRefundAmount` & `CustomerReturnItems.UnitPrice` | `decimal(18,3)` vs `decimal(19,4)` on `Orders`/`OrderItems`/`Products` (`Currency.MaxSupportedMinorUnit = 4`) | **Confirmed monetary precision risk** | Could truncate 4-decimal currencies; audit existing rows before aligning to `decimal(19,4)`. |
| `CustomerReturns.CurrencyCode` | `nvarchar(8)` vs `char(3)` on `Orders`/`StoreSettings` | **Type/length divergence** | Verify no non-ISO values exist; align to `char(3)` if appropriate. |
| `StockCountLines.Sku` | `nvarchar(80)` vs `nvarchar(64)` on `Products`/`ProductVariants`/`OrderItems` | **Wider snapshot field (not confirmed defect)** | Intentional headroom or historical drift — confirm before narrowing (do NOT truncate existing snapshots). |

---

## 18. Reference Research & Official Citations (`2026-12-28`)

- **EF Core 10:** [What's New](https://learn.microsoft.com/en-us/ef/core/what-is-new/ef-core-10.0/whatsnew), [Keys & Alternate Keys](https://learn.microsoft.com/en-us/ef/core/modeling/keys?view=efcore-10.0), [Foreign & Principal Keys](https://learn.microsoft.com/en-us/ef/core/modeling/relationships/foreign-and-principal-keys?view=efcore-10.0), [Indexes](https://learn.microsoft.com/en-us/ef/core/modeling/indexes?view=efcore-10.0), [Concurrency](https://learn.microsoft.com/en-us/ef/core/saving/concurrency?view=efcore-10.0).
- **SQL Server:** [CREATE TABLE (CHECK limits)](https://learn.microsoft.com/en-us/sql/t-sql/statements/create-table-transact-sql), [Foreign Key Relationships](https://learn.microsoft.com/en-us/sql/relational-databases/tables/create-foreign-key-relationships?view=sql-server-ver17), [Filtered Indexes](https://learn.microsoft.com/en-us/sql/relational-databases/indexes/create-filtered-indexes?view=sql-server-ver17), [JSON Data & Indexes](https://learn.microsoft.com/en-us/sql/t-sql/statements/create-json-index-transact-sql), [decimal and numeric](https://learn.microsoft.com/en-us/sql/t-sql/data-types/decimal-and-numeric-transact-sql?view=sql-server-ver17), [Transaction Locking](https://learn.microsoft.com/en-us/sql/relational-databases/sql-server-transaction-locking-and-row-versioning-guide?view=sql-server-ver17).
- **Commerce platforms:** [commercetools Product Types](https://docs.commercetools.com/api/projects/productTypes), [commercetools Product Selections](https://docs.commercetools.com/api/projects/product-selections), [Shopify ProductVariant](https://shopify.dev/docs/api/admin-graphql/latest/objects/ProductVariant), [Saleor Product Overview](https://docs.saleor.io/docs/3.x/developer/products/overview), [Vendure Products & Facets](https://docs.vendure.io/guides/core-concepts/products/), [Medusa Product Module](https://docs.medusajs.com/resources/commerce-modules/product), [BigCommerce Variants vs Modifiers](https://developer.bigcommerce.com/docs/store-operations/catalog).

---

## 19. Final Architecture Decision Register

| ID | Decision / Fact | Status |
|---|---|---|
| DB-01 | Model C ownership, `StoreCatalog` exclusive Default (2 filtered UX), Option A `InventoryItems` | `ACCEPTED ADR` (`ADR-019` D1–D6) |
| DB-02 | Current schema counts (`49` tables, `76` FKs, `45` composite, `64` checks, `2` triggers, `53` migrations) | `CURRENT IMPLEMENTATION FACT` |
| DB-03 | `CustomerReturns` `decimal(18,3)` & `nvarchar(8)` divergence | `CURRENT IMPLEMENTATION FACT` / Remediation `RECOMMENDATION` |
| DB-04 | `StockCountLines.Sku` `nvarchar(80)` wider snapshot field | `CURRENT IMPLEMENTATION FACT` (not confirmed defect) |
| DB-05 | `CatalogProductTypes` (`AK(CatalogId, Id)`) mandatory per `Product` incl. `General` | `RECOMMENDATION` / `OWNER APPROVAL REQUIRED` |
| DB-06 | Hybrid Typed Relational attributes + `AK(CatalogId, Id, Scope, DataType)` strengthening | `RECOMMENDATION` / `OWNER APPROVAL REQUIRED` |
| DB-07 | Separate `FacetConfigurations` + variant-aware offer-level filtering | `RECOMMENDATION` / `OWNER APPROVAL REQUIRED` |
| DB-08 | `ProductTaxonomies` neutral internal tree | `RECOMMENDATION` / `OWNER APPROVAL REQUIRED` |
| DB-09 | Shared Default Catalog within `MerchantAccount` | `ADR AMENDMENT REQUIRED` |
| DB-10 | `UoM` + `decimal(18,3)` quantity precision vs `int` packaged-only | `OPEN` / `OWNER APPROVAL REQUIRED` |
| DB-11 | `CatalogSkuRegistry` + `StoreSkuRegistry` trigger-backed split | `RECOMMENDATION` / `OWNER APPROVAL REQUIRED` |
| DB-12 | `F-02`, `F-03`, `F-04` | `OPEN` |
| DB-13 | `SalesChannels`, `StockLocations`, `Regions/Markets`, `ProductGroups`, `ProductModifiers`, `Collections`, `StoreExperienceConfigurations` | `DEFERRED` |
| DB-14 | Pure JSON for filterable/integrity-sensitive facts; per-vertical DB schemas; generic rule engine | `REJECTED` |

---

## 20. Open / Intentionally Unresolved Contracts & Next Steps

- **Stage 3B discovery required (`OPEN — DISCOVERY REQUIRED`):** `ProductOptions`, `ProductOptionValues`, `ProductVariantOptionValues`, `ProductImages → MediaAssets`, and `CustomerReturnItems.RestockedVariantId`.
- **Open owner decisions:** `DB-05`–`DB-12`, `Manufacturer` (string vs entity), `CatalogAttributeEnumValues` table vs `ValidationRulesJson`, and SQL Server 2022 vs 2025 minimum version.
- **Unverified:** Live SQL Server schema parity & `AspNetUsers` duplicate-email collision count.
- **Governance:** **`M0 = HOLD`**, **`M1 = BLOCKED`**, **`PRODUCTION_READINESS = BLOCKED`**. Completion of Phase 2.0.3 does **not** authorize migrations, DDL, or implementation.
