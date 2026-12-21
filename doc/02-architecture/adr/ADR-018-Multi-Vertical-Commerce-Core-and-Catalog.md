# ADR-018: Multi-Vertical Commerce Core and Catalog Architecture

**Status:** Proposed — product direction approved; technical model requires review  
**Date:** 2026-12-22  
**Owner / Approver:** Project Owner  
**Supersedes:** The electronics-only interpretation of ADR-011; it does not remove the optional Electronics starter template.

## Context

The product owner approved positioning RetailFlow as a multi-tenant, multi-vertical commerce SaaS ("mini-Shopify"). Merchants must be able to operate independently branded stores for different retail sectors (for example Electronics, Fashion, Grocery, and Pets) using a shared platform.

The current Product Host already supports store-scoped commerce, catalog entities, optional variants, inventory, carts, checkout, orders, returns, and COD financial operations. However, the current catalog and storefront include electronics-specific facets and NexaCore-specific UI behavior. The current StoreType enum represents Physical vs OnlineOnly and must not be repurposed as a vertical.

## Decision drivers

- Keep the existing .NET / EF Core / SQL Server / React foundation.
- Preserve current StoreId isolation and historical commerce records.
- Avoid an electronics-only Product schema.
- Separate product attributes, shopper options, sellable variants, and product groups.
- Enable typed category-driven metadata and filtering.
- Keep vertical-specific operational workflows in bounded modules.
- Make store branding/theme/page configuration data-driven rather than inferred from store names.
- Prefer additive, verifiable schema evolution over a full database rewrite.

## Decision

1. RetailFlow's shared core will be vertical-neutral.
2. Each Store will have a PrimaryVertical profile that supplies onboarding defaults, taxonomy suggestions, and capability defaults. The primary vertical is not a permanent restriction on which categories the merchant may sell.
3. Vertical-specific behavior will be enabled through explicit capabilities/modules and will not be implemented as scattered checks on Store name, slug, or StoreType.
4. Catalog will distinguish:
   - Attribute: a typed product/variant fact;
   - Option: a shopper-selectable dimension;
   - Variant: a valid sellable combination with its own sellable identity;
   - ProductGroup: an optional presentation grouping for distinct Products that should appear together.
5. Product variants remain optional. Simple Products remain simple; no synthetic default Variant migration is required.
6. A Variant must be able to own SKU/identifier, price and compare-at price, stock identity, variant-specific attributes, and variant media associations.
7. Store-owned catalog entities remain Store-scoped. Cross-store foreign-key relationships are invalid.
8. The current StoreId-based tenant boundary is retained for the first architecture evolution. A separate MerchantAccount/Organization entity is deferred until multi-store-per-account/shared membership/billing requirements are confirmed.
9. Implementation must follow the staged target model in [Target Data Model and ERD](../../05-data/Target-Data-Model-and-ERD.md), following the reference evaluation in [Commerce Reference Architecture Study](../Commerce-Reference-Architecture-Study.md).

## Alternatives considered

### A. Keep RetailFlow electronics-only
Rejected by the product owner. It does not match the approved mini-Shopify direction.

### B. Create a separate application/database schema per vertical inside the current product
Rejected as the default. It duplicates shared commerce behavior and makes cross-vertical core changes expensive. A bounded vertical module may own specialized tables without forking the whole platform.

### C. Make every product a Variant and every field a generic JSON property
Rejected. It adds migration complexity for simple products and weakens SQL constraints/queryability for money, stock, identifiers, and order history.

### D. Hard-code vertical-specific columns and filters into Product and CatalogProductsQuery
Rejected. It couples the shared contract to one sector and makes every new vertical expand all shared DTOs and queries.

### E. Copy a reference project's complete schema
Rejected. The reference projects differ in licensing, domain assumptions, normalization, tenancy, and persistence strategies. Reuse architectural patterns; design a RetailFlow-specific schema against current code and invariants.

## Consequences

### Positive
- Electronics and Fashion can be represented by the same catalog model.
- Variant-specific merchandising is explicit and relational.
- New verticals can add capabilities without expanding the universal Product table.
- Existing StoreId isolation, optional variants, and order snapshots can be retained.

### Costs and risks
- Attribute and taxonomy definitions require governance, validation, localization, and indexing.
- Existing ProductSpecification and ProductVariantOptionValue data need careful mapping.
- Variant media and per-variant compare-at prices require additive schema and API changes.
- Multi-location inventory is a separate cross-cutting migration.
- The Store-versus-MerchantAccount boundary remains a product decision before shared memberships or multi-store billing.

## Implementation constraints

- No destructive migrations during the first catalog evolution.
- No JSON as the authoritative storage for money, SKU, inventory, order state, or core variant relationships.
- No variant Cartesian-product generation unless the merchant explicitly requests it and all resulting combinations are valid.
- No image/media duplication when associating a gallery with a variant.
- No change to OrderItem historical snapshots without a dedicated migration and regression tests.
- No per-store custom source-code forks as the default customization model.

## Evidence and references

- Current RetailFlow baseline: `main` @ `0bab05785b023bc61ba203d3b2c6788e58c42a73`.
- [Commerce Reference Architecture Study](../Commerce-Reference-Architecture-Study.md).
- [Target Data Model and ERD](../../05-data/Target-Data-Model-and-ERD.md).
- Microsoft: [Tenancy models](https://learn.microsoft.com/en-us/azure/architecture/guide/multitenant/considerations/tenancy-models).
- Shopify: [Product](https://shopify.dev/docs/api/admin-graphql/latest/objects/Product) and [ProductVariant](https://shopify.dev/docs/api/admin-graphql/latest/objects/ProductVariant).
- nopCommerce: [Product attributes](https://docs.nopcommerce.com/en/running-your-store/catalog/products/product-attributes.html).
- Virto Commerce: [Product variations](https://virtocommerce.com/features/product-variations).

## Approval boundary

The product direction in Context is owner-approved. This ADR's logical technical decisions remain **Proposed** until the owner approves the target data model, including the open Store-versus-MerchantAccount cardinality decision. No application implementation or EF Core migration is authorized by this ADR alone.
