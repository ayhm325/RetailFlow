# Commerce Reference Architecture Study

**Status:** Research complete — target architecture proposed; implementation approval is separate  
**Date:** 2026-12-22  
**Repository baseline:** `main` @ `ce338fb0049fae4b23415cc2e7b98248319735b8`  
**Working branch:** `docs/reference-architecture-target-erd`

> **Post-ADR-019 reference notice (2026-12-24):** The platform comparisons and general commerce patterns in this study remain useful supporting research. However, its O-01 recommendation to retain Store as the commercial tenant and defer MerchantAccount is superseded by accepted ADR-019 D1/D5; its original Store-only tenancy baseline is historical. Do not use the old O-01 recommendation as current architecture authority. See [ADR-019](./adr/ADR-019-ADR-018-Model-C-Amendment.md), the [Model C Target Domain Model](../00-governance/ADR-018-Target-Domain-Model.md), and the [Post-ADR-019 M0-OP4 Review](../00-governance/ADR-018-Post-ADR019-Architecture-Review.md).

> **Post-ADR-019 reference notice (2026-12-24):** The platform comparisons and general commerce patterns in this study remain useful supporting research. However, its O-01 recommendation to retain Store as the commercial tenant and defer MerchantAccount is superseded by accepted ADR-019 D1/D5; its original Store-only tenancy baseline is historical. Do not use the old O-01 recommendation as current architecture authority. See [ADR-019](./adr/ADR-019-ADR-018-Model-C-Amendment.md), the [Model C Target Domain Model](../00-governance/ADR-018-Target-Domain-Model.md), and the [Post-ADR-019 M0-OP4 Review](../00-governance/ADR-018-Post-ADR019-Architecture-Review.md).

## 1. Purpose and scope

This study translates the approved product direction into an evidence-based architecture for RetailFlow:

> RetailFlow is a multi-tenant, multi-vertical commerce SaaS platform ("mini-Shopify"). Merchants create independently branded stores, select a primary business vertical, configure their storefront, and use a shared commerce core with vertical-specific capabilities.

The study covers the data and domain foundations needed for that direction. It does not authorize schema changes, migrations, application-code changes, infrastructure changes, or production deployment.

The target must support at least these validation scenarios:

1. An electronics store selling monitors, laptops, peripherals, and components.
2. A fashion store selling products with color, size, material, and fit.
3. A grocery store selling products by unit or weight, with batch/expiry capabilities added by a vertical module.
4. A pet store with pet-type, age, food, and size-specific merchandising.

All scenarios must use the same shared Product, Catalog, Variant, Pricing, Cart, Checkout, Order, and tenant-isolation foundations. Vertical-specific operational workflows must remain in bounded modules rather than becoming conditional branches throughout the shared core.

## 2. Repository baseline — observed, not inferred

The following findings were checked against the current `main` tree at the baseline SHA above.

