# Target Data Model and ERD

**Status:** Proposed target model — not an approved physical schema  
**Date:** 2026-12-22  
**Repository baseline:** `main` @ `ce338fb0049fae4b23415cc2e7b98248319735b8`  
**Related study:** [Commerce Reference Architecture Study](../02-architecture/Commerce-Reference-Architecture-Study.md)  
**Related ADR:** [ADR-018 — Multi-Vertical Commerce Core and Catalog](../02-architecture/adr/ADR-018-Multi-Vertical-Commerce-Core-and-Catalog.md)

> **Historical target-model notice (2026-12-24):** This ERD was authored before accepted ADR-019 and its original Store-as-commercial-tenant / deferred MerchantAccount recommendations are superseded by ADR-019 D1–D6. Keep this document for historical traceability and non-conflicting product/catalog concepts only; it is not the current Model C ownership model and must not be used as a normative M1 migration specification. The current proposed Model C structure is [ADR-018-Target-Domain-Model.md](../00-governance/ADR-018-Target-Domain-Model.md); decision status and remaining clarifications are in [ADR-018-Post-ADR019-Architecture-Review.md](../00-governance/ADR-018-Post-ADR019-Architecture-Review.md). No implementation is authorized by this notice.

> **Historical target-model notice (2026-12-24):** This ERD was authored before accepted ADR-019 and its original Store-as-commercial-tenant / deferred MerchantAccount recommendations are superseded by ADR-019 D1–D6. Keep this document for historical traceability and non-conflicting product/catalog concepts only; it is not the current Model C ownership model and must not be used as a normative M1 migration specification. The current proposed Model C structure is [ADR-018-Target-Domain-Model.md](../00-governance/ADR-018-Target-Domain-Model.md); decision status and remaining clarifications are in [ADR-018-Post-ADR019-Architecture-Review.md](../00-governance/ADR-018-Post-ADR019-Architecture-Review.md). No implementation is authorized by this notice.

## 1. Design boundary

This document defines a proposed logical data model for a multi-tenant, multi-vertical commerce platform. It is intentionally not an EF Core migration specification.

The design recommends retaining Store as the current tenant/isolation boundary. Current merchant users and invitations are store-scoped. A MerchantAccount/Organization and StoreMembership layer is deferred until shared users, multi-store ownership, or shared billing is a confirmed requirement. If introduced later, StoreId remains on store-owned commerce rows.

The model separates:
- platform-owned verticals, capabilities, taxonomy, and attribute templates;
- store-owned categories, materialized attribute definitions/values, products, themes, and settings;
- product attributes from shopper-selectable options;
- product listings from sellable variants;
- shared product media from product/variant media associations;
- sellable inventory identity from inventory balances by location.

## 2. Target logical ERD

The following ERD shows the proposed core catalog and storefront relationships. It omits implementation-only columns and some existing order/return audit entities to keep the diagram readable.

