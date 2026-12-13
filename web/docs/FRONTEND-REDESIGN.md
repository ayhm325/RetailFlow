# RetailFlow Frontend Redesign

**Revision:** 2026-12-09  
**Scope:** React storefront, customer journey, merchant workspace, platform portal, and shared visual foundations.

## 1. Executive summary

This pass gives RetailFlow a coherent commerce-oriented visual language across the customer storefront and the operational workspace. The direction is **Crafted Commerce**: warm ivory surfaces, espresso text, restrained oxblood primary actions, and muted bronze accents. It aims to feel considered and premium without relying on oversized effects, excessive gradients, or decorative motion.

The implementation is intentionally a frontend presentation pass. Existing API contracts, authentication/session handling, cart operations, checkout payloads, order state transitions, inventory availability, and role checks were not redesigned or replaced.

## 2. Scope covered

| Area | Changes |
|---|---|
| Global foundation | Centralized color, radius, shadow, and chart tokens; typography defaults; consistent cards, buttons, inputs, badges, tables, and dialogs |
| Application shell | Branded header treatment, semantic main-content landmark, skip link, visible keyboard focus, responsive viewport metadata |
| Storefront introduction | More editorial store identity area; responsive logo; visible store capabilities; contact actions using `tel:` and `mailto:`; prominent catalog action |
| Product discovery | Clear catalog heading, horizontally scrollable category rail, active-category state, search and sort toolbar |
| Product cards | 4:5 imagery, category marker, availability feedback, clearer price hierarchy, aligned actions, responsive grid |
| Product details | Unified dialog surface and gallery image treatment while retaining existing gallery controls and add-to-cart behavior |
| Cart and checkout | Shared customer page width and spacing, responsive summary behavior, calmer card hierarchy |
| Customer orders | Shared customer page system across order list and order detail |
| Merchant workspace | Dark espresso navigation surface, consistent navigation states, card/table styling, highlighted KPI edges, responsive shell |
| Portal | A clearer entry point for storefront access and platform administration |
| Arabic and English | Logical CSS properties, bidi-safe values, and preservation of the existing document `lang` / `dir` switching |

## 3. Design decisions and rationale

### 3.1 Color and visual hierarchy

- **Background / surface:** warm parchment and near-white cards separate the page canvas from content without harsh contrast.
- **Primary:** oxblood is reserved for high-priority actions and active navigation.
- **Accent:** muted bronze supports secondary emphasis and small details.
- **Merchant navigation:** a deep espresso surface visually distinguishes administrative navigation from the customer-facing storefront.
- **Elevation:** low-noise ambient shadows and clear borders are preferred over heavy shadows on every element.

Tokens live in `src/styles/tokens.css`; shared component and page rules live in `src/styles/retailflow.css`. The existing `specular.css` remains in the import chain so established component effects continue to work.

### 3.2 Product discovery and product cards

The catalog keeps the existing backend-supported category, search, sort, and pagination behavior. The new visual treatment makes the active category, search area, product image, availability, price, and purchase actions easier to scan. Product images use a consistent 4:5 presentation in the card grid, with a graceful unavailable-image state inherited from the existing `ProductImage` component.

No unsupported product data was invented. This first pass did not introduce fabricated ratings, reviews, discount percentages, stock quantities, or badges such as “Best Seller”. Phase 2 adds saved-items controls as browser-local UI state only; server synchronization and the other commerce attributes still require explicit API contracts and trusted data. See [`FRONTEND-REDESIGN-PHASE-2.md`](FRONTEND-REDESIGN-PHASE-2.md).

### 3.3 Checkout and trust

The checkout presentation keeps the existing cart, delivery-zone, pickup, address validation, idempotency-key, and order-creation behavior. It improves the visual separation of the customer page and the summary panel, and removes sticky-summary behavior on narrow screens so the panel does not compete with the available viewport.

No payment method, fee, tax, delivery promise, or order total was added beyond what the existing API and UI already calculate.

### 3.4 Merchant workspace

Merchant pages are treated as an operational workbench rather than a marketing storefront. A dark navigation rail separates navigation from work content. Shared card and table rules reduce visual variation, and KPI cards receive a restrained top-edge accent instead of a large decorative chart treatment.

Role validation and merchant operations remain unchanged.

### 3.5 RTL, responsive behavior, and accessibility

- Page direction continues to be set by the existing language provider (`document.documentElement.lang` and `dir`).
- Styling uses logical properties such as `padding-inline`, `inset-inline`, and `border-block` where appropriate.
- Catalog layout scales from one column on very narrow screens, to two columns on mobile/tablet, three on desktop, and four on wide displays.
- Product imagery is lazy-loaded by the existing shared image component.
- A skip-to-main-content link and explicit `:focus-visible` treatment were added.
- Reduced-motion preferences are respected.
- Controls have consistent minimum heights and focus indicators.

