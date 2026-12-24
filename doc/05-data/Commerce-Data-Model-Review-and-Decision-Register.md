# Commerce Data Model Review and Decision Register

**Review status:** Conditional design approval recommended — physical schema and migrations not approved  
**Date:** 2026-12-22  
**Code baseline reviewed:** `main` @ `ce338fb0049fae4b23415cc2e7b98248319735b8`  
**Design branch:** `docs/reference-architecture-target-erd`  
**Related documents:**
- [Commerce Reference Architecture Study](../02-architecture/Commerce-Reference-Architecture-Study.md)
- [Target Data Model and ERD](./Target-Data-Model-and-ERD.md)
- [ADR-018](../02-architecture/adr/ADR-018-Multi-Vertical-Commerce-Core-and-Catalog.md)

> **Historical review notice (2026-12-24):** This review's Store-as-commercial-tenant and deferred MerchantAccount recommendations are pre-ADR-019 conclusions. They are superseded by accepted ADR-019 D1–D6 where conflicting. The code observations and non-conflicting catalog/integrity findings remain historical evidence and must be revalidated before reuse. This file is not the current Model C target or an M1 migration authority. See [ADR-018-Target-Domain-Model.md](../00-governance/ADR-018-Target-Domain-Model.md) and [Post-ADR-019 M0-OP4 Review](../00-governance/ADR-018-Post-ADR019-Architecture-Review.md).

> **Historical review notice (2026-12-24):** This review's Store-as-commercial-tenant and deferred MerchantAccount recommendations are pre-ADR-019 conclusions. They are superseded by accepted ADR-019 D1–D6 where conflicting. The code observations and non-conflicting catalog/integrity findings remain historical evidence and must be revalidated before reuse. This file is not the current Model C target or an M1 migration authority. See [ADR-018-Target-Domain-Model.md](../00-governance/ADR-018-Target-Domain-Model.md) and [Post-ADR-019 M0-OP4 Review](../00-governance/ADR-018-Post-ADR019-Architecture-Review.md).

## 1. Executive review verdict

The proposed direction is sound, but the first ERD draft needs several precision changes before it can become a physical SQL Server schema.

The review recommends:

1. Keep **Store as the current tenant/isolation boundary**. Defer MerchantOrganization/MerchantAccount and cross-store memberships.
2. Keep `StoreType` as Physical / OnlineOnly. Introduce `PrimaryVertical` separately.
3. Keep the existing `Product.CategoryId` as the required primary category. Add optional secondary category assignments only if the multi-category use case is required.
4. Separate global platform templates from actual store-owned Attribute Definitions. All product/variant attribute values must reference a Store-scoped definition.
5. Replace text-only variant option selections with references to controlled ProductOptionValue rows, while preserving the existing text and combination key during an expand-and-contract migration.
6. Keep simple products simple. Do not create synthetic default variants.
7. Add explicit variant compare-at semantics before promising independent per-variant sales pricing.
8. Keep media assets separate from Product/Variant associations.
9. Defer multi-location inventory until the entire reservation, returns, adjustment, and stock-count lifecycle can be migrated together.
10. Do not begin an EF Core migration until the owner approves the logical model and the M0 data/backup assessment is complete.

This is conditional approval of the architecture direction only. It is not approval to change the database or application code.

## 2. Source-of-truth findings from current code

The observations below were verified in the repository at the baseline SHA shown above.

