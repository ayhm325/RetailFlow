# NexaCore UX Engineering Review & Polish

**Review baseline:** `RetailFlow-NexaCore-UX-Polish-Phase-3(1).zip`  
**Scope:** NexaCore tenant public/customer storefront UI only.  
**Approach:** conservative improvements; preserve routes, DTOs, API calls, authentication, cart/checkout mutations, and merchant/platform experiences.

## 1. Executive summary

The Phase 3 baseline already contains the dark NexaCore tenant theme, a compact N mark, a product-led hero visual, responsive product cards, bilingual labels, a mobile bottom navigation, and a reduced-height footer. The main safe improvements in this pass focus on category recognition, semantic contrast, keyboard feedback, and keeping the tenant-specific theme isolated.

No backend contract, database schema, endpoint, route, authentication/session behavior, cart operation, checkout operation, pricing, inventory, or product data was changed.

## 2. Changes applied

### 2.1 Category discovery
- Replaced the same generic category icon with a name/slug-driven icon mapping for NexaCore only. Other tenants keep the existing generic category icon.
- Added mappings for laptops, desktop PCs, CPUs, graphics cards, motherboards, memory, storage, cooling, monitors, keyboards, mice, audio, networking, printers, cameras, cables/adapters, gaming accessories, and power products.
- Unknown categories keep a neutral package icon rather than receiving a guessed product image.
- Added unit coverage for common Arabic and English category names.

### 2.2 NexaCore semantic theme
- Set `color-scheme: dark` only on `.rf-app-shell--nexacore`, so browser-native controls follow the dark storefront appearance without affecting other tenants.
- Added NexaCore-specific success, warning, and destructive semantic tokens. This prevents the generic dark-green success text from becoming low-contrast on a near-black surface.
- Separated saturated red button surfaces from brighter red text accents: primary buttons use a near-black foreground on the signature red, while small red labels/icons use a brighter tint on dark cards. Destructive controls use a dark foreground on the brighter destructive red for the same reason. This fixes the measured white-on-`#ef343b` contrast shortfall (4.02:1); the selected `#0b0f14` button foreground measures 4.78:1 against that red, and `#ff777c` text accents exceed 6:1 on the dark card surfaces used here without changing the recognizable red identity.
- Aligned specular tokens with the red NexaCore identity rather than retaining the default champagne treatment inside this tenant.

### 2.3 Hero and responsive layout correction
- Removed an obsolete mobile-only top padding that reserved space for a CSS background image even though the workstation image is already rendered in the hero grid. This avoids a large blank band above the hero content on narrow screens.
- Removed duplicate LTR/RTL CSS background-image layers. The workstation visual now has one source of truth: the responsive image element in the hero visual column.
- Kept `object-fit: contain` and bounded the hero image height at tablet and mobile breakpoints.
- Switched NexaCore product media to a square ratio on small screens to give hardware images more balanced card space.

### 2.4 Interaction and accessibility polish
- Added a standalone SVG usage note with React examples for the full wordmark, compact mark, and favicon.
- Added stronger keyboard focus indication for category tiles, product media actions, save buttons, search, header and footer links/buttons.
- Added a `:focus-within` state to product cards so keyboard users can identify the active card.
- Refined category-card surface contrast, red accent treatment, and small-screen two-column spacing.
- Kept reduced-motion handling already present in the shared stylesheet.

## 3. Existing strengths retained

- NexaCore branding is applied through the tenant-scoped app-shell/header/footer selectors.
- Other tenants use the shared RetailFlow tokens and retain their own theme.
- The storefront remains driven by the existing category and product API responses.
- Product images use contain sizing in the NexaCore catalog so hardware photos are not cropped.
- Header search suggestions, saved items, product details, cart, checkout, customer orders, and footer navigation remain connected to their current handlers.
- The hero visual is a product/setup image, not an image of a physical retail shop.

## 4. Known limitations — require API or configuration work

### 4.1 Cart product photographs
The current `CartItemDto` has no `primaryImageUrl` or image collection. `CartItemRow` therefore cannot render the actual product image without another data contract or an N+1 request. The safe frontend fallback remains; it must not invent or infer a product photo.

**Recommended follow-up:** add a nullable `primaryImageUrl` to each cart item response, populated from the same published product media as the catalog. The cart can then bind the image directly without one extra API request per row.

### 4.2 Category photographs
The current public category DTO has no image URL. Category tiles now have meaningful icons, but they cannot display accurate category photographs yet.

**Recommended follow-up:** add nullable `imageUrl` to the public category contract and support category media upload/selection in the merchant workflow.

### 4.3 Online-only fulfillment configuration
The frontend continues to respect the existing `pickupEnabled` value. Since NexaCore is intended to be an online-only store with no customer-facing physical shop, confirm that the store configuration disables pickup unless a real pickup arrangement exists. This is a configuration/business-rule check, not a styling-only change; checkout behavior was intentionally not overridden in the browser.

Also review `publicAddress` before exposing it in the footer. A public storefront address should only be shown if it is genuinely intended for customers.

### 4.4 Product/category breadth
The category icon mapping is presentation-only and depends on the current category name/slug. It does not create categories or guarantee that all the suggested PC/laptop product groups exist in the store catalog. Category coverage and product availability remain merchant/catalog data responsibilities.

## 5. Not changed intentionally

- API and DTO shapes.
- Data fetching, caching, retries, mutations, and request sequencing.
- Store slug/tenant identification rules.
- Auth, session, CSRF, and checkout behavior.
- Merchant dashboard, platform administration, and other tenants' styles.
- Product prices, stock status, ratings, shipping promises, returns, warranty claims, or promotional copy.

## 6. Validation status

- Source-level scope review completed: the changed application code is limited to the storefront category showcase and its tenant identity check; API contracts, route definitions, checkout, auth, and merchant/platform pages were not modified.
- Category icon unit tests added; a separate runtime smoke check exercised 19 English/Arabic/fallback mappings successfully.
- TypeScript transpile syntax checks passed for the changed TS/TSX modules; package/lock/token JSON parsed successfully; all three brand SVG files parsed as XML; the edited stylesheet brace count is balanced. These checks are not a substitute for a real `tsc`, CSS build, or browser render.
- Full `typecheck`, `lint`, Vitest, production build, Playwright, and axe browser checks were **not completed in this environment**: `npm ci` exceeded the execution time limit while npm registry requests returned `EAI_AGAIN`. The environment Node version was `v22.16.0`; the lockfile's `jsdom` dependency declares support for `^22.22.2`, `^24.15.0`, or `>=26.0.0`.
- Added `.nvmrc` (`24.22.1`) and matching `engines.node` metadata so local development can use a supported Node line.
- Added [`NEXACORE-DESIGN-TOKENS.json`](NEXACORE-DESIGN-TOKENS.json) as a handoff reference for the tenant palette and semantic colors.
- No new runtime or development package dependencies were added.

Run on a supported Node version from `web/`:

```bash
npm ci
npm run typecheck
npm run lint
npm test
npm run build
npm run e2e
```

Before production, verify both `ar-JO` (RTL) and `en` (LTR) at approximately 360px, 768px, 1024px, and 1440px viewport widths; test keyboard navigation and run axe against storefront, cart/checkout, saved items, and customer orders.

## 7. Release recommendation

This is a safe visual polish pass, not a production-readiness sign-off. The highest-value next improvement is to extend the existing cart and category read models with their published media URLs, then verify the online-only store's pickup/address configuration. Do not solve those data gaps with fabricated images or frontend-only fulfillment overrides.