```mermaid
erDiagram
    STORE ||--|| STORE_VERTICAL_PROFILE : configures
    COMMERCE_VERTICAL ||--o{ STORE_VERTICAL_PROFILE : selected_by
    COMMERCE_VERTICAL ||--o{ VERTICAL_CAPABILITY : enables
    CAPABILITY_DEFINITION ||--o{ VERTICAL_CAPABILITY : defined_as
    STORE ||--o{ STORE_CAPABILITY_OVERRIDE : configures
    CAPABILITY_DEFINITION ||--o{ STORE_CAPABILITY_OVERRIDE : overridden_for

    COMMERCE_TAXONOMY_CATEGORY ||--o{ COMMERCE_TAXONOMY_CATEGORY : parent_of
    STORE ||--o{ CATEGORY : owns
    CATEGORY ||--o{ CATEGORY : parent_of
    COMMERCE_TAXONOMY_CATEGORY o|--o{ CATEGORY : maps_to

    PLATFORM_ATTRIBUTE_TEMPLATE ||--o{ PLATFORM_ATTRIBUTE_TEMPLATE_VALUE : defines
    COMMERCE_VERTICAL ||--o{ VERTICAL_ATTRIBUTE_TEMPLATE : recommends
    PLATFORM_ATTRIBUTE_TEMPLATE ||--o{ VERTICAL_ATTRIBUTE_TEMPLATE : included_in
    COMMERCE_TAXONOMY_CATEGORY ||--o{ TAXONOMY_ATTRIBUTE_TEMPLATE_RULE : recommends
    PLATFORM_ATTRIBUTE_TEMPLATE ||--o{ TAXONOMY_ATTRIBUTE_TEMPLATE_RULE : assigned_to
    PLATFORM_ATTRIBUTE_TEMPLATE o|--o{ STORE_ATTRIBUTE_DEFINITION : materializes
    STORE ||--o{ STORE_ATTRIBUTE_DEFINITION : owns
    STORE_ATTRIBUTE_DEFINITION ||--o{ ATTRIBUTE_ALLOWED_VALUE : offers
    PLATFORM_ATTRIBUTE_TEMPLATE_VALUE o|--o{ ATTRIBUTE_ALLOWED_VALUE : seeds
    UNIT_OF_MEASURE o|--o{ PRODUCT_ATTRIBUTE_VALUE : measures
    UNIT_OF_MEASURE o|--o{ VARIANT_ATTRIBUTE_VALUE : measures
    MEDIA_ASSET o|--o{ ATTRIBUTE_ALLOWED_VALUE : swatch
    CATEGORY ||--o{ STORE_CATEGORY_ATTRIBUTE_RULE : configures
    STORE_ATTRIBUTE_DEFINITION ||--o{ STORE_CATEGORY_ATTRIBUTE_RULE : assigned_to

    STORE ||--o{ PRODUCT : owns
    CATEGORY ||--o{ PRODUCT : primary_category
    PRODUCT ||--o{ PRODUCT_CATEGORY_ASSIGNMENT : has_secondary_category
    CATEGORY ||--o{ PRODUCT_CATEGORY_ASSIGNMENT : secondary_category
    PRODUCT ||--o{ PRODUCT_ATTRIBUTE_VALUE : describes
    STORE_ATTRIBUTE_DEFINITION ||--o{ PRODUCT_ATTRIBUTE_VALUE : typed_by
    PRODUCT ||--o{ PRODUCT_OPTION : configures
    STORE_ATTRIBUTE_DEFINITION ||--o{ PRODUCT_OPTION : option_uses
    PRODUCT_OPTION ||--o{ PRODUCT_OPTION_VALUE : allows
    ATTRIBUTE_ALLOWED_VALUE ||--o{ PRODUCT_OPTION_VALUE : sourced_from

    PRODUCT ||--o{ PRODUCT_VARIANT : has
    PRODUCT_VARIANT ||--o{ PRODUCT_VARIANT_OPTION_VALUE : selects
    PRODUCT_OPTION_VALUE ||--o{ PRODUCT_VARIANT_OPTION_VALUE : selected_as
    PRODUCT_VARIANT ||--o{ VARIANT_ATTRIBUTE_VALUE : describes
    STORE_ATTRIBUTE_DEFINITION ||--o{ VARIANT_ATTRIBUTE_VALUE : typed_by

    STORE ||--o{ MEDIA_ASSET : owns
    PRODUCT ||--o{ PRODUCT_MEDIA : displays
    MEDIA_ASSET ||--o{ PRODUCT_MEDIA : attached_as
    PRODUCT_VARIANT ||--o{ PRODUCT_VARIANT_MEDIA : displays
    MEDIA_ASSET ||--o{ PRODUCT_VARIANT_MEDIA : attached_as

    STORE ||--o{ INVENTORY_LOCATION : operates
    PRODUCT ||--o{ INVENTORY_ITEM : sellable_identity
    PRODUCT_VARIANT ||--o| INVENTORY_ITEM : variant_identity
    INVENTORY_ITEM ||--o{ INVENTORY_LEVEL : balances
    INVENTORY_LOCATION ||--o{ INVENTORY_LEVEL : holds

    STORE ||--o{ PRODUCT_GROUP : presents
    PRODUCT_GROUP ||--o{ PRODUCT_GROUP_MEMBER : contains
    PRODUCT ||--o{ PRODUCT_GROUP_MEMBER : member_of
    STORE ||--o{ PRODUCT_COLLECTION : curates
    PRODUCT_COLLECTION ||--o{ PRODUCT_COLLECTION_ITEM : contains
    PRODUCT ||--o{ PRODUCT_COLLECTION_ITEM : appears_in

    STORE ||--o{ PROMOTION : defines
    PROMOTION ||--o{ PROMOTION_PRODUCT_TARGET : targets_product
    PRODUCT ||--o{ PROMOTION_PRODUCT_TARGET : promoted_by
    PROMOTION ||--o{ PROMOTION_VARIANT_TARGET : targets_variant
    PRODUCT_VARIANT ||--o{ PROMOTION_VARIANT_TARGET : variant_target
    PROMOTION ||--o{ PROMOTION_CATEGORY_TARGET : targets_category
    CATEGORY ||--o{ PROMOTION_CATEGORY_TARGET : category_target
    PROMOTION ||--o{ PROMOTION_OPTION_VALUE_TARGET : targets_option
    PRODUCT_OPTION_VALUE ||--o{ PROMOTION_OPTION_VALUE_TARGET : option_value_target
    PROMOTION ||--o{ PROMOTION_REDEMPTION : redeemed_as
    ORDER ||--o{ PROMOTION_REDEMPTION : records

    STORE ||--o| STORE_THEME : styles
    STORE ||--o{ STORE_DOMAIN : resolves
    STORE ||--o{ STOREFRONT_PAGE : publishes
    STOREFRONT_PAGE ||--o{ STOREFRONT_PAGE_SECTION : composes
```

