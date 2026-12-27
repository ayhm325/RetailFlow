# ADR-018: Multi-Vertical Commerce Core and Catalog Architecture

**Status:** **Accepted — Owner Approved (`2026-12-27`)** *(amended in Decisions `6–12` by accepted `ADR-019`; `M0-OP4` closed; `M0 = HOLD`, `M1 = BLOCKED`, `PRODUCTION_READINESS = BLOCKED`)*
**Partial Amendment / Clarification Notice (`2026-12-24`; accepted `2026-12-27`):** [ADR-019](./ADR-019-ADR-018-Model-C-Amendment.md) is **Accepted** and supersedes the conflicting content of Decisions `6–12` only. Original Decisions `1`, `3`, `4`, and `13` were owner-approved on `2026-12-24`; scoped clarifications to Decisions `2` and `5` were owner-approved on `2026-12-24`. Following D4 concurrency hardening (PR #143 @ `a52b1e25185a759dcb6f060288ae6026c054be45`, CI `52097603339` `15/15`), the Project Owner formally accepted the complete reconciled `ADR-018` package on `2026-12-27` (`M0-OP4-Final-Acceptance-Readiness.md`). Acceptance closes `M0-OP4` only and does **not** authorize `M1` implementation or schema migrations.
**Date:** 2026-12-22  
**Owner / Approver:** Project Owner  
**Supersedes:** The electronics-only interpretation of ADR-011; it does not remove the optional Electronics starter template.

> **Post-ADR-019 authority note (2026-12-24):** Decision 13's three linked documents below predate the accepted Model C amendment and still contain Store-as-commercial-tenant recommendations. They are retained as historical/supporting evidence only where non-conflicting; they are not normative authority for the amended clauses. For the current Model C target, read [ADR-019](./ADR-019-ADR-018-Model-C-Amendment.md), the [proposed Target Domain Model](../../00-governance/ADR-018-Target-Domain-Model.md), the [proposed Implementation & Migration Roadmap](../../00-governance/ADR-018-Implementation-and-Migration-Roadmap.md), and the [Post-ADR-019 M0-OP4 Review](../../00-governance/ADR-018-Post-ADR019-Architecture-Review.md). This note does not accept Decisions 1–5 or 13 and does not authorize implementation.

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

1. RetailFlow's shared commerce core will be vertical-neutral across retail sectors. A Vertical is a business/product classification and an input to defaults, not a separate application, database, tenant, or SalesChannel. Common commerce invariants remain shared; sector-specific facts and behavior require explicit typed ownership and bounded capability/module boundaries. Do not create per-vertical schema/application forks, scatter vertical checks through core Product/API contracts, or use opaque JSON as the authoritative representation of integrity-sensitive commerce facts.
2. Each Store has exactly one `StoreVerticalProfile` carrying its effective `PrimaryVerticalId`, selection status, and versioned onboarding defaults. It supplies onboarding defaults, taxonomy suggestions, and capability defaults; it is not a permanent restriction on the categories the merchant may sell. Each Catalog has its own canonical `PrimaryVerticalId`. A Store may attach Catalogs from other verticals only when those verticals are explicitly listed in `StoreSupportedVerticals`. The Store's Default Catalog must match its profile's effective PrimaryVertical. Existing stores without an explicit merchant selection use the neutral `General Retail` fallback with `NeedsSelection`; this is not inferred from store names, slugs, or sample products. New-store onboarding requires an explicit vertical selection. A change to the selected PrimaryVertical is an explicit, audited operation that must provision/attach a compatible Default Catalog atomically; it must not reclassify a shared Catalog or rewrite historical commerce records.
3. Vertical-specific behavior will be enabled through explicit capabilities and bounded modules, not scattered checks on Store name, slug, theme, or StoreType. A Capability describes feature availability/activation at an explicit scope; a Module is a code/domain ownership boundary, and they are not necessarily one-to-one. Keep platform availability, vertical defaults, scoped enablement/configuration, any future commercial entitlement, and user/resource authorization separate. Vertical defaults and UI toggles never grant permission. Prefer a modular monolith in the current RetailFlow deployment as the initial shape; do not imply a dynamic plugin loader, arbitrary merchant code, per-vertical services, or a generic Capability registry without a justified use case.
4. Electronics starter taxonomy is optional, not a default for every new Store. Current store creation remains blank-by-default. The current optional helper provisions Store-owned Categories and Brands only; it is not a canonical taxonomy, Catalog, Product seed, or general vertical-template engine. Explicit provisioning must be additive-only, preserve merchant customizations, and be idempotent. Before exposing it to concurrent/retriable provisioning requests, serialize calls per Store or implement a bounded unique-conflict reconciliation protocol and prove the behavior with integration tests.
5. Catalog will distinguish:
   - Attribute: a typed product/variant fact;
   - Option: a shopper-selectable dimension;
   - Variant: a valid sellable combination with its own sellable identity;
   - ProductGroup: an optional Store-scoped storefront presentation grouping for distinct related Products that are not variants of the same Product. When implemented, its members reference StoreListings belonging to that Store. It is distinct from ProductVariant, ProductCollection, and sale Bundles/Kits; its physical schema and APIs are deferred to a separate future work package after Stage 3B.
6. Platform-level attribute templates will be separate from active store-owned StoreAttributeDefinition rows. Every Product/Variant attribute value references a Store-scoped definition; nullable mixed-scope attribute ownership is rejected.
7. Product.CategoryId remains the required primary category. Secondary category mappings, if required, are additive and must not duplicate the primary category.
8. Product variants remain optional. Simple Products remain simple; no synthetic default Variant migration is required.
9. A Variant must be able to own SKU/identifier, price and compare-at price, stock identity, variant-specific attributes, and variant media associations. Compare-at price inheritance must be explicit (inherit, override, or none).
10. Store-owned catalog entities remain Store-scoped. Cross-store foreign-key relationships are invalid.
11. Store remains the current tenant/isolation boundary. Current merchant users and invitations are Store-scoped. Defer MerchantAccount/Organization and StoreMembership until cross-store membership, ownership, or billing is confirmed; keep StoreId on operational data.
12. Keep ProductId required on InventoryItem. VariantId NULL means simple-product stock; non-NULL means the variant belonging to that same Store/Product. Multi-location inventory is deferred to a coordinated work package.
13. Any future implementation planning — only after explicit full-package owner acceptance, M0-OP4 closure, M0 GO, and separate M1 authorization — must follow this authority/evidence hierarchy:
   - **Accepted decision authority:** accepted [ADR-019](./ADR-019-ADR-018-Model-C-Amendment.md) is binding for original ADR-018 Decisions 6–12 that it explicitly amends. The separately owner-approved clarifications to original Decisions 2 and 5 apply only within their recorded scope and do not accept the complete ADR-018 package.
   - **Unamended decisions:** original ADR-018 Decisions 1, 3, 4, and 13 were owner-approved on 2026-12-24 within the scope recorded in the Owner Decision Proposal. Their approval is separate from formal acceptance of the complete ADR-018 document package.
   - **Logical target:** the [ADR-018 Target Domain Model](../../00-governance/ADR-018-Target-Domain-Model.md) defines the proposed logical Model C structure and is subordinate to accepted ADR decisions; it is not itself a physical schema or migration specification.
   - **Migration sequence:** the [ADR-018 Implementation & Migration Roadmap](../../00-governance/ADR-018-Implementation-and-Migration-Roadmap.md) is a proposed planning/verification sequence, not migration authorization or permission to start M1.
   - **Implemented application state:** the exact source commit, EF Core configurations, migrations, and tests establish what is implemented in the repository; documentation cannot substitute for inspection of those artifacts.
   - **Live database state:** only an authorized, timestamped, read-only inspection establishes deployed schema/data state. A DbContext declaration or model snapshot does not prove live database parity.
   - **Historical/supporting research:** the older [Target Data Model and ERD](../../05-data/Target-Data-Model-and-ERD.md), [Commerce Data Model Review](../../05-data/Commerce-Data-Model-Review-and-Decision-Register.md), and [Commerce Reference Architecture Study](../Commerce-Reference-Architecture-Study.md) remain useful only where non-conflicting; they are not normative ownership or migration authorities after ADR-019.
   All source, key/FK, migration, and live-database evidence must be revalidated against the exact implementation baseline before any M1 brief.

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

- Current RetailFlow baseline: `main` @ `ce338fb0049fae4b23415cc2e7b98248319735b8`.
- [Commerce Reference Architecture Study](../Commerce-Reference-Architecture-Study.md).
- [Target Data Model and ERD](../../05-data/Target-Data-Model-and-ERD.md).
- Microsoft: [Tenancy models](https://learn.microsoft.com/en-us/azure/architecture/guide/multitenant/considerations/tenancy-models).
- Shopify: [Product](https://shopify.dev/docs/api/admin-graphql/latest/objects/Product) and [ProductVariant](https://shopify.dev/docs/api/admin-graphql/latest/objects/ProductVariant).
- nopCommerce: [Product attributes](https://docs.nopcommerce.com/en/running-your-store/catalog/products/product-attributes.html).
- Virto Commerce: [Product variations](https://virtocommerce.com/features/product-variations).

## Approval boundary

The product direction in Context is owner-approved. **Decisions `6–12` in this original record are partially superseded by accepted `ADR-019` (`2026-12-24`); consult that Amendment for the current binding rules in that scope.** The original technical package remains **Proposed**. Original Decisions `1`, `3`, `4`, and `13` were owner-approved on `2026-12-24`; scoped clarifications to original Decisions `2` and `5` were also owner-approved. In particular, the original Store-as-tenant and deferred MerchantAccount-membership wording is historical and is not the current direction for the amended clauses. The complete original `ADR-018` package remains `Proposed` pending final cross-document consistency review and separate formal package acceptance. No application implementation or EF Core migration is authorized by this ADR or by acceptance of the partial Amendment alone.
