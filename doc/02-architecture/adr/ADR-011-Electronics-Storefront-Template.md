# ADR-011: Electronics Storefront Template for New Tenants

**Status:** Accepted (owner direction recorded 2026-12-09)  
**Date:** 2026-12-09  
**Owner / Approver:** Project owner (explicit approval in the project conversation)

## Context

RetailFlow previously carried a demo storefront identity and sample catalog that were not suitable as a reusable commercial starting point. The product owner selected the publicly visible White Angel Computer storefront as the reference for an electronics/PC-hardware store structure and explicitly approved applying that template to every newly created tenant. Existing demo catalog data may be replaced during development, but orders and historical relationships must not be silently destroyed.

Reference reviewed on 2026-12-09:
- https://whiteangeljo.com/
- https://whiteangeljo.com/index.php?route=product/category&path= (catalog category navigation, as exposed by the live site)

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
- White Angel is used as a reference for broad page structure, shopping flows and factual category/manufacturer vocabulary. RetailFlow does not redistribute its proprietary logos, campaign art, product photography, marketing copy or customer content. Merchants provide assets they own or are licensed to use.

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
