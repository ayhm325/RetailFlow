# ADR-018 — Implementation & Migration Roadmap (Harmonized)

**Status:** **`ADR-018 ACCEPTED (2026-12-27; AMENDED IN D6–D12 BY ACCEPTED ADR-019); M0-OP4 = CLOSED; PLANNING ARTIFACT ONLY`** *(no migrations or implementation authorized; `M0 = HOLD`, `M1 = BLOCKED`, `PRODUCTION_READINESS = BLOCKED`)*
**Updated:** `2026-12-28` *(Phase 1.4/1.4.1 documentation alignment at `main` @ `dcedfe40c5f0656a5e61fe27f29702c6c612fb42`; structural keys & FKs live in [ADR-018-Target-Domain-Model.md](./ADR-018-Target-Domain-Model.md))*
**Historical Evidence Baseline (Backend/Schema):** `b8a091b` — EF Core `10.0.16`, `48` EF tables, `76` FKs, **`44` true composite FKs** (`22` Product/Variant/Option), `2` `ProductSkuRegistry` triggers, `49` migrations *(historical snapshot; not current `main` counts)*.

> **Overall complexity warning:** Do **not** describe the full migration as Low–Medium. **Stage 2 is `MEDIUM–HIGH / TIER 3`** and **Stage 3B is `HIGH` risk** requiring expand-and-contract, parity checks, and rollback evidence.

> **Baseline qualification (2026-12-24; revalidated 2026-12-26):** The `b8a091b` schema counts in this roadmap are historical evidence, not a verified count of current `main` or any live database. The earlier `f129f0b0fd90138ebac63e2f703b26cd486ec61d` snapshot had 42 DbSet declarations and 49 model-snapshot `ToTable` mappings. Revalidation at `main` @ `3701477e25f9d0f505e8caa7f61c7acc06350fb1` (`2026-12-26`) confirmed **42 `DbSet<T>` declarations**, **49 unique `ToTable` mappings**, **52 migration classes**, **76 `HasForeignKey` calls (45 composite)**, **2 `ProductSkuRegistry` triggers**, **0 `HasQueryFilter` usages**, and raw SQL/bulk/ADO.NET counts (excluding `Migrations/`) of **1 `FromSqlInterpolated`, 10 `ExecuteSqlInterpolated`, 3 `ExecuteSqlRaw`, 6 `GetDbConnection`, 17 `ExecuteUpdateAsync`, and 19 `ExecuteDeleteAsync`**. Live-database parity remains **NOT VERIFIED** and must be audited with authorization before any M1 brief. Stage definitions below remain proposed planning only; they do not authorize execution. Owner-approved clarifications to original ADR-018 Decisions 2 and 5 are reflected in the Stage 3A profile work and the separate deferred ProductGroup work package below. See [Post-ADR-019 M0-OP4 Review](./ADR-018-Post-ADR019-Architecture-Review.md) and [M0-OP4-Final-Acceptance-Readiness.md](./M0-OP4-Final-Acceptance-Readiness.md).


---

## Stage 1 — Merchant Foundation *(Risk: Low–Medium)*
- **Scope:** Create `MerchantAccounts` (`PK(Id)`), add `Stores.MerchantAccountId` (backfill 1 default account per existing `Store`), introduce `AK_Stores_MerchantAccountId_Id`.
- **Constraints:** No changes to `Product`, `Order`, `Inventory`, or existing `44` composite FKs.
- **Exit Criteria:** Backfill verified on restored DB copy; existing single-store behavior intact.

## Stage 2 — Identity & Tenant Isolation *(Risk: **MEDIUM–HIGH / TIER 3**)*
- **Reason:** Changes Identity, Authentication, Authorization, Membership, session handling, and tenant isolation boundaries.
- **Scope:**
  - Read-only `AspNetUsers` duplicate-email collision audit *(never auto-merge; collisions flagged `MANUAL_RECONCILIATION_REQUIRED`)*.
  - Introduce `MerchantAccountMemberships` (`AK(MerchantAccountId, Id)`) & `StoreMemberships` (composite FKs to valid parent membership + same-`MerchantAccount` `Store`; `UserId` derived from parent; **parent revocation enforced at runtime/auth, NOT by SQL FK**). Separate `StoreCustomerProfile` from Merchant Staff membership.
  - Roles: `MerchantAccount Owner`, `MerchantAccount Admin` *(not unlimited Owner privileges)*, `Store Manager`, `Store Staff`, `PlatformAdmin`.
  - Expand/replace `CK_MerchantInvitations_Role = 2` check constraint.
  - Replace single `store_id` claim filter (`TenantClaimMatchEndpointFilter`) with resource-based membership authorization.
  - Add EF Core `HasQueryFilter` + `SaveChanges` validation as **defense-in-depth only** *(not complete security boundaries)*.
  - Audit all `1` `FromSqlInterpolated` / `7` `ExecuteSql*` / `6` `GetDbConnection()` sites plus any `ExecuteUpdate`/`ExecuteDelete` paths.