**Important:** This diagram is a target relationship map. It is not a statement that all shown entities or columns exist in the current database.

## 3. Platform-owned reference data

### 3.1 CommerceVertical

Represents a platform-supported business vertical, for example Electronics, Fashion, Grocery, Pets, or Furniture.

Proposed fields:
- Id
- Code (unique, immutable)
- DisplayName / LocalizedDisplayName
- Description
- Status
- Version
- CreatedAtUtc / UpdatedAtUtc

Vertical definitions are platform-owned, not merchant-owned. A Store selects one PrimaryVertical through StoreVerticalProfile. This selection drives onboarding defaults and recommended templates; it does not prohibit merchants from creating cross-category products.

### 3.2 CapabilityDefinition, VerticalCapability, and StoreCapabilityOverride

A capability is a named behavior or domain module with a platform default per vertical. StoreCapabilityOverride records an explicit Store-level enable/disable decision and (where needed) a versioned, schema-validated configuration reference. Effective capability state is resolved from platform policy plus the Store override; do not scatter capability checks across Store name or StoreType.

Examples:
- Electronics: warranty management, serial tracking, compatibility.
- Fashion: size charts, fit/material guidance.
- Grocery: units of measure, lots/batches, expiry.
- Pets: pet type/age suitability, food-specific data.

Do not model every capability as a column on Product or Store. A capability definition should identify the module/contract and its configuration schema. Operational data belongs in the module's own tables.

### 3.3 CommerceTaxonomyCategory

A platform-owned category taxonomy provides reusable category identities and default metadata. It may carry parent hierarchy, code, localized labels, and suggested attribute templates.

A merchant must still be able to create and edit store-owned Category rows. Store Category can optionally map to a taxonomy node; it must not be forced to use the platform's display name, slug, ordering, or image. Its existing Product.CategoryId remains the primary store category.