| Concern | Verified current implementation | Consequence for target design |
|---|---|---|
| Store ownership | `RetailFlowIdentityUser.StoreId` is nullable and identifies the merchant user's store; Platform users may have no StoreId. Merchant invitations are created for a specific StoreId. | Current merchant membership is one-store scoped. Store is the practical tenant boundary today. |
| StoreType | `StoreType` has exactly `Physical = 1` and `OnlineOnly = 2`; StoreSettings uses it to validate pickup and public address. | Never overload StoreType with Electronics, Fashion, Grocery, or other verticals. |
| Store creation | `PlatformStoreService.CreateStoreAsync` creates Store and StoreSettings. The command has no PrimaryVertical selection/profile today. | The onboarding command/API must gain an explicit vertical selection when the vertical foundation is implemented. Do not infer vertical from Store name or slug. |
| Product category | `Product.CategoryId` is required, with a composite FK to `Categories(StoreId, Id)`. Public and merchant catalog queries use the single CategoryId. | Keep it as the canonical primary category during the first evolution. Do not replace it with a many-to-many table in one migration. |
| Product attributes | `ProductSpecification` stores `GroupName`, `Name`, and `Value` as bounded text. | Keep it as legacy/display data and migrate values selectively. It is not yet a typed attribute engine. |
| Product options | `ProductOption` is scoped by StoreId + ProductId and contains Name, NormalizedName, and SortOrder. It does not own a reusable set of option values. | Add ProductOptionValue as an explicit allowed value set. Keep the current option identity until backfill is proven. |
| Variant selections | `ProductVariantOptionValue` stores OptionId and free text Value/NormalizedValue. The variant combination key is derived from option names and values. | The target must use stable option-value identities so label changes do not change variant identity. Preserve old values as legacy snapshots through migration. |
| Variant pricing | `ProductVariant.Price` is nullable and inherits Product.Price when null. Product has CompareAtPrice; ProductVariant has no CompareAtPrice. The current `OnSale` filter/Discount sort only recognizes parent compare-at pricing when active variants have no price overrides. | Define explicit per-variant compare-at inheritance/override behavior and update the storefront DTO, OnSale filter, Discount sort, facets, and tests together. |
| SKU uniqueness | Product and Variant SKU uniqueness is coordinated through `ProductSkuRegistry` and SQL triggers. | Preserve this cross-entity uniqueness mechanism or replace it only with an equivalently enforced database constraint and regression coverage. |
| Product images | `ProductImage` is Store/Product scoped and stores a URL, AltText, and SortOrder. No variant image association exists. | Migrate additively to MediaAsset + ProductMedia + ProductVariantMedia. Keep current URL rows until the gallery cutover is verified. |
| Inventory | `InventoryItem.ProductId` is required; `VariantId` is nullable. Null VariantId means simple-product stock; non-null identifies a variant belonging to the same Product. Filtered unique indexes distinguish those cases. | Preserve this existing identity rule. Do not model it as a nullable ProductId/VariantId pair where exactly one can be set. |
| Operational inventory dependencies | Cart, OrderItem, InventoryAdjustment, CustomerReturnItem, and StockCountLine all carry ProductId and optional VariantId. | Multi-location balances touch several operational workflows and cannot be a narrow catalog-only migration. |
| Catalog filters | `PublicCatalogQueryService` uses fixed specification filters for CPU brand, GPU brand, RAM capacity/type, and SSD capacity. | These are electronics-specific implementation details; move them to category/attribute configuration through a compatibility period. |
| Storefront theme | Storefront identity/theme behavior still includes NexaCore-specific detection in frontend code. | Move theme selection to explicit configuration, not tenant name or slug. |

### Primary code evidence

