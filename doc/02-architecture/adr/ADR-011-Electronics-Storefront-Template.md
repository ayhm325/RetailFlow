# ADR-011: Electronics Storefront Template for New Tenants

**Status:** Accepted (owner direction recorded 2026-12-09)  
**Date:** 2026-12-09  
**Owner / Approver:** Project owner (explicit approval in the project conversation)

> **Strategic Clarification (`2026-12-22`, Owner Decision):** RetailFlow is explicitly positioned as a **multi-vertical commerce platform ("mini-Shopify")** serving all types of retail (electronics, fashion, footwear, general commerce, etc.) with isolated tenants. This ADR defines the **initial electronics starter template** (`NexaCore`) only—it does **not** restrict RetailFlow's core domain, catalog, variant/color model, or future storefront templates to electronics. New core platform capabilities must remain vertical-agnostic; moving away from automatic electronics-only seeding and hardcoded PC-hardware catalog facets is tracked as future extensibility work.

## Current implementation reconciliation — 2026-12-22 (`main` @ `ce338fb0049fae4b23415cc2e7b98248319735b8`)

The original Decision section above records the owner-approved initial electronics starter-template direction from 2026-12-09. The current implementation has since been deliberately reconciled with the multi-vertical product direction:

- `PlatformStoreService.CreateStoreAsync` does **not** call `ElectronicsCatalogDefaults.AddMissing`. A newly created Store starts with no seeded Categories, Brands, or Products.
- `ElectronicsCatalogDefaults.AddMissing` is an optional provisioning helper. When explicitly invoked, it is idempotent and additive-only: it creates missing electronics categories/brands but does not overwrite merchant-customized names, hierarchy, sort order, descriptions, images, or icons.
- Brand slug generation splits both spaces and periods, so dotted names such as `G.SKILL` receive a normalized slug.
- `ElectronicsCatalogDefaultsTests` verifies that a new store remains blank, that the optional helper can add the starter taxonomy, and that a second invocation does not overwrite merchant customizations.

**Current behavior is authoritative over the original planned auto-seeding statement:** the electronics starter catalog is optional and must never be inferred from Store name, slug, `StoreType`, or the presence of a demo tenant. A merchant/platform operator may intentionally select/provision the electronics starter data. This does not implement a general multi-vertical template/capability engine; that remains proposed under ADR-018 and the Target ERD.

## Context

RetailFlow previously carried a demo storefront identity and sample catalog that were not suitable as a reusable commercial starting point. The product owner approved adopting a structured electronics/PC-hardware storefront template (`NexaCore` reference layout and catalog taxonomy) for newly created tenants. Existing demo catalog data may be replaced during development, but orders and historical relationships must not be silently destroyed.

## Decision Drivers

- A coherent electronics/PC-hardware information architecture for new tenants.
- Tenant isolation at the database and API boundaries.
- Merchant control over brands, category hierarchy, product technical specifications, warranty and sale pricing.
- Existing identity, cart, checkout and order integrity must remain intact.
- Avoid proprietary third-party assets and copied marketing content.

## Options Considered

1. **Keep a generic catalog and configure categories manually for each tenant.** Rejected because it repeats setup work and does not meet the approved default-template direction.
2. **Hard-code one store's catalog in React.** Rejected because it breaks tenant-specific catalog management and public API ownership.
3. **Provision a tenant-scoped electronics template through the central store-creation service, with merchant-editable catalog entities.** Selected.

## Decision

- All newly created tenants receive an idempotent electronics catalog template from `PlatformStoreService.CreateStoreAsync`.
- The template provides a bilingual hierarchical category tree, a tenant-scoped manufacturer directory and electronics-specific product capabilities (brand, list/sale price, warranty and structured specifications).
- Existing tenants may initialize missing template rows through the merchant catalog workspace. Initialization does not delete existing products, orders or unrelated categories.
- Store name, logo, contact details, currency and fulfillment settings remain tenant-owned. The customer-facing storefront uses those tenant values.
- The template uses a standard electronics storefront structure, shopping flows, and factual category/manufacturer vocabulary. RetailFlow does not redistribute third-party proprietary logos, campaign art, product photography, marketing copy, or customer content. Merchants provide assets they own or are licensed to use.

## Consequences & Risks

- New stores start with electronics categories and brand names even before products are loaded; zero-product brands/categories remain valid setup entries.
- Product specifications are normalized for facet filtering but remain merchant-authored; missing data is not fabricated.
- Existing demo data remains until an explicitly controlled development reset. A production migration must be backed up and validated before deployment.
- The template is not a general-purpose default for non-electronics verticals; a future multi-template design would require a separate owner decision.

## Evidence & Verification

- `CODE:` `src/RetailFlow.Infrastructure/Stores/PlatformStoreService.cs`; `src/RetailFlow.Infrastructure/Catalog/ElectronicsCatalogDefaults.cs`; `src/RetailFlow.Infrastructure/Catalog/PublicCatalogQueryService.cs`; `src/RetailFlow.Infrastructure/Catalog/MerchantCatalogService.cs`.
- `PERSISTENCE:` `20261209200000_AddElectronicsCatalogTemplate.cs`; `RetailFlowDbContextModelSnapshot.cs`.
- `UI:` `web/src/pages/StorefrontPage.tsx`; `web/src/pages/StoreCommercePages.tsx`; `web/src/components/shared/AppHeader.tsx`; merchant catalog components under `web/src/components/merchant/`.
- `TEST:` `tests/RetailFlow.Domain.UnitTests/ElectronicsCatalogDomainTests.cs` (added; execution pending SDK availability); frontend TypeScript syntax transpilation completed for 117 files with zero syntax diagnostics. Full typecheck/build and SQL migration execution remain unverified in this environment.