## 4. Attribute model

### 4.1 PlatformAttributeTemplate and StoreAttributeDefinition

Do not mix platform and tenant-owned active definitions in one table with a nullable StoreId. Use two distinct ownership levels:

**PlatformAttributeTemplate** is global reference data used by vertical and taxonomy templates. It contains Id, Code, DataType, default labels, default validation, default filter/search/comparison behavior, and Version.

**StoreAttributeDefinition** is the active definition used by products and variants. It always has a required StoreId, a unique StoreId+Code, and an optional PlatformAttributeTemplateId source. It also contains the merchant-visible label, DataType, unit policy, validation settings, IsFilterable/IsSearchable/IsComparable, IsCustomized, source template version, active state, and RowVersion.

On store provisioning, platform templates are materialized as StoreAttributeDefinition rows. Merchant customization changes the Store row only; it does not mutate the global template or another Store's definition. All Product/Variant attribute values reference StoreAttributeDefinition, never PlatformAttributeTemplate directly.

First-release DataType values: Text, Integer, Decimal, Boolean, Date, DateTime, Measurement, Enumeration. Defer generic Reference until its target relationship and referential-integrity rules are defined.

### 4.2 AttributeAllowedValue

AttributeAllowedValue belongs to one StoreAttributeDefinition and carries StoreId, AttributeDefinitionId, Id, Code, normalized value, display value/localized labels, sort order, and active state. PlatformAttributeTemplateValue rows are copied into this store-owned set during template provisioning; a store can add values without changing the platform template.

Optional swatch metadata:
- SwatchKind: None, SolidColor, Image, MultiColor
- SwatchHex for a solid color
- SwatchMediaAssetId for image/multicolor swatches

A multicolor value must not be forced into a single HEX field. The composite FK to StoreAttributeDefinition includes StoreId and AttributeDefinitionId.

### 4.3 TaxonomyAttributeTemplateRule and StoreCategoryAttributeRule

TaxonomyAttributeTemplateRule maps a global CommerceTaxonomyCategory to a PlatformAttributeTemplate and carries platform defaults such as required/filterable/searchable/variant-option-allowed, display group/order, and default validation.

StoreCategoryAttributeRule maps a Store-owned Category to a StoreAttributeDefinition and carries Store-level overrides. It must use StoreId-aware composite foreign keys to both Category and StoreAttributeDefinition. The global taxonomy rule never directly grants a Product permission to reference a platform-owned attribute row.

### 4.4 ProductAttributeValue and VariantAttributeValue

Use separate ownership tables:
- ProductAttributeValue stores facts common to the parent Product.
- VariantAttributeValue stores facts that differ by sellable ProductVariant.

A Variant value overrides the Product value only for that AttributeDefinition. It does not mutate the parent value. First release cardinality is one value per Product/Variant + AttributeDefinition; defer multi-value attributes.

Use typed columns: ValueText (nvarchar(500)), ValueInteger (bigint), ValueDecimal (decimal(19,6)), ValueBoolean (bit), ValueDate (date), ValueDateTime (datetimeoffset(3)), AttributeAllowedValueId (Enumeration), and UnitOfMeasureId (Measurement). The value row repeats DataType and has a composite FK to StoreAttributeDefinition(StoreId, Id, DataType), making the row type agree with its definition. A SQL CHECK constraint permits exactly the typed-column combination appropriate to DataType. ProductAttributeValue and VariantAttributeValue each have a unique StoreId + owner ID + AttributeDefinitionId constraint. UnitOfMeasure is global reference data; its dimension must match the measurement definition.

Keep ProductSpecification as the legacy readable source during gradual mapping. Never move money, SKU, inventory, order status, or order snapshots into these typed attribute tables.

## 5. Product options and variants

### 5.1 ProductOption