- [RetailFlowIdentityUser.cs](https://github.com/ayhm325/RetailFlow/blob/ce338fb0049fae4b23415cc2e7b98248319735b8/src/RetailFlow.Infrastructure/Identity/RetailFlowIdentityUser.cs)
- [PlatformStoreService.cs](https://github.com/ayhm325/RetailFlow/blob/ce338fb0049fae4b23415cc2e7b98248319735b8/src/RetailFlow.Infrastructure/Stores/PlatformStoreService.cs)
- [StoreType.cs](https://github.com/ayhm325/RetailFlow/blob/ce338fb0049fae4b23415cc2e7b98248319735b8/src/RetailFlow.Domain/Stores/StoreType.cs)
- [StoreSettings.cs](https://github.com/ayhm325/RetailFlow/blob/ce338fb0049fae4b23415cc2e7b98248319735b8/src/RetailFlow.Domain/Stores/StoreSettings.cs)
- [Product.cs](https://github.com/ayhm325/RetailFlow/blob/ce338fb0049fae4b23415cc2e7b98248319735b8/src/RetailFlow.Domain/Catalog/Product.cs)
- [ProductVariant.cs](https://github.com/ayhm325/RetailFlow/blob/ce338fb0049fae4b23415cc2e7b98248319735b8/src/RetailFlow.Domain/Catalog/ProductVariant.cs)
- [CategoryConfiguration.cs](https://github.com/ayhm325/RetailFlow/blob/ce338fb0049fae4b23415cc2e7b98248319735b8/src/RetailFlow.Infrastructure/Persistence/Configurations/CategoryConfiguration.cs)
- [ProductConfiguration.cs](https://github.com/ayhm325/RetailFlow/blob/ce338fb0049fae4b23415cc2e7b98248319735b8/src/RetailFlow.Infrastructure/Persistence/Configurations/ProductConfiguration.cs)
- [ProductVariantConfiguration.cs](https://github.com/ayhm325/RetailFlow/blob/ce338fb0049fae4b23415cc2e7b98248319735b8/src/RetailFlow.Infrastructure/Persistence/Configurations/ProductVariantConfiguration.cs)
- [InventoryItemConfiguration.cs](https://github.com/ayhm325/RetailFlow/blob/ce338fb0049fae4b23415cc2e7b98248319735b8/src/RetailFlow.Infrastructure/Persistence/Configurations/InventoryItemConfiguration.cs)
- [PublicCatalogQueryService.cs](https://github.com/ayhm325/RetailFlow/blob/ce338fb0049fae4b23415cc2e7b98248319735b8/src/RetailFlow.Infrastructure/Catalog/PublicCatalogQueryService.cs)
- [RetailFlowDbContext.cs](https://github.com/ayhm325/RetailFlow/blob/ce338fb0049fae4b23415cc2e7b98248319735b8/src/RetailFlow.Infrastructure/Persistence/RetailFlowDbContext.cs)

## 2.1 Latest main delta after the initial code inspection

The initial source inspection for this review used `main` @ `0bab05785b023bc61ba203d3b2c6788e58c42a73`. Before this review branch was finalized, `main` advanced to `ce338fb0049fae4b23415cc2e7b98248319735b8` through the three-commit PR #109 merge. That delta is limited to:
- `ElectronicsCatalogDefaults` is now explicitly optional and additive-only.
- `PlatformStoreService.CreateStoreAsync` intentionally leaves a new store blank; it does not invoke the electronics seed helper.
- Existing category customizations are no longer overwritten by `AddMissing`.
- Slug normalization handles periods such as the `G.SKILL` brand.
- `ElectronicsCatalogDefaultsTests` verifies blank-store creation and no overwrite on a second template invocation.

This reinforces D-03/D-05: vertical choice and template provisioning must be explicit. It does not alter the reviewed Store/Product/Variant/Inventory model and does not add a generic vertical engine. The test file is present in source, but this documentation update does not claim that the new test has passed on CI.

## 3. Decision register

The statuses below separate technical recommendations from product-owner approvals.

| ID | Decision | Recommended baseline | Status |
|---|---|---|---|
| D-01 | Tenant boundary | Store remains the tenant and data-isolation boundary. | Recommended; owner confirmation required before physical schema approval. |
| D-02 | Merchant organization | Defer MerchantAccount/Organization, StoreMembership, shared merchant users, and cross-store invitations. | Recommended; future capability. |
| D-03 | Vertical selection | One PrimaryVertical per Store through StoreVerticalProfile; vertical is onboarding/template guidance, not a restriction on catalog contents. | Recommended. |
| D-04 | StoreType | Keep Physical/OnlineOnly independent from PrimaryVertical. | Confirmed by existing code; preserve. |
| D-05 | Category | Keep Product.CategoryId as required primary category. Add secondary ProductCategoryAssignment only when needed. | Recommended. |
| D-06 | Attribute scope | Platform templates are global; actual StoreAttributeDefinition rows are copied/materialized per Store and own all values. | Recommended; replaces ambiguous nullable StoreId design. |
| D-07 | Attribute cardinality | First version supports one value per Product/Variant/Attribute. Defer multi-value attributes until a real use case requires them. | Recommended. |
| D-08 | Attribute data types | Text, Integer, Decimal, Boolean, Date, DateTime, Measurement, Enumeration. Defer generic Reference type. | Recommended. |
| D-09 | Option values | ProductOptionValue references a StoreAttributeAllowedValue. Variant selections reference ProductOptionValue, not free text. | Recommended. |
| D-10 | Variant identity | Combination fingerprint is based on sorted stable ProductOptionValue IDs; retain old text CombinationKey during transition. | Recommended. |
| D-11 | Variant pricing | Keep nullable selling-price override; add CompareAtPriceMode = InheritProduct / Override / None plus explicit compare-at override. | Recommended; price-resolution contract must be tested. |
| D-12 | Promotions | Separate Promotion rules from base/compare-at pricing; target Product, Variant, Category, or ProductOptionValue. | Future bounded module; not first migration. |
| D-13 | Media | MediaAsset metadata plus scoped association tables; never duplicate file bytes for variant galleries. | Recommended. |
| D-14 | Inventory locations | Keep existing InventoryItem balance model for now; add InventoryLocation/InventoryLevel only as a coordinated operational work package. | Deferred. |
| D-15 | Search/facets | Typed normalized attribute data is the source of truth. Add a denormalized query projection only when query-plan/load evidence justifies it. | Recommended. |
| D-16 | Storefront theme/page builder | Store-scoped configuration and allowlisted sections; no tenant-supplied arbitrary executable HTML/JavaScript. | Future work package. |

### D-01/D-02 — why Store remains the tenant boundary

This is a recommendation based on actual code, not just a preference:

- Merchant user identity currently carries one nullable StoreId.
- Merchant invitations are created for one StoreId.
- Merchant endpoint access validates the authenticated store claim against the resolved Store context.
- Store-owned business rows use StoreId in relationships, query filters, and unique constraints.

A MerchantAccount layer would require more than a parent table. It would need StoreMembership, membership roles, invitation lifecycle, authorization policy changes, user-store selection/context switching, audit attribution, and eventually billing ownership.

Therefore:
- Keep StoreId on store-owned commerce rows.
- Do not introduce OrganizationId on every existing table.
- If multi-store ownership becomes a confirmed requirement, add MerchantAccount + StoreMembership above Store without removing StoreId from the operational data model.

Microsoft's SaaS guidance treats isolation as a spectrum and says the choice should account for security, cost, performance, reliability, and tenant-specific needs. The shared StoreId database model is the proportionate current choice; it is not a permanent ban on hybrid or dedicated databases. See [Microsoft tenancy models](https://learn.microsoft.com/en-us/azure/architecture/guide/multitenant/considerations/tenancy-models).

### D-06 — corrected attribute ownership

Do not implement one AttributeDefinition table where StoreId is nullable for platform rows and non-null for store rows, then let product values reference that ambiguous ownership.

Use this split instead:

**Platform-owned templates**
- PlatformAttributeTemplate
- PlatformAttributeTemplateValue
- VerticalAttributeTemplate
- TaxonomyAttributeTemplateRule

**Store-owned active definitions and values**
- StoreAttributeDefinition (StoreId is mandatory)
- AttributeAllowedValue (StoreId and StoreAttributeDefinitionId are mandatory)
- StoreCategoryAttributeRule
- ProductAttributeValue
- VariantAttributeValue

When a store is provisioned, its active StoreAttributeDefinition/AttributeAllowedValue records are materialized from the platform templates. A merchant can customize display labels/order or extend allowed values without mutating the platform template or other stores. Track the source template ID/version and customization state for safe future template upgrades.

This removes a nullable cross-scope tenant key from the runtime data relationships. Every product/variant value FK can include StoreId and the store-owned definition ID.

### D-08 — typed attribute value row

The first implementation should use a bounded set of value columns, not an untyped JSON property bag.

Proposed logical columns for both ProductAttributeValue and VariantAttributeValue:

| Column | SQL type candidate | Used for |
|---|---|---|
| DataType | smallint | Repeats the definition's immutable type and participates in a composite FK to (StoreId, DefinitionId, DataType). |
| ValueText | nvarchar(500) | Text |
| ValueInteger | bigint | Integer |
| ValueDecimal | decimal(19,6) | Decimal and Measurement |
| ValueBoolean | bit | Boolean |
| ValueDate | date | Date |
| ValueDateTime | datetimeoffset(3) | DateTime |
| AttributeAllowedValueId | uniqueidentifier, nullable | Enumeration |
| UnitOfMeasureId | uniqueidentifier, nullable | Measurement |

A SQL CHECK constraint should ensure the columns appropriate to the row's DataType are populated and all other typed columns are NULL. The composite FK to StoreAttributeDefinition (StoreId, Id, DataType) ensures the repeated DataType matches the definition. UnitOfMeasure and AttributeAllowedValue FKs must include their relevant ownership keys.

For the first release, one value per (StoreId, ProductId/VariantId, AttributeDefinitionId) is sufficient and simple to constrain with a unique index. Do not claim multivalue support until a separate child-row model and its validation semantics are designed.

### D-11 — precise CompareAtPrice semantics

The current model has Product.CompareAtPrice but no Variant.CompareAtPrice. The proposed variant contract should be:

- Product.Price: default/base selling price.
- Product.CompareAtPrice: parent reference price.
- Variant.Price: nullable selling-price override; NULL inherits Product.Price.
- Variant.CompareAtPriceMode:
  - InheritProduct: use Product.CompareAtPrice if it is greater than the effective selling price.
  - Override: use Variant.CompareAtPriceOverride; it must be greater than the effective selling price.
  - None: do not show a compare-at price for this variant.

This avoids ambiguous NULL behavior and allows one color/size combination to opt out of a parent reference price. Validation is performed against the effective selling price whenever either Product or Variant price settings change. The storefront percentage is derived, never stored. This is not a standalone column migration: PublicCatalogQueryService currently derives sale state and discount sorting from the parent Product compare-at price and excludes products with active Variant price overrides. The public variant DTO, OnSale filtering, discount sorting, price facets, and product-detail rendering must move to one shared effective-pricing resolver in the same application work package.

### D-10 — stable variant combination identity

The current combination key is built from option names and text values. That means a future label rename can change the textual combination key even when the underlying selectable value has not changed.

The target should add a 32-byte CombinationFingerprint calculated from sorted stable ProductOptionValue identifiers. Enforce uniqueness on (StoreId, ProductId, CombinationFingerprint). Keep the current CombinationKey and text value rows while backfilling; do not replace them until existing variants have a verified one-to-one mapping and the Cart/Order/Inventory/Return references still resolve.

## 4. Revised logical relationship rules

These rules take precedence over any ambiguous cardinality in the initial ERD:

1. StoreVerticalProfile is one-to-one with Store. It has one PrimaryVerticalId.
2. VerticalCapability is a platform default association; StoreCapabilityOverride can explicitly enable/disable a capability for one Store.
3. Category remains Store-owned. Its optional PlatformTaxonomyCategoryId references a global node; the store's category name, slug, order, and image remain merchant-controlled.
4. Product.CategoryId remains the required primary category and retains its current composite FK.
5. ProductCategoryAssignment, if implemented, represents **secondary categories only**. It must not duplicate Product.CategoryId.
6. PlatformAttributeTemplate is global and never directly referenced by ProductAttributeValue.
7. StoreAttributeDefinition is always Store-owned and always has StoreId. It may point to a global PlatformAttributeTemplate as its source.
8. AttributeAllowedValue belongs to one StoreAttributeDefinition.
9. ProductOption belongs to one Product and one StoreAttributeDefinition of Enumeration type.
10. ProductOptionValue is the product-specific subset of allowed values for that ProductOption.
11. ProductVariantOptionValue references ProductOptionValue, and its composite FKs validate StoreId + ProductId + ProductVariant + ProductOption.
12. Each active variant has exactly one selected ProductOptionValue for each required ProductOption. Unique indexes prevent duplicate selection per option; Application/domain validation must enforce completeness within the variant write transaction.
13. InventoryItem.ProductId remains required. VariantId NULL identifies simple-product inventory; VariantId non-NULL identifies a variant under that same Product. It is not a nullable XOR between ProductId and VariantId.
14. All Store-owned association tables use composite tenant-aware foreign keys. Application authorization and Store scoping remain mandatory in addition to SQL constraints.

## 5. Vertical onboarding and existing store backfill

The vertical value must never be guessed from the Store name, slug, logo, or sample products.

Recommended behavior:
- New store creation receives an explicit PrimaryVertical selection.
- If the merchant skips the selection, use a neutral General Retail profile marked NeedsSelection/NeedsReview.
- Existing stores receive a neutral fallback profile during the additive migration, also marked NeedsReview; the merchant/platform owner later confirms the actual vertical.
- Do not automatically classify every current store as Electronics just because the original starter template was electronics.
- Template provisioning must be idempotent and additive-only. It must never overwrite merchant-edited Category names, hierarchy, sort order, media, Product data, or order history.

This requires a follow-up API/application contract update to CreateStoreCommand and the merchant onboarding UI. The database alone cannot implement the onboarding behavior.

## 6. First implementation boundary

The first physical migration should be intentionally small and low-risk.

### M0 — mandatory pre-migration evidence
- Sync the canonical documentation baseline to current main.
- Verify the actual EF migration list and model snapshot.
- Capture table row counts and store ownership counts for every affected table.
- Verify a current database backup and a successful restore drill.
- Identify production/local database schemas and schema drift.
- Generate and review the SQL migration script; do not use an unreviewed direct production `dotnet ef database update`.

### M1 — vertical foundation only
Add:
- CommerceVertical
- CapabilityDefinition
- VerticalCapability
- StoreVerticalProfile
- StoreCapabilityOverride

Seed platform values idempotently. Backfill existing Stores with a neutral profile needing review. Do not touch Product, Variant, Cart, Order, Inventory, Returns, Finance, or Identity table structures in this migration.

### M2 — attribute template and typed value foundation
Add:
- PlatformAttributeTemplate
- PlatformAttributeTemplateValue
- VerticalAttributeTemplate
- TaxonomyAttributeTemplateRule
- StoreAttributeDefinition
- AttributeAllowedValue
- StoreCategoryAttributeRule
- ProductAttributeValue
- VariantAttributeValue
- UnitOfMeasure (only if Measurement attributes are included in the first release)

Keep ProductSpecification and existing electronics facet queries running until backfill and frontend/API cutover is complete.

### M3 — controlled option values and variant identity
Add ProductOptionValue and the stable CombinationFingerprint; backfill each existing ProductVariantOptionValue string to one ProductOptionValue using exact normalized matching. Any ambiguous or unmatched value blocks cutover and is reported; it must not be silently auto-created or discarded. Preserve old strings and CombinationKey during a compatibility period.

Add CompareAtPriceMode and CompareAtPriceOverride only with domain validation, SQL constraints where locally enforceable, API contract changes, and regression coverage for variant price inheritance.

### M4 — media associations
Add MediaAsset, ProductMedia, and ProductVariantMedia. Backfill ProductImage URLs to metadata rows; validate URLs and association counts. Keep ProductImages until every public/merchant read path is switched and verified.

### Later separate work packages
- Dynamic category/attribute facets and optional search projection.
- ProductGroup and ProductCollection.
- Promotion engine and order-line promotion snapshots.
- StoreTheme/StoreDomain/StorefrontPage configuration.
- Multi-location InventoryLocation/InventoryLevel and all dependent operations.

## 7. Mandatory test scenarios

### Scenario A — Electronics
- A monitor has Screen Size and Resolution as product/variant facts.
- Color/Capacity can be shopper options only where multiple sellable combinations exist.
- A variant's effective price, compare-at price, SKU, and stock are resolved correctly.
- Existing electronics CPU/GPU/RAM/SSD filters continue to return the same results during compatibility rollout.

### Scenario B — Fashion
- A shirt has Color and Size options; only valid combinations are persisted.
- A Blue/S combination can be unavailable without removing Blue from the product's allowed option values.
- A multicolor value uses an image swatch, not a single HEX.
- Selecting a variant changes its price/availability/gallery consistently.
- A promotion targeting Color=Black applies to all eligible sizes but not other colors.

### Scenario C — tenant isolation
- Store A cannot reference Store B's Category, AttributeDefinition, AllowedValue, ProductOptionValue, MediaAsset, InventoryLocation, or StoreTheme.
- Service-layer tests and SQL composite-FK integration tests cover cross-store writes.

### Scenario D — history preservation
- Product/Variant name, SKU, price, attributes, media, or option labels can change without rewriting historical OrderItem snapshots.
- Cart and Order variant references remain valid throughout the rollout.
- Returns and stock adjustments still resolve the correct historical sellable identity.

### Scenario E — migration safety
- Fresh database migration succeeds.
- Representative existing database upgrades without data loss.
- Backfill is idempotent.
- A failed migration/backfill has a documented rollback/forward-recovery path.
- SQL script, EF model snapshot, and migration history agree.

## 8. Performance and database constraints

- Every Store-owned FK pair should include StoreId. The participating columns must be non-null where a composite FK is expected to enforce all parts.
- Unique indexes should reflect actual query predicates and ownership; keep the current cross-product/variant SKU registry invariant.
- Use filtered indexes for well-defined subsets such as nullable variant IDs or filterable typed values, but validate each index against real query shapes and SQL Server execution plans.
- Index the leading columns used by tenant predicates and catalog lookup; do not create broad low-selectivity indexes for every arbitrary attribute.
- Attribute values remain normalized source-of-truth data. If dynamic facets become expensive, add a denormalized CatalogAttributeFilter projection with explicit refresh/update guarantees and benchmark it.
- Mutable inventory remains protected by rowversion/concurrency checks; do not weaken reservation transaction boundaries while adding locations.

References:
- [SQL Server composite foreign keys](https://learn.microsoft.com/en-us/sql/relational-databases/tables/create-foreign-key-relationships)
- [SQL Server filtered indexes](https://learn.microsoft.com/en-us/sql/relational-databases/indexes/create-filtered-indexes)
- [EF Core indexes and check constraints](https://learn.microsoft.com/en-us/ef/core/modeling/indexes)
- [EF Core concurrency tokens](https://learn.microsoft.com/en-us/ef/core/saving/concurrency)

## 9. Migration and release policy

Use expand → backfill → validate → switch reads → observe → contract.

- New columns/tables are additive first.
- Backfills must be idempotent, bounded, observable, and resumable.
- Do not drop legacy columns/tables in the same release that introduces the replacement.
- Do not dual-write unless the consistency owner and failure-recovery path are explicit.
- Generate SQL scripts and review them before production deployment.
- EF Core runtime migration at application startup is not the production deployment strategy for this work.
- Rollback planning must distinguish schema rollback from data rollback; destructive data operations need verified backups and restore evidence.

Microsoft's EF Core migration guidance warns that direct CLI application is not ideal for production because SQL isn't reviewed before execution and calls out potential data loss. Use generated deployment scripts and inspect them: [Applying EF Core Migrations](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/applying).

## 10. Documentation baseline discrepancies

The inspected `main` baseline is `ce338fb0049fae4b23415cc2e7b98248319735b8`, with 41 DbSet declarations and 49 Product Host migration classes.

Some existing data documentation headers still identify older commits/counts (including a Database Architecture snapshot that states 44 migrations). This is a documentation synchronization task. It must be resolved before the first migration, but it is not evidence by itself of a database corruption or migration failure.

## 11. Review conclusion and approval boundary

The revised logical design is ready for owner review as a target architecture. The recommended decisions are deliberately conservative:

- Store remains the tenant boundary for now.
- Product.CategoryId remains the primary category.
- Active attributes are always store-scoped materialized definitions.
- Variant choices become stable relational references.
- Inventory location is deferred.
- No existing order, checkout, stock, return, finance, or Identity structure is rewritten in the first migration.

The remaining owner approval is the overall Target Data Model and the Store-as-tenant assumption. Once approved, the next engineering deliverable is an M0 evidence pack and then a narrow M1 migration design. No database migration is included in this review branch.
