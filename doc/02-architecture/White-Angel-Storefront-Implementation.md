# White Angel Reference Storefront Implementation

**Status:** Implementation pass completed; runtime visual verification pending.
**Reference reviewed:** https://whiteangeljo.com/
**Target:** RetailFlow storefront tenant currently identified by the `nexacore` store slug.

## Objective

Reproduce the reference storefront's information architecture and shopping journeys in RetailFlow while retaining RetailFlow's tenant, catalog, authentication, cart, checkout, and order services. Store identity remains data-driven from the public store identity (store name and logo); reference-brand identity is not embedded in visible copy or document metadata.

## Reference structure mapped

### Global header

- Utility/announcement strip.
- Store identity and product search.
- Customer actions: account/sign-in, wishlist, compare, cart.
- Primary navigation: Home, Shop, Categories, Brands, Deals, New arrivals, Track order.
- All Categories menu with department list, selected-department feature panel, popular brands, and shortcuts to Shop all, Brands, Deals, Wishlist, Compare, and Track order.

### Home page order

1. Hero carousel.
2. Explore our categories.
3. Best offers.
4. Shop by Brand.
5. New arrivals.

The generic catalog/search grid is intentionally not rendered beneath the homepage sections on an unfiltered homepage. Catalog results remain available on Shop, category, brand, deal, arrival, and search routes.

### Store footer

- Store identity and public contact information.
- Four navigation groups: Shop, Customer Care, Information, Departments.
- Links are routed through RetailFlow's storefront router; department links are populated from the tenant's published categories.

### Commerce journeys

Existing RetailFlow pages are retained and visually aligned under the reference storefront theme: category/shop archives, brand listing/detail, product details, wishlist, compare, cart, checkout, order tracking, account/authentication, and information/policy pages.

## Data and integration rules

- Category names, counts, and images are sourced from the tenant's published catalog data.
- Brand names/logos and brand routes are sourced from the tenant's published brand data.
- Sale pricing and deal counts are sourced from the catalog API; the UI does not invent a discount percentage.
- Hero artwork uses a published product image where available, with the existing local generic workstation image as fallback.
- Store name, logo, contact phone, email, and public address are read from the public store identity.
- Cart product image URLs are returned by the cart API rather than relying on browser cache state.
- New API behavior must retain tenant scoping and existing authorization boundaries.

## Key implementation files

- `web/src/components/shared/AppHeader.tsx`
- `web/src/components/shared/StoreFooter.tsx`
- `web/src/components/storefront/StoreIntroduction.tsx`
- `web/src/components/storefront/StoreCategoryShowcase.tsx`
- `web/src/components/storefront/NexaHomeDeals.tsx`
- `web/src/components/storefront/NexaHomeBrandRail.tsx`
- `web/src/components/storefront/NexaHomeArrivals.tsx`
- `web/src/pages/StorefrontPage.tsx`
- `web/src/pages/StoreCommercePages.tsx`
- `web/src/styles/retailflow.css`

## Verification status

- Updated TSX files passed TypeScript `transpileModule` syntax diagnostics (syntax parsing only).
- CSS brace-balance check passed.
- Full `tsc`, Vite build, Vitest, and browser screenshot comparison were not completed in this environment because project dependencies (`node_modules`, including `vite/client`) are absent. A missing type-definition error is an environment/dependency blocker and is not evidence that the application type-checks successfully.
- A final browser-based pixel comparison against the live reference remains required before claiming pixel-perfect equivalence.

## Known visual limitation

The implementation maps the reference's page structure, navigational hierarchy, content sections, and commerce journeys to RetailFlow's real data. It does not copy the reference site's proprietary logo, product photography, or unique campaign artwork. The hero uses tenant product media or the existing local fallback. Exact pixel matching requires runtime screenshots and the corresponding licensed/store-owned imagery.
