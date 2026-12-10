# NexaCore Light Storefront Refresh

## Objective

Refresh the complete NexaCore customer storefront using the publicly visible White Angel ecommerce experience as a reference for retail information architecture and interaction patterns. Preserve NexaCore branding, its red accent, existing product data, SPA routes, and RetailFlow integration. Do not reuse White Angel logos, product photos, source code, copy, or other proprietary assets.

## Visual system

- Canvas: `#f6f7f9`
- Surface: `#ffffff`
- Secondary surface: `#f1f3f6`
- Primary text: `#202938`
- Secondary text: `#667085`
- Border: `#e2e6ec`
- Brand accent: `#cf2638`
- Interactive controls use white/red surfaces with visible hover, focus, active, disabled, and count states.
- Product images use contain sizing on a soft neutral media surface.
- Main storefront content uses a full-bleed campaign banner followed by centered retail-width sections; archive and detail pages retain a readable centered content width.

## Covered customer experiences

| Area | Existing route / component | Visual treatment
|---|---|---|
| Header and navigation | `AppHeader` | Compact masthead, rounded search, customer action icons, live horizontal category rail, scroll controls, three-column category/department/brand mega menu
| Homepage | `StorefrontPage` | Campaign hero, category discovery, deal rail, brand rail, new arrivals, product discovery, recently viewed
| Product card | `StoreProductCard` | Product imagery, badges, brand/category, availability, pricing, compare, wishlist, quick view, add to cart
| Catalog and category | `StoreCommercePages` | Breadcrumbs, filter sidebar, price/availability/brand/spec filters, sorting, pagination, product grid
| Brand directory and brand archive | `StoreCommercePages` | Brand logo tiles, counts, archive filtering and products
| Product detail | `ProductDetailsPage` | Gallery, price, availability, quantity, add-to-cart, wishlist, compare, assurance content, tabs, specifications, related items
| Deals and new arrivals | `StoreCommercePages` | Data-driven product archives
| Saved and compare | Saved / compare views | Saved product list, side-by-side comparison, remove/clear actions
| Cart and checkout | `CartCheckoutPage` | Cart lines, quantity, removal, summary, fulfillment options and order submission flow
| Customer center | Account, auth, orders, order details, tracking | Account entry, order status and tracking experiences
| Information pages | About, returns, privacy, terms | Readable editorial content layout
| Footer | `StoreFooter` | Shop, categories, customer care, information, contact and back-to-top

## Implementation notes

- New visual overrides live in `src/styles/nexacore-refresh.css` and `src/styles/nexacore-whiteangel-layout.css`, imported after `retailflow.css` in `src/styles/index.css`.
- All major styling overrides are scoped to NexaCore customer storefront selectors. Merchant dashboard and platform admin styling is not intentionally changed.
- NexaCore SVG wordmark text now uses dark ink for legibility on light surfaces; the compact mark uses a white tile.
- The home hero is now a full-bleed light showroom banner with a dedicated NexaCore workstation visual, concise copy, category CTA, slide controls, and pagination.
- The header no longer adds a standalone delivery-announcement band; delivery/pickup capability remains available in checkout and the store's existing customer information surfaces.
- Mega-menu departments and brands are loaded from existing public catalog endpoints. Optional counts and images render only when supplied.
- API failure banners are suppressed on the default NexaCore home view so incomplete backend work does not visually break the design review; errors remain visible on filtered/search views and other flows.
- The existing API adapters and DTOs remain the source of product, category, price, stock, ratings, brands, and order data. Missing values continue to use existing empty / unavailable states rather than invented data.
- No backend implementation is included in the uploaded archive. It contains the `web/` frontend application only.

## Validation boundary

The source archive was inspected and the frontend components, scoped layout styles, hero image asset, and implementation notes were updated. TypeScript/TSX transpile syntax and CSS parsing checks passed for the modified source files. Dependency installation and automated builds still need to be run in a supported Node runtime. The package requires Node `^22.22.2 || ^24.15.0 || >=26.0.0`; the available runtime during this pass was Node `22.16.0`, which is below the declared engine range. `node_modules` is not present in the source workspace, so a full TypeScript typecheck, Vite build, and Vitest run could not be performed offline.
