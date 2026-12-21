# Target Data Model and ERD

**Status:** Proposed target model — not an approved physical schema  
**Date:** 2026-12-22  
**Repository baseline:** `main` @ `0bab05785b023bc61ba203d3b2c6788e58c42a73`  
**Related study:** [Commerce Reference Architecture Study](../02-architecture/Commerce-Reference-Architecture-Study.md)  
**Related ADR:** [ADR-018 — Multi-Vertical Commerce Core and Catalog](../02-architecture/adr/ADR-018-Multi-Vertical-Commerce-Core-and-Catalog.md)

## 1. Design boundary

This document defines a proposed logical data model for a multi-tenant, multi-vertical commerce platform. It is intentionally not an EF Core migration specification.

The design preserves the existing Store-scoped ownership model as the initial tenant isolation boundary. It does not add a new MerchantOrganization/TenantAccount root until the product owner confirms whether one commercial account must own multiple stores, share users across stores, or share billing. That cardinality decision affects identity, authorization, subscriptions, and every store-owned table.

The model separates:
- platform-owned vertical, taxonomy, and reusable attribute definitions;
- store-owned categories, custom attributes, products, themes, and settings;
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

    COMMERCE_TAXONOMY_CATEGORY ||--o{ COMMERCE_TAXONOMY_CATEGORY : parent_of
    STORE ||--o{ CATEGORY : owns
    CATEGORY ||--o{ CATEGORY : parent_of
    COMMERCE_TAXONOMY_CATEGORY o|--o{ CATEGORY : maps_to

    ATTRIBUTE_DEFINITION ||--o{ ATTRIBUTE_ALLOWED_VALUE : offers
    COMMERCE_TAXONOMY_CATEGORY ||--o{ CATEGORY_ATTRIBUTE_RULE : recommends
    CATEGORY o|--o{ CATEGORY_ATTRIBUTE_RULE : store_override
    ATTRIBUTE_DEFINITION ||--o{ CATEGORY_ATTRIBUTE_RULE : assigned_to

    STORE ||--o{ PRODUCT : owns
    CATEGORY ||--o{ PRODUCT_CATEGORY_ASSIGNMENT : classifies
    PRODUCT ||--o{ PRODUCT_CATEGORY_ASSIGNMENT : assigned_to
    PRODUCT ||--o{ PRODUCT_ATTRIBUTE_VALUE : describes
    ATTRIBUTE_DEFINITION ||--o{ PRODUCT_ATTRIBUTE_VALUE : typed_by
    PRODUCT ||--o{ PRODUCT_OPTION : configures
    ATTRIBUTE_DEFINITION ||--o{ PRODUCT_OPTION : option_uses
    PRODUCT_OPTION ||--o{ PRODUCT_OPTION_VALUE : allows
    ATTRIBUTE_ALLOWED_VALUE o|--o{ PRODUCT_OPTION_VALUE : sourced_from

    PRODUCT ||--o{ PRODUCT_VARIANT : has
    PRODUCT_VARIANT ||--o{ PRODUCT_VARIANT_OPTION_VALUE : selects
    PRODUCT_OPTION_VALUE ||--o{ PRODUCT_VARIANT_OPTION_VALUE : selected_as
    PRODUCT_VARIANT ||--o{ VARIANT_ATTRIBUTE_VALUE : describes
    ATTRIBUTE_DEFINITION ||--o{ VARIANT_ATTRIBUTE_VALUE : typed_by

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

### 3.2 CapabilityDefinition and VerticalCapability

A capability is a named behavior or domain module that can be enabled for a vertical and overridden/enabled per store under platform policy.

Examples:
- Electronics: warranty management, serial tracking, compatibility.
- Fashion: size charts, fit/material guidance.
- Grocery: units of measure, lots/batches, expiry.
- Pets: pet type/age suitability, food-specific data.

Do not model every capability as a column on Product or Store. A capability definition should identify the module/contract and its configuration schema. Operational data belongs in the module's own tables.

### 3.3 CommerceTaxonomyCategory

A platform-owned category taxonomy provides reusable category identities and default metadata. It may carry parent hierarchy, code, localized labels, and suggested attributes.

A merchant must still be able to create and edit store-owned Category rows. Store Category can optionally map to a taxonomy node; it must not be forced to use the platform's display name, slug, ordering, or image.

## 4. Attribute model

### 4.1 AttributeDefinition

A reusable definition of a product or variant fact.

Required logical fields:
- Id, Code, DisplayName, Description
- OwnerScope (Platform or Store)
- StoreId nullable only for platform-owned definitions
- DataType (Text, Integer, Decimal, Boolean, Date, DateTime, Measurement, Enumeration, Reference)
- UnitOfMeasureId (optional)
- AllowsMultipleValues
- IsFilterable, IsSearchable, IsComparable
- DisplayControlType
- ValidationDefinition / constraints
- IsActive, Version

Enforce the scope invariant in the database: platform definitions have no StoreId; store-owned definitions must have a StoreId. Store-owned references must not cross store boundaries.

### 4.2 AttributeAllowedValue

Represents controlled values for enumerated attributes, for example:
- Color: Black, White, Red, Multicolor
- Clothing Size: XS, S, M, L, XL
- Storage Capacity: 256 GB, 512 GB, 1 TB

It should support localized labels and optional swatch metadata:
- SwatchKind: None, SolidColor, Image, MultiColor
- SwatchHex for solid colors
- SwatchMediaAssetId for image/multicolor swatches

A multicolor value must not be forced into a single HEX field.

### 4.3 CategoryAttributeRule

Maps an attribute definition to a taxonomy category and defines its role:
- IsRequired
- IsFilterable
- IsSearchable
- IsVariantOptionAllowed
- DisplayGroup
- DisplayOrder
- ValidationOverride (only when a category needs stricter rules)

These rules are templates/defaults. A store may apply, hide, or extend the rules without changing the global taxonomy.

### 4.4 ProductAttributeValue and VariantAttributeValue

Use separate ownership tables:
- ProductAttributeValue stores facts common to the parent product.
- VariantAttributeValue stores facts that differ by sellable variant.

A variant-specific value overrides the product-level value only for that attribute. It does not mutate the parent product's value.

Do not store all attributes as untyped strings. Use typed value columns (or type-specific value tables) with database checks that exactly the column appropriate to DataType is populated. Keep money, SKU, status, inventory, and order values as dedicated strongly typed columns, never in an EAV/JSON bag.

## 5. Product options and variants

### 5.1 ProductOption

A product-specific selectable dimension:
- ProductId
- AttributeDefinitionId
- DisplayControlType (Buttons, Dropdown, SolidSwatch, ImageSwatch, etc.)
- IsRequired
- Position

Examples include Color, Size, Storage, RAM, Screen Size, or Volume.

An Attribute can exist without being a ProductOption. Example: Screen Weight is a specification, not a shopper selection. The same attribute can become a ProductOption on another product when that product is sold in multiple sizes.

### 5.2 ProductOptionValue

The allowed value for one option on one product. It may reference an AttributeAllowedValue or hold a product-specific custom value.

Proposed fields:
- Id, StoreId, ProductId, ProductOptionId
- AttributeAllowedValueId nullable
- Value, NormalizedValue, SortOrder
- SwatchKind, SwatchHex, SwatchMediaAssetId (where appropriate)

Use a composite key/FK including StoreId and ProductId to prevent linking another store's value.

### 5.3 ProductVariant

A concrete valid, purchasable combination. Proposed fields:
- Id, StoreId, ProductId
- SKU, Barcode/GTIN or identifier association
- CombinationKey (canonical and unique per product)
- Price (nullable override; inherits Product base price when absent)
- CompareAtPrice (nullable; independently settable)
- IsActive, SortOrder, RowVersion

A variant owns or references its inventory identity, option values, specific attributes, and media links. A displayed discount percentage is derived from the applicable prices; do not store a percentage as the source of truth.

For promotions that must target a color across several sizes, introduce a separate Promotion capability with explicit target links (Product, ProductVariant, Category, or ProductOptionValue). A ProductOptionValue target allows a campaign to apply to every valid variant selecting that color without duplicating a promotion row on every size. Keep compare-at/reference price distinct from campaign rules; checkout must resolve the final price once and snapshot the applied promotion and amount on the order line.

### 5.4 ProductVariantOptionValue

A relational link between ProductVariant and ProductOptionValue. The variant must contain exactly one value for every required ProductOption, and no value from a different product/store.

Only real, valid, sellable combinations are persisted. Do not create the full Cartesian product automatically and mark invalid combinations later.

### 5.5 Optional variants and product groups

Keep the existing Optional Variant Model:
- Simple Product: Product-level SKU/price/inventory, no ProductVariant required.
- Variant-enabled Product: one or more ProductVariant records, each with distinct sellable identity and inventory.

A separate ProductGroup/ProductGroupMember can group distinct Products/models into one storefront presentation when the models are related but are not true variants of the same product. ProductGroup is not a ProductVariant and is not a merchandising Collection.

### 5.6 ProductCategoryAssignment and ProductCollection

A Product has one primary Category for existing navigation and reporting compatibility, but the target may also allow additional category assignments through ProductCategoryAssignment:
- StoreId, ProductId, CategoryId
- IsPrimary, SortOrder
- Unique (StoreId, ProductId, CategoryId)
- At most one primary assignment per Product

This mapping is separate from the global CommerceTaxonomyCategory. A merchant can classify a product in multiple store-owned categories while preserving one primary category for canonical navigation and SEO.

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

The invariant is that an InventoryItem represents exactly one sellable identity: either a simple Product or a specific ProductVariant, never both. InventoryLevel owns the quantities for each location; Available is derived as OnHand - Reserved.

This is a later-stage extension, not an instruction to replace the current InventoryItem implementation immediately. A migration would create a default location per Store and migrate each current stock balance to one InventoryLevel. Checkout, returns, stock counts, inventory adjustments, and reservation workers must be updated as one coordinated work package.

## 9. Storefront configuration

### 9.1 StoreVerticalProfile

A one-to-one configuration containing PrimaryVerticalId, template defaults, and the versioned vertical configuration. Vertical-specific configuration must be schema-validated.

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
| ProductSpecification | Keep readable as legacy data; map known fields into typed AttributeDefinition values gradually | Parallel migration |
| ProductOption | Preserve and link to reusable AttributeDefinition | Extend |
| ProductVariant | Preserve IDs and combinations; add CompareAtPrice and identifier/media/typed-attribute links | Extend |
| ProductVariantOptionValue | Backfill ProductOptionValue rows and link them; preserve old text for audit/recovery during transition | Extend |
| ProductImage | Preserve URLs and create MediaAsset/ProductMedia associations | Additive migration |
| InventoryItem | Preserve current single-balance semantics until InventoryLocation/InventoryLevel is ready | Later split |
| CartItem / OrderItem | Preserve VariantId and order snapshots; expand snapshots only for agreed downstream requirements | Preserve/extend |
| Storefront components | Replace name/slug checks with explicit StoreTheme/template resolution | Frontend refactor |

## 11. Required constraints and indexes

The final physical model must define, at minimum:

1. Store-scoped unique codes for merchant-owned categories, attributes, products, options, and SKUs.
2. Composite foreign keys containing StoreId for every relationship between store-owned entities.
3. Unique product/variant option combinations per StoreId + ProductId.
4. One selected ProductOptionValue per ProductOption for each variant.
5. Exactly one typed value representation appropriate to AttributeDefinition.DataType.
6. Valid value ownership: a Product/Variant may only reference an attribute definition visible to its Store.
7. Valid inventory identity: simple Product OR ProductVariant, never both.
8. Unique InventoryLevel per InventoryItem + InventoryLocation.
9. Unique domain mapping for active Store domains.
10. Optimistic concurrency tokens for mutable stock, product, variant, and configuration aggregates where concurrent updates are expected.

Do not add a database-level foreign key to a global table unless its ownership and delete/update lifecycle are clear.

## 12. Migration sequence — expand, backfill, validate, contract

**M0 — Snapshot and safety**
- Verify current main, migration list, SQL Server model snapshot, representative database data, and backup/restore path.
- Record row counts and tenant ownership distributions for affected tables.
- No destructive DDL.

**M1 — Vertical and taxonomy foundation**
- Add CommerceVertical, capability catalog, taxonomy definitions, and StoreVerticalProfile.
- Seed platform templates idempotently.
- Do not rename or replace existing Categories.

**M2 — Attribute foundation**
- Add AttributeDefinition, AttributeAllowedValue, CategoryAttributeRule, ProductAttributeValue, and VariantAttributeValue.
- Keep ProductSpecification as the legacy source until individual values are mapped and validated.

**M3 — Option/variant enrichment**
- Add ProductOption.AttributeDefinitionId and ProductOptionValue.
- Backfill existing text values from ProductVariantOptionValue into ProductOptionValue; map each existing variant to the new referenced value.
- Add ProductVariant.CompareAtPrice and approved identifiers/media links.
- Do not synthesize default variants.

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