A product-specific selectable dimension:
- ProductId
- AttributeDefinitionId (must reference a StoreAttributeDefinition with DataType = Enumeration)
- DisplayControlType (Buttons, Dropdown, SolidSwatch, ImageSwatch, etc.)
- IsRequired
- Position

Examples include Color, Size, Storage, RAM, Screen Size, or Volume.

An Attribute can exist without being a ProductOption. Example: Screen Weight is a specification, not a shopper selection. The same attribute can become a ProductOption on another product when that product is sold in multiple sizes.

### 5.2 ProductOptionValue

The enabled subset of AttributeAllowedValue rows exposed by one ProductOption. It contains Id, StoreId, ProductId, ProductOptionId, AttributeDefinitionId, AttributeAllowedValueId, and SortOrder. The selected value must belong to the same StoreAttributeDefinition as its ProductOption. Do not duplicate free-text labels as the canonical value; localized display labels and swatches come from AttributeAllowedValue.

### 5.3 ProductVariant

A concrete valid, purchasable combination. Proposed fields:
- Id, StoreId, ProductId
- SKU and approved product identifiers
- CombinationFingerprint (binary(32), unique per StoreId + ProductId; computed from sorted stable ProductOptionValue IDs)
- Legacy CombinationKey retained during migration only
- Price (nullable override; inherits Product.Price when absent)
- CompareAtPriceMode (InheritProduct, Override, None)
- CompareAtPriceOverride (required only when mode is Override)
- IsActive, SortOrder, RowVersion

A variant owns or references its inventory identity, option values, specific attributes, and media links. Compare-at resolution is explicit: InheritProduct uses Product.CompareAtPrice only when it exceeds the effective selling price; Override uses CompareAtPriceOverride and must exceed the effective selling price; None suppresses the compare-at price. Domain/service validation must run when either the Product default price or Variant override changes. A displayed discount percentage is derived; do not store a percentage as the source of truth.

For promotions that must target a color across several sizes, introduce a separate Promotion capability with explicit target links (Product, ProductVariant, Category, or ProductOptionValue). A ProductOptionValue target allows a campaign to apply to every valid variant selecting that color without duplicating a promotion row on every size. Keep compare-at/reference price distinct from campaign rules; checkout must resolve the final price once and snapshot the applied promotion and amount on the order line.

A 32-byte CombinationFingerprint is calculated from sorted stable ProductOptionValue identifiers and is unique per StoreId + ProductId. If two different canonical option sets ever produce the same hash, compare the underlying identifiers and surface a collision; never treat a hash conflict as proof that the variants are identical. The legacy text CombinationKey remains during backfill and rollback compatibility.

### 5.4 ProductVariantOptionValue

A relational link between ProductVariant and ProductOptionValue, including StoreId, ProductId, VariantId, ProductOptionId, and ProductOptionValueId. Composite FKs validate that the Variant, Option, and OptionValue all belong to the same Store/Product. A unique index on (StoreId, VariantId, ProductOptionId) prevents duplicate selections for one option. Domain/application validation must ensure every required option has exactly one selected value within the same transaction.

Only real, valid, sellable combinations are persisted. Do not create the full Cartesian product automatically and mark invalid combinations later.

### 5.5 Optional variants and product groups

Keep the existing Optional Variant Model:
- Simple Product: Product-level SKU/price/inventory, no ProductVariant required.
- Variant-enabled Product: one or more ProductVariant records, each with distinct sellable identity and inventory.

A separate ProductGroup/ProductGroupMember can group distinct Products/models into one storefront presentation when the models are related but are not true variants of the same product. ProductGroup is not a ProductVariant and is not a merchandising Collection.

### 5.6 ProductCategoryAssignment and ProductCollection

Product.CategoryId remains the required primary category. ProductCategoryAssignment, if implemented, contains secondary categories only:
- StoreId, ProductId, CategoryId, SortOrder
- Unique (StoreId, ProductId, CategoryId)
- A row duplicating Product.CategoryId is invalid.