| Area | Observed implementation | Architectural implication |
|---|---|---|
| Application shape | Layered .NET Product Host with API, Application, Domain, and Infrastructure projects; React/TypeScript frontend | Retain the existing stack and evolve module boundaries incrementally. This is not currently a microservices system. |
| Persistence | One SQL Server-backed `RetailFlowDbContext`; 41 DbSet declarations; 49 Product Host EF Core migration classes | Existing schema is substantial. Prefer additive, staged migrations over a rewrite. |
| Tenant data scope | Store-owned entities and composite relationships commonly include `StoreId`; route resolution and identity scope establish the active store | `StoreId` is the current effective isolation key. Preserve it unless a separately approved organization/account model requires a change. |
| Store type | `StoreType` is `Physical` or `OnlineOnly` | This is fulfillment/physical-presence behavior, not a commerce vertical. Do not overload it with Electronics/Fashion/Grocery. |
| Store identity | Store name, slug, logo URL, primary color, contact details, currency, timezone, and fulfillment settings | Branding exists, but a theme/page/domain configuration system is not yet present as a complete tenant-configurable feature. |
| Catalog | Store-scoped Category, Brand, Product, ProductImage, ProductSpecification, ProductOption, ProductVariant, and ProductVariantOptionValue | Useful foundation, but attribute definitions and option values are not yet reusable, typed catalog metadata. |
| Specifications | ProductSpecification stores group, name, and value as text | Suitable for simple display data; insufficient as the only model for typed filtering, units, validation, localized dictionaries, or variant-specific specifications. |
| Variants | ProductVariant stores SKU, combination key, option summary, optional price override, active state, and ordering | Retain the optional-variant approach. Add missing variant-level commerce and merchandising capabilities without forcing a synthetic default variant on simple products. |
| Variant values | ProductVariantOptionValue stores the chosen value as normalized text linked to a product option | Move toward controlled option values and reusable definitions; retain the current rows during migration until all references are verified. |
| Variant pricing | ProductVariant has an optional price override; it has no independent CompareAtPrice column | Variant-specific sale/reference pricing is incomplete. Add a first-class compare-at/reference price in a future additive change. |
| Product media | ProductImage is linked to Product, not to a Variant | Add media-to-variant associations so color selection can update the gallery without duplicating the underlying media asset. |
| Inventory | InventoryItem identifies a Product and optionally a Variant; OnHand and Reserved are stored directly, without a location dimension | Current single-balance-per-sellable-item design is adequate for the existing scope. Multi-location stock needs a deliberate InventoryItem/InventoryLevel design. |
| Commerce history | CartItem and OrderItem already carry optional VariantId; OrderItem snapshots SKU, variant summary, unit price, quantity, and line total | Preserve the order snapshot principle and existing historical data. |
| Catalog filtering | Public catalog query contracts contain fixed electronics-oriented facets such as CPU/GPU brand, RAM capacity/type, and SSD capacity | Replace the fixed facet contract over time with category/attribute-driven filters. Keep electronics-specific facets as one vertical configuration, not as universal API fields. |
| Storefront presentation | Some frontend theme, navigation, favicon, and fallback behavior is keyed specifically to NexaCore identity | Move behavior to explicit StoreTheme/Template configuration rather than relying on store name or slug detection. |
| Variant editor | The current React variant editor has a client-side cap of 100 variants | Do not copy Shopify's numeric limit as an arbitrary platform constraint. Define a RetailFlow limit through measured performance, validation, and capability configuration. |

### Key source evidence in RetailFlow

