# NexaCore Phase 4 — Storefront UX Engineering Delivery

**Baseline:** `RetailFlow-NexaCore-UX-Polish-Phase-4(1).zip`  
**Scope:** customer-facing storefront discovery and product detail experience, with shared components kept compatible with other tenants.  
**Brand constraint:** retain the existing NexaCore dark/red identity and the established design-token values. No palette redesign was performed.

## 1. Delivery summary

Phase 4 extends the existing storefront rather than replacing its architecture. The work adds a direct product route and a local product comparison experience, improves category discovery and product-image loading, and keeps the new shared UI styles bound to semantic theme tokens.

No backend API, DTO, database schema, authentication/session behavior, cart mutation, checkout mutation, inventory source, or product price was changed.

## 2. Implemented changes

### 2.1 Shareable product detail page

- Added `ProductDetailsPage.tsx` and the route `/s/:slug/products/:productId`.
- The page loads the existing product-detail endpoint (`storePublicApi.getProductDetails`) and supports loading, request-error, retry, and not-found states.
- Product content is sourced from the API: category, name, SKU, description, price/currency, availability, and the product image collection.
- Added a thumbnail gallery with accessible button labels and previous/next controls.
- Added a technical-specifications section with an honest not-provided state, ready for real specifications from the next API contract iteration.
- The main product image is eager/high-priority, while gallery thumbnails and existing catalog images remain lazy-loaded. Product media uses `object-fit: contain` so complete devices/components remain visible rather than being cropped to fill the frame.
- Added add-to-cart and save actions through the existing customer cart and saved-product mechanisms.
- Product visits are written to the existing browser-local recently-viewed list, including direct links opened outside the catalog session. A bounded, store-scoped image cache also records catalog items loaded, viewed, saved, or added to cart so cart/order rows can reuse images already seen by the customer.
- Added a related-products row using the existing category-filtered catalog endpoint; it excludes the current product and reuses existing card, save, and cart interactions.
- Header search suggestions now open the selected product directly; the “view all results” action continues to open the complete filtered catalog.
- Opening a product route resets scroll position to the page start.
- The page uses the existing store header/footer, localization, RTL/LTR preferences, and tenant theme.

### 2.2 Product comparison

- Added a local comparison bar available from product cards, capped at three selected products and limited to a single category per comparison so unlike devices/components are not presented as directly comparable.
- A comparison table displays only fields currently present in `CatalogProductSummaryDto`: category, price/currency, and availability.
- The comparison component does not call a new endpoint and does not persist comparison state beyond the current storefront view.
- It explicitly explains that hardware-level comparisons (CPU, RAM, storage, ports, etc.) need structured product-specification data before they can be shown accurately.

### 2.3 Category discovery

- The category showcase now initially displays up to eight categories, with an expand/collapse control when there are more.
- Existing name/slug-based NexaCore category icon mapping remains in place. No unrelated category photos were assigned because the public category DTO currently has no category image URL.

### 2.4 Theme and responsive behavior

- New product detail and comparison components consume shared semantic tokens (`--background`, `--card`, `--well`, `--foreground`, `--muted-foreground`, `--border`, `--primary`, `--ring`, `--ok-*`, and `--warn-*`).
- NexaCore therefore retains its existing dark/red palette through its existing tenant token overrides; other tenants continue to use their own shared theme tokens.
- Added/retained responsive layouts for narrow/mobile, tablet, and desktop breakpoints. The comparison bar is repositioned above the mobile navigation region.
- Added a reduced-motion override for the new comparison control.

### 2.5 Routing and regression coverage

- Registered the product-detail route in the SPA router and application shell so the store session/theme/header/footer remain active on deep links.
- Added route parsing assertions for ordinary product IDs and URL-encoded IDs containing a slash.
- Product image and title are real product links, so users can copy/open them in a new tab; the existing quick-view dialog remains available from the card's Details action for backward compatibility.

## 3. Existing customer journeys retained

The application already includes these routes and capabilities; Phase 4 preserves their existing API integrations rather than reimplementing them:

| Area | Route / entry point | Existing behavior retained |
|---|---|---|
| Storefront | `/s/:slug` | Hero, catalog, category selection, search, sort, pagination |
| Product detail | `/s/:slug/products/:productId` | New shareable detail route using the existing details endpoint |
| Quick view | Product card Details action | Existing modal details and add-to-cart flow |
| Product comparison | Compare icon on product cards | New local compare tray/table |
| Saved products | `/s/:slug/saved` | Browser-local saved items |
| Cart / checkout | `/s/:slug/cart` | Existing cart retrieval, update, and checkout workflow |
| Customer account | `/s/:slug/auth` | Existing store authentication flows |
| Orders | `/s/:slug/orders` and `/s/:slug/orders/:orderId` | Existing customer order list and detail |
| Merchant workspace | `/s/:slug/merchant/...` | Existing merchant operations; not restyled by this phase |
| Platform console | `/platform` | Existing platform operations; not restyled by this phase |

## 4. Research basis and design decisions

This phase follows common technical-commerce patterns without copying another store's branding:

- **Baymard — Product Finding & Navigation:** supports clear category discovery, visible filter/sort controls, and understandable product-list navigation. The existing catalog API already supports search, category selection, sorting, and pagination; this phase focuses on making product discovery easier without inventing unsupported filter facets.
- **Newegg — Computer components catalog:** provides a relevant specialist-retail reference for category-led discovery and stock/brand/specification-oriented comparison. The current API does not yet expose the full technical attributes, so the comparison UI intentionally limits itself to available fields.
- **W3C WCAG 2.2:** informs keyboard operability, visible focus, semantic controls, and touch-target sizing. Interactive image thumbnails and compare/save controls expose button semantics and accessible names.
- **web.dev — Image performance:** informs the eager/high-priority loading for the primary product image and lazy loading for off-screen images/thumbnails. This avoids treating every image as critical content.