These are targeted accessibility improvements, not a claim of WCAG 2.2 conformance. A full audit still requires browser-based keyboard testing, automated axe checks, screen-reader review, contrast measurement on actual rendered component states, and manual inspection at narrow viewport sizes.

## 4. Engineering constraints respected

The pass does **not** change:

- API endpoint definitions or DTO contracts.
- Authentication, authorization, session recovery, or tenant scoping.
- Cart concurrency/version behavior or checkout idempotency.
- Order cancellation and status logic.
- Merchant role enforcement or platform administration permissions.
- Existing catalog query semantics (category, search, sort, pagination).

New catalog capabilities such as price-range filters, brand filters, facets, ratings, saved lists, and comparison should be designed only after the API/data model supports them.

## 5. External references used

The following sources inform the interaction and visual decisions. They are design references, not evidence that RetailFlow has implemented every recommendation in those sources.

1. **Shopify — Theme design best practices**  
   https://shopify.dev/docs/storefronts/themes/best-practices/design  
   Used for robust component structure, clear product information hierarchy, responsive design, and product-discovery fundamentals.
2. **Baymard — Product List & Filtering UX**  
   https://baymard.com/research/ecommerce-product-lists  
   Used to prioritize scannable product cards, category navigation, and clear sorting/filter controls.
3. **Baymard — Product Page UX research**  
   https://baymard.com/research-articles/current-state-ecommerce-product-page-ux  
   Used as a reference for product information hierarchy and purchase-decision support.
4. **Baymard — Checkout usability research**  
   https://baymard.com/research/checkout-usability  
   Used to keep cart and checkout hierarchy clear and to avoid unnecessary changes to the established flow.
5. **W3C — Web Content Accessibility Guidelines (WCAG) 2.2**  
   https://www.w3.org/TR/WCAG22/  
   Used as the baseline reference for focus visibility, focus behavior, keyboard access, and interaction accessibility.
6. **Shopify — Theme accessibility best practices**  
   https://shopify.dev/docs/storefronts/themes/best-practices/accessibility  
   Used for keyboard navigation and visible focus behavior.
7. **web.dev — Image performance**  
   https://web.dev/learn/performance/image-performance  
   Used to preserve lazy loading of offscreen images and to identify responsive image variants as a future performance improvement.
8. **Baymard — IKEA UX benchmark case study**  
   https://baymard.com/ux-benchmark/case-studies/ikea  
   Used as a real-commerce reference for product discovery and navigation patterns.
9. **Shopify — Store examples**  
   https://www.shopify.com/examples  
   Used as a collection of production storefront references; RetailFlow does not copy their brand identity.

## 6. Validation and known limitations

| Check | Result | Notes |
|---|---|---|
| TypeScript project build (`tsc -b`) | Passed | Completed after the redesign edits |
| Vite production build | Not verified | The supplied `node_modules` is incomplete; the Rolldown Linux native optional binding is missing |
| Vitest suite | Not verified | The same missing Rolldown native binding prevents the supplied Vitest installation from starting |
| Clean dependency installation | Not completed in this environment | `npm ci` did not finish within the execution window |
| Browser visual QA | Not run | A runnable Vite preview could not be started in this environment |
| Accessibility automation | Not run | Must be completed after dependencies are installed and the app can run |

### Recommended verification after extraction

Use Node.js 24 LTS (or a version satisfying the package engines) and run:

```bash
npm ci
npm run typecheck
npm test
npm run lint
npm run build
npm run e2e
```

Then manually verify at minimum: 320px / 375px / 768px / 1024px / 1440px viewport widths, Arabic RTL and English LTR, keyboard-only navigation, browser zoom at 200%, long product names, missing product images, empty catalog, out-of-stock items, large order numbers, and checkout validation/error states.

## 7. Next engineering opportunities (not included in this visual pass)

1. Generate and serve responsive product-image variants (`srcset` / `sizes`) from the image service or CDN; the current component still consumes one image URL.
2. Add automated axe checks to representative storefront, product detail, checkout, merchant, and platform routes.
3. Add browser screenshot baselines for RTL/LTR and key breakpoints.
4. Expand the catalog only when product metadata and API contracts support filter facets, review aggregates, inventory quantity, product variants, promotions, and account-synchronized wish lists. The browser-local saved-items implementation is documented in Phase 2.
5. Run real user testing on search-to-product, product-to-cart, and cart-to-order journeys before declaring the storefront conversion-optimized.
