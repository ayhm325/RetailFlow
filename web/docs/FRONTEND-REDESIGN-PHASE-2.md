# RetailFlow Frontend Redesign — Phase 2

**Revision:** 2026-12-09  
**Scope:** Storefront shell, category discovery, search navigation, customer saved items, and backend integration readiness.

## 1. Why this phase exists

The first visual pass improved the page surfaces and product-card system, but the storefront still lacked several navigation and discovery patterns that users expect from a mature commerce experience. This phase develops the shared shopping frame instead of focusing only on the catalogue grid.

The research was translated into RetailFlow's existing architecture and visual language. It was not a pixel-copy of any reference store, and no third-party design assets or source code were copied.

## 2. Implemented in this phase

| Area | Implementation | Current data source / behavior |
|---|---|---|
| Store header | Utility strip, store identity, search, account, saved items, cart badge, desktop category navigation | Store identity DTO, category API, customer cart API |
| Mega menu | Category menu with direct category navigation and all-catalog action | `storePublicApi.getCategories()` |
| Search autocomplete | Debounced product suggestions, image/name/category/price, arrow-key navigation, Enter selection, Escape dismissal | `storePublicApi.getProducts()` (first five matches) |
| Mobile navigation | Sticky five-item bar: Home, Categories, Saved, Cart, Account | Existing local routes; cart count refreshes after cart mutation event |
| Category discovery | Homepage category tiles using published category names and sort order | `CatalogCategoryDto` only; no fabricated category photos or counts |
| Saved items | Product heart action, saved-items page, header count, remove/clear actions | Browser `localStorage`, isolated by store slug |
| Recently viewed | Small recently viewed product collection on the storefront | Browser `localStorage`, isolated by store slug |
| Footer | Store brand, category links, shopping/account links, factual contact fields, available delivery/pickup indicators | `PublicStoreIdentityDto` and category API |
| Breadcrumbs | Shared customer-page path navigation | Route/store context |
| Cart badge | Quantity total in customer header; refreshed after cart changes | `customerApi.getCart()` + `retailflow:cart-updated` event |

### Routes introduced or extended

- `/s/{slug}/saved` — saved-items page.
- `/s/{slug}?search={term}` — search results initialized from the URL.
- `/s/{slug}?category={categorySlug}` — category selection initialized from the URL.

## 3. Behavior and accessibility details

- Search suggestions are exposed as a combobox/listbox relationship, and can be traversed with Arrow Up / Arrow Down and selected with Enter. Escape closes the suggestions.
- Search suggestions and the category menu close on outside interaction. Escape returns focus to the menu trigger when the category menu is open.
- The mobile search toggle exposes its expanded state and controls the search region.
- Current mobile navigation routes expose `aria-current` where applicable.
- Header/footer actions and category tiles have visible keyboard focus treatment.
- Category menu and product suggestions use data from the existing catalog endpoints rather than hard-coded product examples.
- The existing skip link, reduced-motion support, semantic main landmark, and RTL/LTR provider remain in place.

These are targeted accessibility improvements, not a WCAG 2.2 conformance claim. Browser keyboard passes, screen-reader verification, contrast measurements, and axe/Playwright runs are still required after dependency installation.

## 4. Research references and applied patterns

### IKEA — navigation consistency and discoverability

IKEA's published accessibility explanation describes a persistent header containing the primary shopping/service areas, subcategories, profile and cart access, search/filter functionality, breadcrumbs on subpages, and a footer navigation menu. RetailFlow adopts the underlying consistency principles: one shared shopping shell, category access in both desktop and mobile navigation, reusable breadcrumbs, and a footer with useful store links. The actual information architecture remains RetailFlow's own and is limited to the existing API fields.