Do not introduce IsPrimary in this bridge; Product.CategoryId remains the only source of truth for the primary category. Secondary mappings are separate from CommerceTaxonomyCategory. Keep this as a later additive feature because current catalog counts, filters, and APIs are built around one primary CategoryId.

ProductCollection/ProductCollectionItem are merchandising groupings (for example, New Arrivals, Summer Offers, or Best Sellers). A Collection is not a taxonomy Category and not a ProductGroup. Collections can be manually curated initially; rule-based/automated collections can be added later with a validated rule model.

## 6. Promotion targeting (separate from base Variant pricing)

Variant price and compare-at price cover a stable per-variant price/reference pair. They are not a complete campaign engine.

A future Promotion module should support:
- Promotion: StoreId, name, type, value, active window, priority, stacking policy, and lifecycle state.
- PromotionProductTarget: link to a Product.
- PromotionVariantTarget: link to a ProductVariant.
- PromotionCategoryTarget: link to a Category.
- PromotionOptionValueTarget: link to a ProductOptionValue (for example, one Color value across all sizes).
- PromotionRedemption: auditable application/redemption record where required.

Use separate target tables with real foreign keys rather than one polymorphic TargetId column without referential integrity. Rules may include customer/quantity/order conditions, but should be added only when the product requirements justify them.

For display and checkout, define one deterministic price-resolution pipeline: base product price -> variant override -> applicable price-list/context (if enabled) -> eligible promotions -> tax/fees. Snapshot the resolved unit price and applied discount/promotion data on OrderItem. The percentage displayed in the storefront is derived, not stored as the source of truth.

## 7. Media model

### 7.1 MediaAsset

Represents the stored asset metadata and storage reference:
- Id, StoreId
- StorageProvider / ObjectKey or canonical URL
- MediaType, MimeType, SizeBytes, Width, Height
- AltText / metadata
- CreatedAtUtc

The binary/media bytes should live in an approved media/object-storage service, not in the relational database.

### 7.2 ProductMedia and ProductVariantMedia

These are association tables:
- ProductMedia: ProductId + MediaAssetId + Role + SortOrder
- ProductVariantMedia: ProductVariantId + MediaAssetId + Role + SortOrder

One MediaAsset can be associated with the product and one or more variants without duplicating its bytes. Variant selection can return the variant gallery with an optional fallback to product-level media.

The existing ProductImage table should be migrated additively. Preserve the original URLs and associations until the new path has been verified.

## 8. Inventory model

The target for multi-location inventory separates the sellable inventory identity from its balances:

- InventoryItem identifies the stock-managed simple Product or ProductVariant.
- InventoryLocation represents a store-owned stock location.
- InventoryLevel stores OnHand, Reserved, and version/concurrency data for one InventoryItem at one InventoryLocation.

InventoryItem.ProductId remains required and identifies the owning parent Product. VariantId NULL means simple-product inventory; VariantId non-NULL means inventory for a ProductVariant belonging to that same Store/Product. The unique filtered indexes preserve one inventory row per simple Product or per Variant. InventoryLevel owns the per-location quantities; Available is derived as OnHand - Reserved.

This is a later-stage extension, not an instruction to replace the current InventoryItem implementation immediately. A migration would create a default location per Store and migrate each current stock balance to one InventoryLevel. Checkout, returns, stock counts, inventory adjustments, and reservation workers must be updated as one coordinated work package.

## 9. Storefront configuration

### 9.1 StoreVerticalProfile

A one-to-one configuration containing StoreId, PrimaryVerticalId, SelectionStatus (Selected/NeedsSelection), template defaults, and configuration version. Existing stores receive a neutral General Retail profile marked NeedsSelection; never infer a vertical from Store name, slug, or sample catalog. New-store onboarding must receive an explicit selection. Configuration must be schema-validated.

### 9.2 StoreTheme