- [Store.cs](https://github.com/ayhm325/RetailFlow/blob/ce338fb0049fae4b23415cc2e7b98248319735b8/src/RetailFlow.Domain/Stores/Store.cs)
- [StoreType.cs](https://github.com/ayhm325/RetailFlow/blob/ce338fb0049fae4b23415cc2e7b98248319735b8/src/RetailFlow.Domain/Stores/StoreType.cs)
- [Product.cs](https://github.com/ayhm325/RetailFlow/blob/ce338fb0049fae4b23415cc2e7b98248319735b8/src/RetailFlow.Domain/Catalog/Product.cs)
- [ProductVariant.cs](https://github.com/ayhm325/RetailFlow/blob/ce338fb0049fae4b23415cc2e7b98248319735b8/src/RetailFlow.Domain/Catalog/ProductVariant.cs)
- [ProductImage.cs](https://github.com/ayhm325/RetailFlow/blob/ce338fb0049fae4b23415cc2e7b98248319735b8/src/RetailFlow.Domain/Catalog/ProductImage.cs)
- [ProductSpecification.cs](https://github.com/ayhm325/RetailFlow/blob/ce338fb0049fae4b23415cc2e7b98248319735b8/src/RetailFlow.Domain/Catalog/ProductSpecification.cs)
- [InventoryItem.cs](https://github.com/ayhm325/RetailFlow/blob/ce338fb0049fae4b23415cc2e7b98248319735b8/src/RetailFlow.Domain/Inventory/InventoryItem.cs)
- [Order.cs](https://github.com/ayhm325/RetailFlow/blob/ce338fb0049fae4b23415cc2e7b98248319735b8/src/RetailFlow.Domain/Orders/Order.cs)
- [PublicCatalogQueryService.cs](https://github.com/ayhm325/RetailFlow/blob/ce338fb0049fae4b23415cc2e7b98248319735b8/src/RetailFlow.Infrastructure/Catalog/PublicCatalogQueryService.cs)
- [ProductDetailsPage.tsx](https://github.com/ayhm325/RetailFlow/blob/ce338fb0049fae4b23415cc2e7b98248319735b8/web/src/features/storefront/pages/ProductDetailsPage.tsx)
- [MerchantProductVariantsDialog.tsx](https://github.com/ayhm325/RetailFlow/blob/ce338fb0049fae4b23415cc2e7b98248319735b8/web/src/features/merchant/components/products/MerchantProductVariantsDialog.tsx)

### Latest main reconciliation — electronics template provisioning

The current `main` change set (merge `ce338fb0049fae4b23415cc2e7b98248319735b8`, PR #109) makes the Electronics starter taxonomy explicitly optional and additive-only. `CreateStoreAsync` does not seed it; `AddMissing` never overwrites merchant customizations; an integration test verifies both. This reinforces the vertical-neutral platform direction, but does not add `CommerceVertical`, `StoreVerticalProfile`, or the general template engine. The initial reference-study code inspection predates these three commits; source observations about Store, Product, ProductVariant, ProductSpecification, and InventoryItem remain unchanged.

### Baseline documentation drift

At the start of this review, some living data documents still pointed to an older commit (`69c385...`) or an older migration count (44). This documentation PR reconciles the Data Dictionary, Database Architecture and EF Migrations documents to current `main` @ `ce338fb0049fae4b23415cc2e7b98248319735b8` (41 DbSet declarations and 49 migration classes). Dated security/audit/phase snapshots remain historical by design; they are not rewritten as current evidence. The original inspection SHA and the latest three-commit PR #109 change are separately identified in the data-model review.

## 3. Reference projects and what was actually examined

The references are used for architectural patterns and domain behavior. Their database schemas and source code are not copied into RetailFlow.

### 3.1 nopCommerce — closest implementation reference for .NET commerce

**Why it is relevant:** nopCommerce is an established ASP.NET Core commerce application with a relational persistence model, store configuration, product attributes, attribute combinations, and warehouse inventory concepts. It is the closest technical comparison for RetailFlow's stack and commerce lifecycle.

Inspected source concepts at nopCommerce commit `c3ad3693b2973589b3cb7c94c6baa91e012d6485`:

- `ProductAttribute` and `ProductAttributeMapping`: definitions and product-level mappings are separate.
- `ProductAttributeValue`: supports value presentation metadata such as RGB color squares and image squares, as well as price/weight adjustments.
- `ProductAttributeCombination`: stores the resolved combination with SKU, MPN, GTIN, stock quantity, and an overridden price.
- `ProductWarehouseInventory`: represents product stock by warehouse.
- `ProductCategory`: models product-to-category assignment separately from the Product entity.

Official documentation describes product attributes such as size and color, combinations, and their effect on inventory and price. The multi-store documentation describes multiple storefronts/domains from one installation, with configurable catalog sharing.

**Patterns to reuse:**
- Separate reusable attribute definitions from product-specific mappings.
- Treat a sellable combination as a first-class unit with its own SKU and stock behavior.
- Model warehouse/location inventory explicitly when multi-location stock is required.
- Keep multi-store configuration separate from the core Product shape.

**Patterns not to copy blindly:**
- nopCommerce's combination representation includes XML. RetailFlow should keep a relational representation for option values and enforce relationships with SQL foreign keys.
- Attribute price adjustments are not a substitute for a full variant pricing model when each combination has an independent price, stock level, barcode, and media.
- Its legacy schema has its own product-type and store-mapping assumptions; it is a reference, not a migration target.

Sources:
- [Product attributes — nopCommerce documentation](https://docs.nopcommerce.com/en/running-your-store/catalog/products/product-attributes.html)
- [Multi-store — nopCommerce documentation](https://docs.nopcommerce.com/en/getting-started/advanced-configuration/multi-store.html)
- [ProductAttributeMapping.cs](https://github.com/nopSolutions/nopCommerce/blob/c3ad3693b2973589b3cb7c94c6baa91e012d6485/src/Libraries/Nop.Core/Domain/Catalog/ProductAttributeMapping.cs)
- [ProductAttributeValue.cs](https://github.com/nopSolutions/nopCommerce/blob/c3ad3693b2973589b3cb7c94c6baa91e012d6485/src/Libraries/Nop.Core/Domain/Catalog/ProductAttributeValue.cs)
- [ProductAttributeCombination.cs](https://github.com/nopSolutions/nopCommerce/blob/c3ad3693b2973589b3cb7c94c6baa91e012d6485/src/Libraries/Nop.Core/Domain/Catalog/ProductAttributeCombination.cs)
- [ProductWarehouseInventory.cs](https://github.com/nopSolutions/nopCommerce/blob/c3ad3693b2973589b3cb7c94c6baa91e012d6485/src/Libraries/Nop.Core/Domain/Catalog/ProductWarehouseInventory.cs)

### 3.2 Virto Commerce — strongest reference for extensible catalog metadata

**Why it is relevant:** Virto's Catalog module is organized around catalog products, categories, properties, property values, variations, and module boundaries. It demonstrates a more extensible product-information model than a fixed collection of columns.

Inspected source concepts at Virto Catalog module commit `05e01eca1317a44ec7378beb9fd4ed4e25590b19`:

- `CatalogProduct` carries catalog/category identity, product type, SKU-like code, GTIN, and a main-product relationship for variations.
- `Variation` extends the product model and represents a product variation.
- `Property` has value type, category association, required/multivalue/multilanguage flags, unit-of-measure metadata, validation rules, and dictionary behavior.
- `PropertyValue` carries typed value metadata, language, unit, and optional color code.
- `Category` can own properties and inherit them from parent/category-level definitions.
- The Catalog module exposes distinct search, indexing, property, and configuration services.

Virto's published product-variation capability also describes dynamically updating valid options as a shopper selects values; its multi-store capability describes independent storefront configuration with shared commerce services.

**Patterns to reuse:**
- Category-driven properties and reusable attribute metadata.
- Explicit property value types, units, dictionaries, validation, and localization.
- A clear relationship between a main product and its variations.
- Separate modules and services for catalog concerns.

**Patterns not to copy blindly:**
- A deeply inheritable property framework can become costly to query and reason about if introduced without a bounded MVP.
- A general-purpose property system must not replace strongly typed commerce concepts such as money, inventory reservations, SKU identity, order snapshots, or payment state.

Sources:
- [CatalogProduct.cs](https://github.com/VirtoCommerce/vc-module-catalog/blob/05e01eca1317a44ec7378beb9fd4ed4e25590b19/src/VirtoCommerce.CatalogModule.Core/Model/CatalogProduct.cs)
- [Variation.cs](https://github.com/VirtoCommerce/vc-module-catalog/blob/05e01eca1317a44ec7378beb9fd4ed4e25590b19/src/VirtoCommerce.CatalogModule.Core/Model/Variation.cs)
- [Property.cs](https://github.com/VirtoCommerce/vc-module-catalog/blob/05e01eca1317a44ec7378beb9fd4ed4e25590b19/src/VirtoCommerce.CatalogModule.Core/Model/Property.cs)
- [PropertyValue.cs](https://github.com/VirtoCommerce/vc-module-catalog/blob/05e01eca1317a44ec7378beb9fd4ed4e25590b19/src/VirtoCommerce.CatalogModule.Core/Model/PropertyValue.cs)
- [Category.cs](https://github.com/VirtoCommerce/vc-module-catalog/blob/05e01eca1317a44ec7378beb9fd4ed4e25590b19/src/VirtoCommerce.CatalogModule.Core/Model/Category.cs)
- [Product variations and options](https://virtocommerce.com/features/product-variations)
- [Multi-store management](https://virtocommerce.com/features/multi-store)

### 3.3 Shopify — official reference for product/variant behavior

**Why it is relevant:** Shopify documents a clear separation between Product, Product Options, Option Values, ProductVariant, and Media. Its current Admin GraphQL documentation explicitly describes variant-level inventory, prices, barcodes, and variant-specific media.

**Patterns to reuse:**
- One Product can expose several options such as size, color, material, or weight.
- A valid combination of option values is represented by a ProductVariant.
- Variant-specific price, compare-at price, inventory, barcode/SKU, and media belong to the variant-level commerce record or its associated inventory/media records.
- Product media can be associated with particular variants without copying the underlying media file.
- Category metafields demonstrate reusable attribute/option values instead of repeating arbitrary text everywhere.

**Patterns not to copy blindly:**
- Shopify's platform limits are Shopify operational constraints, not RetailFlow requirements.
- A limit such as 2,048 variants must not be adopted without RetailFlow load tests, UX tests, database measurements, and an explicit product decision.
- A collection/grouping feature is not the same concept as a true sellable variant.

Sources:
- [Shopify Product object](https://shopify.dev/docs/api/admin-graphql/latest/objects/Product)
- [Shopify ProductVariant object](https://shopify.dev/docs/api/admin-graphql/latest/objects/ProductVariant)
- [Adding variants](https://help.shopify.com/en/manual/products/variants/add-variants)
- [Variant-specific media association](https://shopify.dev/docs/api/admin-graphql/latest/mutations/productVariantAppendMedia)

### 3.4 Microsoft — SaaS tenancy and isolation reference

Microsoft's SaaS guidance emphasizes that tenants are distinct from users; a tenant often represents a customer organization with multiple users. It also treats isolation as a continuum across application, data, and infrastructure resources rather than a single mandatory deployment model.

**Patterns to reuse:**
- Define the commercial tenant boundary explicitly before deciding where TenantId appears.
- Choose shared, database-per-tenant, or hybrid storage based on isolation, cost, scale, schema-management, and restore requirements.
- Preserve tenant-aware authorization and data scoping even when resources are shared.
- Do not assume that a tenant must equal one user.

Sources:
- [Architect multitenant solutions](https://learn.microsoft.com/en-us/azure/architecture/guide/multitenant/overview)
- [Tenancy models for a multitenant solution](https://learn.microsoft.com/en-us/azure/architecture/guide/multitenant/considerations/tenancy-models)
- [Multitenant SaaS database tenancy patterns](https://learn.microsoft.com/en-us/azure/azure-sql/database/saas-tenancy-app-design-patterns)

## 4. Reference comparison

| Concern | nopCommerce | Virto Commerce | Shopify | RetailFlow direction |
|---|---|---|---|---|
| Core product | Product with product type and attribute system | CatalogProduct with product type and properties | Product | Keep a stable Product aggregate in the shared core |
| Category model | Category + product mapping | Catalog/category with property inheritance | Product taxonomy/category | Platform taxonomy plus store-managed categories mapped to it |
| Attributes | Attribute definitions, mappings, values | Typed properties, dictionaries, units, validation | Category metafields and product data | Typed AttributeDefinition + CategoryAttributeRule + typed values |
| Options | Product attribute mappings/values | Variation properties | Product options and option values | ProductOption linked to an AttributeDefinition |
| Sellable variant | Attribute combination record | Variation product | ProductVariant | First-class ProductVariant with relational option-value links |
| Variant commerce data | Combination SKU, stock, price override | Variation is a product-like record | Variant price, compare-at, inventory, barcode, media | Variant-level price/reference price, SKU/identifiers, stock, and media |
| Inventory location | Product warehouse inventory | Inventory handled by inventory modules | InventoryItem/InventoryLevel by location | Introduce explicit location/level model when multi-location is in scope |
| Storefront model | Multiple stores in one installation | Multiple storefronts with store-specific configuration | Storefront and theme system | Store-scoped theme/template/page configuration |
| Extensibility | Plugin/platform extensions | Modular catalog and services | APIs, metafields, category taxonomy | Shared core plus bounded vertical capabilities |

## 5. Recommended RetailFlow target principles

### P-01. Keep the commerce core vertical-neutral

The shared core owns identity, store lifecycle, catalog primitives, product/variant identity, pricing, inventory, cart, checkout, orders, returns, and customer data.

Vertical-specific workflows belong in dedicated modules. An electronics-specific warranty or a grocery expiry/batch workflow must not become a global required Product column.

### P-02. Keep StoreType separate from Vertical

- StoreType remains Physical / OnlineOnly (or its future fulfillment equivalent).
- Vertical identifies a business category such as Electronics, Fashion, Grocery, Pets, or Furniture.
- A Store has one PrimaryVertical for onboarding/templates; this does not prevent merchants from creating other supported categories or selling cross-category products.
- Capabilities are enabled explicitly per store, rather than inferred from the store name or URL.

### P-03. Separate four catalog concepts

1. **Attribute** — a typed fact describing a product or variant (e.g., resolution, material, weight).
2. **Option** — a selectable dimension exposed to the shopper (e.g., color, size, capacity).
3. **Variant** — a concrete valid combination of option values that can be purchased and inventoried.
4. **Product Group** — an optional presentation group for distinct products/models that should appear together, without pretending they are the same SKU family.

An attribute is not automatically an option, and an option is not automatically a separate product.

### P-04. Keep variants optional

Preserve the accepted Optional Variant Model recorded in ADR-MD-07. Simple products stay simple; variant-enabled products create only real, valid, sellable combinations. Do not migrate every product to a synthetic default variant.

### P-05. Use typed attributes, not an unbounded property bag

AttributeDefinition should declare a data type, optional unit, allowed values, validation, localization, and filter/search behavior. Product/variant values must be validated against the definition. Store arbitrary JSON only for bounded extension/configuration payloads, not as the authoritative representation of money, stock, SKU, or order state.

### P-06. Variants own sellable identity

A variant must be able to own:
- SKU and optional barcode/MPN identifiers;
- price and compare-at/reference price;
- inventory identity and availability;
- option values;
- variant-specific specifications;
- links to one or more media assets;
- active/published state.

Discount campaigns and scheduled promotions should be modeled separately from a stored percentage. A displayed discount percentage is derived from the applicable regular and sale price. Campaigns that apply to one color across multiple size variants should target the ProductOptionValue (for example, Color=Black) through a separate Promotion capability, rather than persisting repeated discount percentages on the Product.

### P-07. Media assets are reusable; associations are scoped

Store a media asset once, then associate it with the product, variant, swatch, category, or storefront section as appropriate. A multicolor swatch may use an image asset; a solid-color swatch may use a validated color value. Do not represent multicolor with a single arbitrary HEX color.

### P-08. Preserve tenant isolation at every layer

All merchant-owned tables carry StoreId (or a rigorously derived store ownership path). Composite foreign keys and unique indexes should include StoreId where required. Queries and authorization still require tenant-aware scope checks; database constraints are an additional integrity layer, not a replacement for authorization.

### P-09. Storefront design is configuration, not tenant-specific code

A Store selects a versioned template and theme configuration. Pages are composed from a curated set of validated sections. Do not allow arbitrary tenant-supplied HTML/CSS/JavaScript as the initial Page Builder design.

## 6. Decisions and questions that remain open

| ID | Question | Recommended default | Why it remains open |
|---|---|---|---|
| O-01 | Is the commercial Tenant the Store, or can one merchant organization own multiple stores? | Keep StoreId as the isolation boundary for the first architecture evolution; add a MerchantAccount/Organization only when shared users, billing, or multiple stores per merchant are a confirmed requirement. | Current Identity and domain scope are Store-centric; changing this affects memberships, authorization, billing, and every data boundary. |
| O-02 | Can a store have multiple verticals? | One PrimaryVertical plus enabled capabilities and unrestricted merchant-created categories within supported capabilities. | Avoids overfitting onboarding while not making vertical selection a hard product restriction. |
| O-03 | Is the taxonomy global or store-specific? | Platform-owned taxonomy nodes with store-owned Category rows mapped to optional taxonomy nodes. | Merchants must retain control of their category tree and names. |
| O-04 | Are attribute definitions reusable globally or custom per store? | Support both platform definitions and store-owned definitions with explicit scope. | Requires ownership, visibility, and safe reuse rules. |
| O-05 | How many options/variants may a product have? | Configurable bounded limit; no vendor limit copied without measurement. | Current editor caps at 100; future bulk APIs and query plans need performance testing. |
| O-06 | When do we add inventory locations? | Keep current single-balance behavior while designing a migration path to InventoryLocation/InventoryLevel. | Multi-location impacts every reservation, stock count, return, adjustment, and order fulfillment flow. |
| O-07 | When are plans, billing, and usage limits introduced? | Separate SaaS Platform module after core catalog design. | SaaS billing is not a property of Store/Product and should not complicate the first catalog migration. |

## 7. Recommended implementation sequence

1. **Architecture sign-off:** approve the target principles and close O-01/O-02 before introducing a new tenant/account table.
2. **Vertical and taxonomy foundation:** create global vertical/capability/taxonomy definitions and a store vertical profile; keep existing categories.
3. **Attribute foundation:** add typed definitions, allowed values, category rules, and product/variant values.
4. **Variant enrichment:** add controlled option values, compare-at price, identifiers, and variant media associations.
5. **Dynamic catalog query:** replace fixed electronics-only filters with category/attribute-driven facets while preserving electronics behavior.
6. **Storefront configuration:** remove store-name-based design detection and resolve theme/template by explicit Store configuration.
7. **Location inventory:** split SKU identity from per-location stock only when operational requirements and a full migration test are ready.
8. **Vertical modules:** prove Electronics and Fashion end-to-end, then add Grocery and Pets capabilities without changing the shared Product contract.

## 8. Validation gates before schema implementation

No production migration should begin until all of the following are demonstrated:

- The target ERD has no tenant-crossing foreign keys or ambiguous ownership.
- Simple products and existing variant-enabled products both retain their purchase path.
- Historical OrderItem snapshots remain valid after Product/Variant edits or deactivation.
- Price inheritance and variant compare-at behavior are deterministic.
- Invalid variant combinations cannot be created or purchased.
- Variant media and multicolor swatches resolve without copying asset bytes.
- Attribute values are type-checked and queryable for category-driven facets.
- A store can use an Electronics template and a Fashion template without shared-core code branching.
- Existing SQL Server migrations apply to a fresh database and upgrade a representative existing database.
- Unit, SQL integration, API contract, frontend, Playwright, tenant-isolation, and load tests pass.

## 9. Decision

Use **nopCommerce as the closest .NET commerce implementation reference**, **Virto Commerce as the catalog extensibility reference**, **Shopify as the product/variant behavior reference**, and **Microsoft Learn as the SaaS tenancy reference**.

RetailFlow should adapt the verified domain patterns while retaining its current .NET/EF Core/SQL Server foundation. This is a reference-driven redesign, not a source-code or database-schema copy.

The proposed logical ERD is in [Target Data Model and ERD](../05-data/Target-Data-Model-and-ERD.md). The related architecture decision is [ADR-018](./adr/ADR-018-Multi-Vertical-Commerce-Core-and-Catalog.md).