- **Acceptance Criteria (OWASP 2-merchant, multi-store regression suite):**
  - Cross-Merchant denial; cross-Store denial; membership revocation (immediate denial); nested resource auth.
  - Raw SQL / ADO.NET isolation; `ExecuteUpdate`/`ExecuteDelete` tenant predicates; Global Query Filter bypass-path review (`.IgnoreQueryFilters()`).
  - Background jobs/outbox explicit tenant payload & fail-closed checks; exports/reporting isolation.
  - Existing Customer behavior preserved; invitation authorization enforced across roles.

## Stage 3A — Catalog Foundation *(Risk: Medium — Additive Only)*
- **Persistent mapping mechanism selected:** **Explicit additive mapping tables** *(chosen over nullable shadow columns on hot `Products`/`ProductVariants`/`Brands` tables to preserve existing tables untouched, simplify rollback, and prevent partial-state pollution)*.
  1. Seed `CommerceVerticals` with the neutral `General Retail` fallback and supported sector definitions. Create `StoreSupportedVerticals` (`PK(StoreId, VerticalId)`), one-to-one `StoreVerticalProfiles` (`PK(StoreId)`), `Catalogs` (`AK(MerchantAccountId, Id)`), `StoreCatalogs` (`PK(MerchantAccountId, StoreId, CatalogId)`, **`IsDefault bit NOT NULL DEFAULT (0)`**, **`UX_StoreCatalogs_StoreId_IsDefault WHERE IsDefault = 1`**, AND **`UX_StoreCatalogs_MerchantAccountId_CatalogId_IsDefault WHERE IsDefault = 1`**), `MediaAssets`, and `CatalogAttributeDefinitions` / `StoreAttributeDefinitions`.
  2. Backfill one `StoreVerticalProfile` per existing `Store` using the neutral `General Retail` fallback and `SelectionStatus = NeedsSelection`; seed the matching `(StoreId, GeneralRetailVerticalId)` row in `StoreSupportedVerticals`. Do not infer a merchant's chosen vertical from Store name, slug, category, or sample products. New Store onboarding must record an explicit vertical choice and create a `Selected` profile. In both cases, the profile's effective `PrimaryVerticalId` must exist in that Store's `StoreSupportedVerticals` allow-list.
  3. Create one default **`Catalog`** per existing `Store`, with `Catalog.PrimaryVerticalId` matching the effective `StoreVerticalProfile.PrimaryVerticalId` (the neutral fallback for legacy Stores until explicitly selected). The Default Catalog remains separate from any additional supported Catalogs.
  4. **Attach `StoreCatalogs` (`IsDefault = 1`) FIRST** for each existing `(MerchantAccountId, StoreId, DefaultCatalogId)` — required before `CatalogProductMappings` rows can satisfy FK `(MerchantAccountId, StoreId, CatalogId) → StoreCatalogs(MerchantAccountId, StoreId, CatalogId)`. *(Provisioning/activation transactions guarantee every active `Store` has **exactly one** Default `Catalog`; the Store profile, Default Catalog, and allow-list invariants are validated in one transaction. Cross-Store default transfer locks both `Stores` rows in deterministic `Id` order and rolls back cleanly on failure. Neither filtered index alone guarantees existence. See Target Domain Model for all **12** required default-Catalog tests plus vertical-profile compatibility tests.)*
  5. Create **`CatalogProductMappings`** (`ProductId` PK/UNIQUE, `CatalogId`, `MerchantAccountId`, `StoreId` — deterministic 1:1 backfill per existing `Product`, preserving existing `Product.Id`; **never** auto-merge similar products across Stores).
  6. Create **`CatalogVariantMappings`** (`VariantId` PK/UNIQUE, `ProductId`, `CatalogId` — inherits & validates parent `Product`'s `CatalogId`; preserving existing `ProductVariant.Id`).
  7. Create **`MerchantBrandMappings`** (`SourceBrandId` PK/UNIQUE, `SourceStoreId`, `MerchantAccountId`, `TargetBrandId` — Stage 3A enforces source ownership via `(SourceStoreId, SourceBrandId) → Brands(StoreId, Id)` + `(MerchantAccountId, SourceStoreId) → Stores(MerchantAccountId, Id)`. **Target FK `(MerchantAccountId, TargetBrandId) → Brands(MerchantAccountId, Id)` is deferred to Stage 3B** when `Brands.MerchantAccountId` and `AK_Brands_MerchantAccountId_Id` exist; during Stage 3A `TargetBrandId` is validated by pre-cutover reconciliation. Zero silent name-based merges; N:1 consolidation requires explicit owner approval).
- **Reconciliation & preservation gates:**
  - Report any incomplete, missing, or conflicting mapping rows before proceeding.
  - Reconcile exact row counts (`Products == CatalogProductMappings`, `ProductVariants == CatalogVariantMappings`, `Brands == MerchantBrandMappings`) and parent/variant `CatalogId` agreement.
  - All **`44` true composite FKs** and both **`ProductSkuRegistry` triggers** remain **100% untouched** during Stage 3A.

## Stage 3B — Catalog Selling Identity Cutover *(Risk: **HIGH** — Separate Work Package)*
- **Exact expand-and-contract materialization sequence (preserving existing `Product.Id` and `ProductVariant.Id`):**
  1. Add target ownership columns (`MerchantAccountId`, `CatalogId`) to `Products` and (`CatalogId`) to `ProductVariants` *(initially nullable)*.
  2. Backfill `Products` from `CatalogProductMappings` (`ProductId` PK).
  3. Backfill `ProductVariants` from `CatalogVariantMappings` (`VariantId` PK).
  4. Validate parent `Product` and `ProductVariant` `CatalogId` agreement (`0` mismatches).
  5. **`Brands` 9-step expand-and-contract migration (enables deferred `MerchantBrandMappings` target FK):**
     - (5a) Add nullable `Brands.MerchantAccountId`.
     - (5b) Keep existing `Brands.StoreId` and legacy `AK_Brands_StoreId_Id` during transition.
     - (5c) Backfill `Brands.MerchantAccountId` from the owning Store via `Stores.MerchantAccountId`.
     - (5d) Reconcile every `Brand` and every `MerchantBrandMappings` row.
     - (5e) Resolve approved canonical Brand targets without silent name-based merges.
     - (5f) Verify zero missing or cross-Merchant mappings.
     - (5g) Create `AK_Brands_MerchantAccountId_Id` (`(MerchantAccountId, Id)`).
     - (5h) Add the **deferred target FK** `(MerchantAccountId, TargetBrandId) → Brands(MerchantAccountId, Id)` on `MerchantBrandMappings` *(valid here, NOT before)* and update `Product` Brand references.
     - (5i) Retain legacy `Brands.StoreId` relationships until all dependent references and rollback conditions are satisfied.
  6. Reconcile exact row counts and ownership (`0` NULLs remaining in target columns).
  7. Introduce required alternate keys (`AK_Products_CatalogId_Id`, `AK_Products_MerchantId_CatalogId_Id`, `AK_ProductVariants_CatalogId_ProductId_Id`, `AK_Brands_MerchantAccountId_Id`, `AK_MediaAssets_MerchantAccountId_Id`) and `NOT NULL` constraints + composite FKs.
  8. Create `StoreListings`, `StoreVariantOffers` (+ AKs from Target Domain Model Section 3), `StoreListingCategories`, `ProductMedia`, `ProductVariantMedia` *(carrying `MerchantAccountId` + FK to `Products` proving same-merchant ownership)*, `StoreListingMedia`, `ProductAttributeValues`, `VariantAttributeValues`, `StoreListingAttributeValues`; backfill 1:1 from Stage 3A mappings; enforce **`CompareAtPriceMode = InheritListing | Override | None`**.
  9. Redesign/replace `TR_Products_ProductSkuRegistry` & `TR_ProductVariants_ProductSkuRegistry` triggers per **approved D4** SKU policy (`Catalog SKU` unique across SKU-bearing `Product` + `ProductVariant` within `Catalog`; `Store SKU` unique across `StoreListings` + `StoreVariantOffers` within `Store`; optional `GTIN` & `MPN` kept distinct); keep existing `StoreId` relationships and legacy FKs until cutover parity is proven. *(Optional same-`MerchantAccount` Catalog sharing is enabled only via explicit `StoreCatalog` attachment + explicit `StoreListings` — never auto-publish.)*
  - **Transitional mapping retirement:** `CatalogProductMappings`, `CatalogVariantMappings`, and `MerchantBrandMappings` are **transitional** (not permanent); retire/archive them only **after** Stage 3B cutover acceptance and rollback window closure.
- **Operational dependency migration (expand → backfill → dual-read/parity → contract):**
  - **Sellable Identity & Concurrency Protocol (Current-State vs Historical):** Enforce Target Domain Model Section 2.1 (`UPDLOCK, HOLDLOCK` on parent `StoreListings` row for listing conversion, offer creation/retirement, and simple-vs-variant mutations). **`InventoryItems` / `CartItems`** enforce current-state rules (active cart items **must not** be silently reinterpreted as variants when first offer is added). **`StoreVariantOffer` retirement** is logical (no hard delete while dependent `Inventory`/`Cart`/`Order`/`Adjustment`/`StockCount` rows exist; retired offers blocked from new checkout/carts; explicit reconciliation/transfer before retirement). **`OrderItems` / `InventoryAdjustments` / `StockCountLines`** follow historical-fact rules (target: completed `InventoryAdjustments` corrected via compensating adjustment, not rewritten; DB immutability NOT claimed without verified mechanism; Stage 3B defines & tests protection against retroactive `UPDATE`/`DELETE` on completed adjustments).
  - **`InventoryItems`, `CartItems`, `InventoryAdjustments`, `StockCountLines`:** Reference `StoreListings(StoreId, Id, ProductId)` / `StoreVariantOffers(StoreId, StoreListingId, Id, ProductId, VariantId)` where `ProductId`/`VariantId` are retained (or omit duplicates where derived).
  - **`CustomerSavedProducts`:** Switch to `(StoreId, StoreListingId)`.
  - **`OrderItems` (Combined A+B):** Keep `StoreId`; add `CatalogId` + `StoreListingId` + nullable `StoreVariantOfferId`; retain legacy `ProductId`/`VariantId` FKs & snapshots until full parity is proven. *(Current `private set` does **not** guarantee DB immutability; no SQL immutability trigger exists today.)*
  - **Stage 3B implementation-discovery required:** `CustomerReturnItems.RestockedVariantId`, `ProductOptions`, `ProductOptionValues`, `ProductVariantOptionValues`, and `ProductImages → MediaAssets` migration contracts.
- **Exit Criteria (before dropping any legacy FK):** Verified positive/negative identity tests, **all 12 default-Catalog ownership & transfer tests** (incl. non-default sharing, cross-`MerchantAccount` rejection, atomic transfer/rollback, shared canonical update isolation), **historical-preservation tests** (`OrderItems`/`InventoryAdjustments`/`StockCountLines` intact post-conversion), **completed `InventoryAdjustment` retroactive `UPDATE`/`DELETE` protection test**, **retired-offer checkout/cart rejection test**, active `CartItem` non-silent-reinterpretation test, concurrent simple-inventory vs first-offer/retirement race tests, return/refund & `RestockedVariantId` resolution, exact row-count & FK integrity checks, documented rollback plan, and full application read/write compatibility.

## Stage 4 — Deferred Commerce Capabilities *(D6 `APPROVED` — Deferred; Separate Future Work Packages)*
- **`SalesChannel` (where/how a Store sells):** Web storefront, mobile, POS, marketplace publication, channel-specific pricing, & API-key/channel authorization *(initially `1:N` per `Store`)*.
- **`StockLocation` (where a Store holds stock):** Warehouse, branch, showroom, fulfillment location *(initially `1:N` per `Store`; cross-Store shared inventory deferred)*.
- **Mandatory coordinated Stage 4 design:** Inventory levels, reservations, transfers, fulfillment, returns, stock counting, reconciliation, channel-to-location availability/fulfillment eligibility, channel publication/pricing, and API-key/channel auth.
- **`Region / Market` (Deferred Store-scoped commercial capability — NOT a Tenant):** Country, currency, language, tax, shipping, and commercial market rules *(future work package; not an expansion of `D1–D6`)*.
- **Advanced Multi-Tenant Operations:** Tenant provisioning/offboarding, billing/quotas, optional SQL Server RLS evaluation, optional dedicated DB tier.


## Separate Future Work Package — Storefront Product Groups *(Original ADR-018 Decision 5 clarification approved 2026-12-24)*

- Retain `ProductGroup` as an optional Store-scoped storefront presentation grouping of distinct related Products that are not variants of one Product.
- When a concrete storefront use case is approved, create `ProductGroups` and `ProductGroupMembers` with composite `(StoreId, ...)` keys. `ProductGroupMembers` must reference `(StoreId, StoreListingId)` so a group can include only sellable listings belonging to the same Store; members may come from different Catalogs attached to that Store.
- Keep `ProductGroup` distinct from `ProductVariant` (sellable option combination), `ProductCollection` (merchandising collection), and sale Bundles/Kits (which have their own pricing, inventory, and order semantics).
- Defer physical schema, API, admin UI, storefront UI, and tests until a separate requirements brief is approved after Stage 3B. This work package is **not** part of the first Model C migration and does not authorize implementation.

---

## Governance Gate & M1 Entry Conditions
- `M0 = HOLD` | `M0-OP4 = CLOSED` *(accepted `ADR-018` package on `2026-12-27`, amended in D6–D12 by accepted `ADR-019`)* | `M1 = BLOCKED` | `PRODUCTION_READINESS = BLOCKED` | `M0-OP3 = OWNER_APPROVED_LOCAL_ONLY` *(does NOT establish Production Readiness)*.
- **Phase 1.4 & DB-05–DB-12 Documentation Alignment (`2026-12-28`):** Owner-approved target design decisions **`DB-05` through `DB-12`** (`2026-12-28`; recorded in [ADR-018-Owner-Decision-Proposal.md](./ADR-018-Owner-Decision-Proposal.md) and [Model-C-Database-Architecture-Design-Draft.md](../05-data/Model-C-Database-Architecture-Design-Draft.md)) translate into the following future stage dependencies (NO implementation or migrations are authorized):
  - **Stage 3A additions:** `StoreVerticalProfile`/Default Catalog atomic Draft Store provisioning (`F-03`, incl. legacy `General Retail` + `NeedsSelection` fallback); `CatalogProductTypes` + `General` fallback seeding (`DB-05`); `CatalogAttributeDefinitions` + `CatalogAttributeEnumValues` relational enum foundation (`DB-06`); `TaxonomySchemes`/`TaxonomyReleases`/`TaxonomyNodes`/`TaxonomyNodeTranslations` platform tables (`DB-08`); preserve `ADR-019` D3 exclusive Default Catalog (`DB-09`); preserve existing `ProductSkuRegistry` triggers untouched (`DB-11`).
  - **Stage 3B additions:** `Products`/`ProductVariants` ownership backfill followed by **`F-02` set-based `AFTER UPDATE` immutability trigger** (never installed before backfill); dual `CatalogSkuRegistry` + `StoreSkuRegistry` cutover with 4 source-table set-based triggers (`DB-11`); `FacetConfigurations` Store/Category override model (`DB-07`); `ProductClassifications` pinned to exact Scheme/Release/Node (`DB-08`); unified **`decimal(18,6)`** quantity precision, **`decimal(18,8)`** `ConversionFactor`, `OrderQuantityIncrement decimal(18,6)`, and UN/CEFACT Rec 20 units (`DB-10`); **`F-04` `OrderItems` Combined A+B cutover**, purchase-time snapshot backfill (never fabricating missing facts; report unresolved rows and block legacy FK removal), `OrderItemSelectedOptions`/`OrderItemDiscountAllocations`, set-based snapshot immutability triggers (`UseSqlOutputClause(false)` on trigger-enabled tables only), return/refund reconciliation, FK parity validation, and recovery/rollback evidence.
- **M1 cannot start until:** (1) `M0` is formally approved `GO`, (2) remaining Stage 3B discovery & open technical items (`ProductOptions`/`Values`/`ProductImages`/`RestockedVariantId`, `Manufacturer` scope, duplicate-email audit policy) are closed, (3) implementation-specific brief is approved, and (4) recovery/rollback evidence is available. *(`DB-05`–`DB-12` are owner-approved at design level only; implementation validation remains pending.)*
