# NexaCore Header & Homepage Update — 2026-12-12

## Objective
Adapt the information architecture and header geometry observed on White Angel Computer to NexaCore while retaining NexaCore's own identity, existing data contracts, and working navigation/cart/search behavior.

## Reference review
The live White Angel homepage currently exposes the following browse path:
1. Explore our categories
2. Best offers
3. Shop by Brand
4. New arrivals

Its desktop header uses a compact primary row with a brand mark, prominent central search, saved/compare/cart/account actions, followed by a category-navigation row with an all-categories control and horizontally browsable categories.

Research basis:
- White Angel Computer live homepage: https://whiteangeljo.com/
- Baymard Institute, Homepage & Category Navigation UX Research (2026): https://baymard.com/research/homepage-and-category-usability
- Baymard Institute, Homepage & Category Navigation best practices: https://baymard.com/research-articles/ecommerce-navigation-best-practice

The adaptation uses the navigation hierarchy and browse-first section order, not White Angel's logo, brand assets, or blue brand color.

## Implementation

### Header
- NexaCore now renders as a clean two-row desktop header: primary search/action row and category navigation row.
- The extra utility strip remains available for other storefronts but is visually suppressed for NexaCore to avoid a third header row.
- Main row order: NexaCore wordmark, central search/autocomplete, wishlist, established 40×40 language toggle, compare, live cart summary, account.
- Cart count and subtotal still come from the existing guest/authenticated cart state and existing formatting helper.
- Search suggestions and navigation callbacks remain unchanged.
- Category rail retains its existing continuous slow scroll, hover/focus pause, manual direction controls, and reduced-motion handling.
- Root categories are ordered by `sortOrder` with a stable name tie-breaker.
- Category links now expose the current route using an exact category path comparison and `aria-current="page"`.
- The mobile search icon is shown only at the compact breakpoint where the full input is collapsed; it no longer competes with the full search field on tablet widths.

### Homepage composition
The NexaCore home sequence is now:
1. Existing manual, accessible hero carousel
2. Explore our categories
3. Best offers
4. Shop by brand
5. New arrivals
6. Store service information (only when the store configuration provides delivery, pickup, or contact details)
7. Main catalog and recently viewed content

The additional abstract campaign panel was removed from the rendered home sequence because the existing hero carousel already fulfils the promotional-banner role. This removes a redundant promotional block and brings the browse sections closer to the reference hierarchy.

### Preserved behavior
- No API endpoint, DTO, authentication, session, CSRF, cart, checkout, pricing, inventory, or tenant/store logic was changed.
- Existing catalog APIs provide category/product/brand data; the update does not introduce fabricated product/category data.
- The hero remains manually navigable; no automatic carousel timer was added.

## Regression coverage added/updated
- `AppHeader.test.tsx`: exact category route receives `aria-current="page"` and active class.
- `StorefrontPage.test.tsx`: verifies home section sequence (hero → categories → deals → brands → arrivals → store service details) and checks that the redundant campaign panel is not rendered.

## Verification performed
- TypeScript/TSX syntax transpilation: 126 source files, zero syntax diagnostics.
- Relative import resolution scan: zero missing relative imports.
- Chromium visual smoke fixture using the actual source CSS and NexaCore logo/hero assets: 1725, 1440, 1024, 768, 390, and 320 CSS-pixel widths. No document/body horizontal overflow was observed.
- CSS parsed and rendered in Chromium for the visual fixture; no page-level JavaScript errors were observed.

## Verification not completed
The complete Vite/React application was not launched in this environment. `node_modules` is absent and the available Node version is 22.16.0 while the project `.nvmrc` specifies 24.22.1. Consequently:
- `npm run typecheck` stops because `vite/client` and `@types/node` are not installed.
- `npm run lint` cannot find ESLint.
- `npm test` cannot find Vitest.
- `npm run build` stops during TypeScript project setup for the same missing type packages.

These are environment/dependency blockers, not reported as passing tests. The newly updated Vitest tests must be run after installing dependencies under the repository's Node version.

## Post-extraction commands

```powershell
nvm use 24.22.1
npm ci
npm run typecheck
npm run lint
npm test
npm run build
```

## Changed source files
- `src/components/shared/AppHeader.tsx`
- `src/components/shared/AppHeader.test.tsx`
- `src/pages/StorefrontPage.tsx`
- `src/pages/StorefrontPage.test.tsx`
- `src/styles/nexacore-white-shell-polish.css`
- `docs/NEXACORE-WHITEANGEL-HOMEPAGE-UPDATE-2026-12-12.md`