A store-owned record containing a versioned theme key and validated design tokens (colors, typography, spacing, borders, layout settings). Theme selection must not rely on the store name or slug.

### 9.3 StoreDomain

Stores custom domain mappings and verification/activation state. Domain resolution must map a host to exactly one active Store and fail closed on ambiguous/unverified mappings.

### 9.4 StorefrontPage and StorefrontPageSection

A StorefrontPage contains route/slug, locale, publication state, and page metadata. Sections are ordered instances of allowlisted component types with versioned, validated JSON configuration.

Do not permit arbitrary merchant-supplied JavaScript or unrestricted HTML/CSS as the initial page builder.

## 10. Existing vs target model

| Current RetailFlow entity | Target treatment | Change type |
|---|---|---|
| Store / StoreSettings | Preserve; add StoreVerticalProfile and later theme/domain associations | Extend |
| Category | Preserve store-owned rows; add optional taxonomy mapping | Extend |
| Product | Preserve as parent listing/simple sellable product | Preserve |
| ProductSpecification | Keep readable as legacy data; map known fields into StoreAttributeDefinition values gradually | Parallel migration |
| ProductOption | Preserve; link to StoreAttributeDefinition of Enumeration type | Extend |
| ProductVariant | Preserve IDs and combinations; add stable CombinationFingerprint, CompareAtPriceMode/Override, identifier/media/typed-attribute links | Extend |
| ProductVariantOptionValue | Backfill ProductOptionValue rows and link them; preserve old text for audit/recovery during transition | Extend |
| ProductImage | Preserve URLs and create MediaAsset/ProductMedia associations | Additive migration |
| InventoryItem | Preserve current single-balance semantics until InventoryLocation/InventoryLevel is ready | Later split |
| CartItem / OrderItem | Preserve VariantId and order snapshots; expand snapshots only for agreed downstream requirements | Preserve/extend |
| Storefront components | Replace name/slug checks with explicit StoreTheme/template resolution | Frontend refactor |

## 11. Required constraints and indexes

The final physical model must define, at minimum:

1. Store-scoped unique codes for merchant-owned categories, StoreAttributeDefinitions, allowed values, options, and SKUs.
2. Composite foreign keys containing StoreId for every relationship between store-owned entities.
3. Unique product/variant option combinations per StoreId + ProductId using CombinationFingerprint computed from sorted stable ProductOptionValue IDs.
4. A unique (StoreId, VariantId, ProductOptionId) index prevents duplicate option selections; application/domain validation enforces completeness for required options.
5. A composite FK from attribute value (StoreId, DefinitionId, DataType) to StoreAttributeDefinition (StoreId, Id, DataType), plus a CHECK constraint that allows exactly the typed value columns required for that DataType.
6. Product/Variant attribute values may only reference a StoreAttributeDefinition and AttributeAllowedValue belonging to the same Store.
7. InventoryItem.ProductId is always required; VariantId NULL means simple Product stock and non-NULL means that Product's Variant stock.
8. Unique InventoryLevel per InventoryItem + InventoryLocation.
9. Unique domain mapping for active Store domains.
10. Optimistic concurrency tokens for mutable stock, product, variant, and configuration aggregates where concurrent updates are expected.

Do not add a database-level foreign key to a global table unless its ownership and delete/update lifecycle are clear.

## 12. Migration sequence — expand, backfill, validate, contract

**M0 — Snapshot and safety**
- Verify current main, migration list, SQL Server model snapshot, representative database data, and backup/restore path.
- Record row counts and tenant ownership distributions for affected tables.
- No destructive DDL.

**M1 — Vertical foundation**
- Add CommerceVertical, CapabilityDefinition, VerticalCapability, StoreVerticalProfile, and StoreCapabilityOverride.
- Seed a neutral General Retail vertical. Existing stores receive a profile marked NeedsSelection; no classification by Store name/slug.
- New-store provisioning must require an explicit vertical or use the neutral fallback.
- Do not rename or replace existing Categories. Add taxonomy mapping only after the taxonomy vocabulary and ownership rules are approved.