Reference: [IKEA — Accessibility and Digital Accessibility](https://www.ikea.com/de/en/customer-service/accessibility/)

### ASOS — search and category grouping

The live ASOS storefront exposes an explicit keyboard instruction for search (arrow keys to navigate and Enter to select) and presents navigation content grouped into product/category and other discovery groups. RetailFlow applies the keyboard-search interaction and category-first discoverability, but does not introduce unsupported brand, trend, gender, or edit groupings because those dimensions are not represented by the current category/product DTOs.

Reference: [ASOS — Online Store](https://www.asos.com/)

### Apple — saved items and shopping journey continuity

Apple documents saving products for later and finding saved products through the account area, alongside a persistent bag entry point and a step-based checkout journey. RetailFlow now has a saved-items list and a consistent cart entry/badge. The current saved-items implementation is local-only; it is deliberately not represented as cross-device/account synchronization.

Reference: [Apple — Shopping Experience](https://www.apple.com/shop/help/shopping_experience)

### Baymard — category navigation research

Baymard's article *Homepage and Category Navigation UX 2026* (updated October 13, 2026) reports its benchmark across 17,000+ homepage/category UX scores from 180+ leading US and European ecommerce sites. It emphasizes that mobile category access and category taxonomy are common weak points. This informed the always-visible mobile category entry point and the category tiles placed before the catalogue listing.

Reference: [Baymard — Homepage and Category Navigation UX Best Practices 2026](https://baymard.com/research-articles/ecommerce-navigation-best-practice)

### W3C — accessibility baseline

W3C recommends using the latest WCAG version and describes accessibility through perceivable, operable, understandable, and robust experiences. RetailFlow's keyboard, focus, semantic, and target-area work is aligned with that direction, but still requires formal evaluation.

Reference: [W3C — Web Content Accessibility Guidelines (WCAG) 2.2](https://www.w3.org/TR/WCAG22/)

## 5. Backend integration boundary

### Already connected to current APIs

- Store logo/name/contact/capability fields.
- Published categories and category navigation.
- Catalogue search, sort, and pagination.
- Product images, price, description, SKU, and availability boolean.
- Customer cart read/update/remove/checkout behavior.
- Customer order list and order detail behavior.

### Frontend-only temporary state

Saved products are stored under:

```text
retailflow.saved-products.v1:{storeSlug}
```

Recently viewed products are stored under:

```text
retailflow.recent-products.v1:{storeSlug}
```

This means:

- Data is local to the browser profile/device.
- Clearing browser storage removes these lists.
- It is not synchronized across browsers or devices.
- The saved summary can become stale if a product price/name/image changes; the page should refresh product details from the API when a server-backed saved-items endpoint is introduced.

The hooks in `src/state/saved-products.tsx` are the seam to replace with a repository/API-backed implementation later. Keep the page/card contracts stable and change the data adapter instead of rewriting all UI components.

Cart count updates are coordinated by `notifyCartUpdated(slug)` in `src/state/store-events.ts`; future cart mutations should dispatch the same event after a successful server mutation.

### Recommended backend capabilities before enabling additional commerce claims

| Future capability | Required data/contract before enabling it |
|---|---|
| Account-synchronized wishlist | Customer-scoped saved product IDs, tenant validation, product visibility checks, and read/add/remove endpoints |
| Product reviews and ratings | Review records, moderation state, aggregate rating, review count, and pagination |
| Advanced filters | Available filter facets, min/max price, filter query shape, and server-side filtering semantics |
| Product variants/options | Variant identifiers, selected options, variant price, availability, SKU, and cart-line variant reference |
| Stock quantity / low-stock badges | Authoritative quantity or safe availability state and inventory refresh semantics |
| Sale prices / promotions | Original price, effective price, promotion validity, eligibility, and server-authoritative calculation |
| Shipping/returns/help pages | Store-managed content, policy versioning, effective dates, and localized text |
| Payment logos / payment methods | Explicit enabled payment-provider configuration and approved brand assets |
| Newsletter / social links | Store-configured destinations and a consent-aware subscription provider |
| Category imagery / editorial campaigns | Store-managed media, alt text, ordering, active date range, and destination route |

Do not add public-facing review counts, best-seller labels, discount percentages, inventory quantities, payment-method logos, shipping-time guarantees, social links, or return/refund claims until their values are backed by the server or reviewed store content.

## 6. Known constraints and remaining work

1. The current catalog DTO has a flat category list. A true nested mega menu requires a category tree/parent ID contract.
2. The product DTO has no reviews, variants, brands, attributes, inventory quantity, discount, or compare-at price fields.
3. Saved items and recently viewed products are local-only. They are useful UX additions but not a substitute for a customer-scoped wishlist service.
4. Store policy content, support hours, payment methods, newsletter, social destinations, and marketing campaigns are not present in the current store identity DTO. They are intentionally not fabricated.
5. This package has not had a full visual browser pass because the supplied `node_modules` directory is missing the Rolldown native binding. The exact verification status is below.

## 7. Verification performed in this workspace

| Check | Result | Notes |
|---|---|---|
| `npm run typecheck` | Passed | `tsc -b` completed with no errors after Phase 2 |
| `node node_modules/eslint/bin/eslint.js .` | Passed | ESLint completed with no reported issues |
| `npm run lint` | Not reliable in supplied mount | Executable permission issue; direct Node invocation above worked |
| `npm run build` | Blocked | shell reports `vite: Permission denied`; direct Node invocation then failed because Rolldown native binding is absent |
| `node node_modules/vitest/vitest.mjs run` | Blocked | Vitest cannot start because `@rolldown/binding-wasm32-wasi` / platform Rolldown binding is missing |
| Playwright / axe | Not run | Requires successful dependency installation and browser execution |

After unpacking on the development machine, run `npm ci`, then `npm run typecheck`, `npm run lint`, `npm test`, `npm run build`, and `npm run e2e`.