References:

1. Baymard Institute, Product Finding & Navigation: <https://baymard.com/research/product-finding-navigation>
2. Baymard Institute, Product Page UX research (product imagery, buy section, specifications, reviews, shipping/returns): <https://baymard.com/research/product-page>
3. Newegg, Components & Storage catalog (component taxonomy, shopping tools, and buying guides): <https://www.newegg.com/Components-Storage/Store/ID-1>
4. W3C, Web Content Accessibility Guidelines (WCAG) 2.2: <https://www.w3.org/TR/WCAG22/>
5. W3C, Understanding WCAG 2.2: <https://www.w3.org/WAI/WCAG22/Understanding/>
6. web.dev, Responsive images: <https://web.dev/learn/design/responsive-images/>

## 5. Data gaps — required for a complete specialist computer store

These are contract/content gaps, not problems that can be fixed honestly with CSS or hard-coded demo values:

| Gap | Current limitation | Recommended next implementation |
|---|---|---|
| Technical specifications | Product summary/detail DTOs do not expose normalized specs such as CPU, GPU, RAM, storage, screen size, ports, or compatibility. The new product page shows an explicit not-provided state until the data exists. | Add a structured specification schema with category-specific attributes and render comparison rows only when values exist. |
| Advanced catalog filters | Current `getProducts` parameters are page, page size, search, category, and sort. There are no server-backed price range, manufacturer, stock, rating, promotion, or hardware-spec facets. | Extend the catalog query and response with validated filter parameters and facet metadata; do not filter only the current page client-side. |
| Cart/order product imagery | `CartItemDto` and `OrderItemDto` have no product image URL. The UI now reuses a bounded browser cache populated from catalog items the customer has loaded/viewed/saved/added; cold cache or unseen items still fall back to the neutral image placeholder. | Add nullable `primaryImageUrl` to both cart and order item read models, sourced from published product media, for reliable cross-device and cold-cache rendering. |
| Category imagery | Public category DTO has no image URL. | Add optional category media and a merchant upload/select flow. |
| Reviews and ratings | Current catalog contracts do not expose review/rating data. | Add verified review records, moderation, aggregate rating, and review count before adding stars. |
| Warranty / return policy | No product-level warranty or store return-policy content is present in the inspected public product/store DTOs. | Add merchant-managed policy content and bind UI only to published values. Do not show generic promises as actual store policy. |
| Shipping details | Public store identity includes delivery/pickup capability flags, not delivery zones, fees, ETAs, or exclusions. | Surface the existing delivery quote/configuration during checkout; add public delivery-policy content only when a merchant configures it. |
| Trust/legal pages | No merchant-authored privacy, terms, returns, or warranty content is exposed by the current public read model. | Introduce versioned, merchant-managed public policy pages with publish/preview states before linking customer-facing legal copy. |
| Product URL semantics | Product URLs are currently ID-based and shareable, but not human-readable slugs. | Consider stable public product slugs while retaining ID lookup/backwards compatibility. |

### Online-only NexaCore configuration

NexaCore is intended to operate as an online store rather than a walk-in retail location. Verify in merchant settings that pickup is disabled unless there is a real customer pickup arrangement, and verify that any `publicAddress` value is appropriate to disclose. The frontend intentionally respects backend configuration and does not force fulfillment behavior client-side.

## 6. Explicitly not fabricated

This phase does not invent technical specifications, ratings, review counts, category photographs, cart photographs, shipping prices, delivery dates, warranty periods, return guarantees, or legal policy language. The UI shows only the data currently supplied by the application and identifies the data needed for the next backend phase.

## 7. Validation status

- Source-level route and component inspection completed.
- Router tests added for the new product-detail route and an encoded product identifier.
- Added focused unit tests for store-scoped product-image caching, cache updates, null-image handling, and the 100-product bound.
- A final TypeScript transpile pass covered all 110 TS/TSX source files with 0 syntax diagnostics. The stylesheet passed structural delimiter checks (562 matched brace pairs and 576 matched parenthesis pairs). These checks do not replace dependency-backed type-checking.
- `npm ci --ignore-scripts --no-audit --no-fund --prefer-offline` did not complete within the available command window. The shell reports Node `v22.16.0`, below the project engine requirement (`^22.22.2 || ^24.15.0 || >=26.0.0`). Therefore a dependency-backed typecheck, lint run, unit suite, production build, Playwright suite, and axe audit were not completed and must not be inferred from source inspection alone.

From `web/` run:

```bash
npm ci
npm run typecheck
npm run lint
npm test
npm run build
npm run e2e
```

Before production, test Arabic RTL and English LTR at 360px, 768px, 1024px, and 1440px; include direct deep-link refresh, logged-out add-to-cart, unavailable products, missing/broken images, compare-table removal, mobile bottom navigation overlap, and keyboard-only navigation.

## 8. Release recommendation

Phase 4 is an applied frontend UX extension, not a production-readiness sign-off. The next highest-value engineering step is to define category-specific product specifications and extend the cart/category media read models. Then add merchant-managed reviews and policy content, wire public policy pages to published configuration, and run the complete CI and accessibility checks.