**M2 — Attribute foundation**
- Add PlatformAttributeTemplate, PlatformAttributeTemplateValue, VerticalAttributeTemplate, TaxonomyAttributeTemplateRule, StoreAttributeDefinition, AttributeAllowedValue, StoreCategoryAttributeRule, ProductAttributeValue, and VariantAttributeValue.
- Add UnitOfMeasure only if Measurement is enabled in the first vertical release.
- Keep ProductSpecification as the legacy source until individual values are mapped and validated.

**M3 — Option/variant enrichment**
- Add ProductOption.AttributeDefinitionId and ProductOptionValue, with the AttributeDefinition restricted to Enumeration.
- Add ProductVariantOptionValue.ProductOptionValueId and CombinationFingerprint.
- Backfill existing text values from ProductVariantOptionValue into ProductOptionValue; any ambiguous/unmatched value blocks cutover and is reported.
- Add ProductVariant.CompareAtPriceMode and CompareAtPriceOverride with tested price-resolution rules.
- Preserve CombinationKey and old text values during transition; do not synthesize default variants.

**M4 — Media association**
- Add MediaAsset, ProductMedia, and ProductVariantMedia.
- Backfill from ProductImage URLs without deleting ProductImage rows.
- Verify gallery behavior and storage ownership before switching reads.

**M5 — Dynamic catalog**
- Introduce category/attribute-driven filtering and facets.
- Retain electronics facet behavior through Electronics category templates/configuration until all existing UI paths have migrated.

**M6 — Storefront configuration**
- Add StoreTheme, StoreDomain, StorefrontPage, and StorefrontPageSection only after the theme/template contract and safe section registry are approved.

**M7 — Multi-location inventory (separate work package)**
- Add InventoryLocation and InventoryLevel.
- Create one default location per existing Store and move current stock quantities through a verified backfill.
- Update checkout reservations, returns, adjustments, stock counts, concurrency, and reporting in one coordinated release.

At every stage, use expand-and-contract: deploy additive schema, backfill idempotently, dual-read/write only when required and explicitly designed, compare results, switch reads, retain rollback options, and remove legacy structures only after a separately approved retention window.

## 13. Validation scenarios

### Scenario A — Electronics

One monitor Product has 27-inch QHD and 32-inch 4K variants. Each variant can have its own price, compare-at price, SKU, stock, resolution/refresh-rate attributes, and gallery. The customer sees one product page; selecting a size resolves a real Variant.

### Scenario B — Fashion

One shirt Product has Color and Size options. Only actual combinations are stored. A solid color uses a HEX swatch; a multicolor pattern uses an image swatch. Each variant owns its price, compare-at price, SKU, stock, and variant gallery.

### Scenario C — Grocery

A Product can carry typed unit/weight attributes. The Grocery vertical can add batch/lot/expiry records and variable-weight sales behavior without adding those columns to every electronics product.

### Scenario D — Pets

A Product can use Pet Type, Age Group, Flavor, and Package Weight attributes/options. Pet-specific suitability data is handled by the Pets capability where needed.

### Scenario E — Tenant isolation

A ProductOptionValue, MediaAsset, InventoryLevel, or Category belonging to Store A cannot be referenced by a Product or Variant belonging to Store B. Both service validation and SQL composite relationships must prevent the cross-store association.

## 14. Explicit non-goals for this ERD

This document does not finalize:
- subscription plans, invoices, billing, usage metering, or SaaS entitlements;
- complete tax calculation, multiple currencies per store, price lists, or B2B price contracts;
- external payment gateways, carrier integrations, or marketplace commissions;
- every vertical-specific operational table;
- a separate SQL database for each tenant;
- arbitrary per-tenant code/schema customization.

These require their own bounded designs after the shared catalog foundation is approved.
