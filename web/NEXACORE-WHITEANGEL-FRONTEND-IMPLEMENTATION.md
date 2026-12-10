# NexaCore — White Angel Storefront and Full-Stack Catalog Upgrade

## Scope and visual ownership

This implementation uses the public White Angel storefront as the interaction and information-architecture reference, while retaining the RetailFlow application foundation and using a light white/blue storefront visual system. The reference's name, logo, colors, product imagery, copy, and other proprietary brand assets are not copied. NexaCore's red accent, marks, brand assets, bilingual behavior, and store routes remain the product identity. The customer storefront now uses a light white / soft-gray retail palette instead of the previous dark shell.

The intention is a comprehensive front-end reconstruction of the observed public shopping experience, not a screenshot-only mock-up. Where backend data is not currently available, the UI surfaces the required contract and renders only data actually returned; it does not fabricate product discounts, stock, ratings, brands, review counts, or policy commitments.

## Page and route inventory

All routes are rooted at `/s/:storeSlug`.

| Route | Page / surface | Included interactions |
|---|---|---|
| `/` | RetailFlow portal | Existing platform entry remains intact |
| `/s/:slug` | Store home | Hero, category discovery, latest products, offer rail, brand rail, product discovery, recently viewed, comparison shortcut |
| `/s/:slug/shop` | All-products archive | Full catalog, category/brand filters, price and availability, technical facets, sort, search, page size, pagination, quick-view modal, wishlist, compare, add to cart |
| `/s/:slug/categories` | Category directory | Category image/icon, title, product count, navigation |
| `/s/:slug/category/:categorySlug` | Category archive | Category banner, description, total count, stock summary, price range, popular brands, filter panel, sort, search, pagination, product cards |
| `/s/:slug/brands` | Brand directory | Searchable A–Z directory, brand mark/fallback, product count |
| `/s/:slug/brand/:brandSlug` | Brand archive | Brand identity, product listing, catalog filters and sort |
| `/s/:slug/deals` | Deals archive | Only products returned by `onSale=true`; discount appears only where both regular and sale prices exist |
| `/s/:slug/new-arrivals` | New arrivals archive | Newest sorting and data-driven new labels |
| `/s/:slug/products/:productId` | Product details | Breadcrumbs, image gallery, availability, brand, SKU, rating, pricing/savings, quantity, add-to-cart, wishlist, compare, assurance cards, description/features, specifications, related products, same-brand products |
| `/s/:slug/saved` | Wishlist | Persisted saved products, remove, product navigation, add to cart |
| `/s/:slug/compare` | Product comparison | Up to four products, side-by-side price/stock/brand/rating/warranty/description/specifications, remove and clear |
| `/s/:slug/cart` | Cart | Guest and authenticated cart, quantity, removal, clear, summary, delivery estimate |
| `/s/:slug/checkout` | Checkout | Delivery/pickup selection, delivery zone, address validation, COD summary and order submission; guest is prompted to authenticate while preserving cart |
| `/s/:slug/auth` | Customer sign-in / registration | Existing auth page; guest cart remains local and is merged after successful authentication and cart load |
| `/s/:slug/account` | Customer account | Profile summary and links to orders, saved products, compare, tracking |
| `/s/:slug/orders` | Order history | Existing authenticated order list |
| `/s/:slug/orders/:orderId` | Order detail | Existing order detail and status information |
| `/s/:slug/track` | Order tracking | Order number + phone, tracking response and status timeline |
| `/s/:slug/about` | About NexaCore | Bilingual informational layout; copy is a store-owner draft |
| `/s/:slug/return-policy` | Returns and exchanges | Bilingual policy layout; terms must be replaced with approved store policy |
| `/s/:slug/privacy-policy` | Privacy | Bilingual policy layout; must be reviewed against actual data handling |
| `/s/:slug/terms` | Terms and conditions | Bilingual policy layout; must be replaced with approved store terms |
| `/s/:slug/merchant/*` | Merchant workspace | Existing merchant tools and routes retained |
| `/platform/*` | Platform admin | Existing platform routes retained |

## Shared storefront chrome

- Light customer storefront surfaces: white header and footer, pale gray page canvas, red accent actions, neutral borders, and darker readable text.
- The NexaCore wordmark was adjusted for light backgrounds; the original NexaCore red mark and name remain intact.
- Dedicated `src/styles/nexacore-refresh.css` and `src/styles/nexacore-whiteangel-layout.css` layers are imported after the legacy theme so the light palette and revised retail composition override the NexaCore customer storefront without changing API behavior.

- Compact two-row storefront masthead: utility details, NexaCore wordmark, wide rounded search field, account, wishlist, compare, and a cart summary.
- Horizontal scrollable department ribbon with an All Categories control, live categories from the catalog API, and direct links to offers, brands, all products, and order tracking.
- Three-column mega menu based on the reference information architecture: a vertical department list with available product counts, an active department feature panel (using the category image or the newest real product image when available), and popular brands loaded from the public brand endpoint. Hover/focus changes the featured department; click navigates to its catalog.
- Full-bleed campaign hero with a purpose-created NexaCore workstation image on a light showroom background, concise copy, category CTA, arrows, and slide indicators.
- Search supports delayed suggestions, click-through, and keyboard navigation.
- Mobile navigation and mobile search controls are separate from desktop menu behavior.
- Store footer includes shop, customer care, informational pages, category links, public contact details, and back-to-top action.
- Page navigation uses the existing SPA router, with breadcrumbs and route-aware active states.
- The storefront visual overrides are scoped to `.rf-app-shell--nexacore`; merchant and platform surfaces are not intentionally restyled.

## Cart and persistence behavior

- Guest cart is stored per store in browser localStorage and updates the header count across tabs.
- Guest can add products from home, category/brand/deals archives, saved items, and product details.
- Quantity changes, line removal, clear cart, empty cart, and checkout handoff are supported for guests.
- Guest checkout directs to customer authentication without deleting the local cart.
- After authentication, guest items are synchronized to the server cart. Merge uses `max(serverQuantity, guestQuantity)` per product so a partially completed retry cannot double quantities. Local guest cart is cleared only after all synchronization requests succeed.
- Wishlist and compare selections are saved per store locally. Compare is limited to four products.

## Functional data rules

- A sale badge and crossed-out regular price appear only when `regularPrice > price` is supplied.
- A discount percentage appears only when the API supplies a positive `discountPercent`; otherwise the UI avoids manufacturing a percentage.
- New labels use a supplied `createdAtUtc` timestamp and the agreed client threshold. The backend may provide a dedicated `isNew` field later if business rules differ.
- Ratings and review counts appear only when supplied.
- Brand archive links should use the canonical `brandSlug` field. The current UI has an ASCII name fallback for transitional compatibility.
- Specification filters and comparison rows depend on structured specification data. Missing values show as unavailable rather than inferred.
- Stock counts, price ranges, and product counts must come from the catalog API, not from the first page of products.

## Accessibility and responsive behavior

- Inputs have labels/accessible names, interactive states expose `aria-pressed`/`aria-selected`, product image controls have meaningful labels, and content sections use landmarks/headings.
- Menu/search overlays close on Escape and outside interaction.
- Reduced-motion preferences are respected for the NexaCore-specific transitions.
- Product grids, category and brand directories, filter controls, comparison tables, checkout columns, and footer columns respond to smaller breakpoints. Product cards expose an accessible quick-view action on pointer and touch layouts. Comparison tables remain horizontally scrollable rather than squeezing specification columns.

## Full-stack catalog delivery boundary

The catalog implementation now includes EF Core entities/configuration/migration, public catalog endpoints, merchant brand CRUD, hierarchical categories, brand association, compare-at pricing, featured flag, warranty, product specifications, search/facets, and merchant React forms. It does not reuse White Angel private code, logos, product photography, campaign artwork, or proprietary copy. Use original or properly licensed product images and brand assets. Private authenticated states, payment provider UI, business policy text, delivery terms, warranty commitments, and legal wording remain subject to store-owner configuration and verification.

## Visual fidelity revision — 2026-12-09

The first light refresh was not sufficiently close to the supplied visual reference: it retained a tall header, a generic link-based navigation row, a card-based mega menu, and an inset hero. The revised pass replaces those structures rather than only restyling their colors:

1. The standalone delivery-announcement band is removed from the NexaCore masthead. The logo, search, and customer actions share a compact central row.
2. The second row is now a scrollable live department strip with a distinct All Categories control.
3. The mega menu is rebuilt into three functional columns: departments, active department summary/visual, and popular brands.
4. The home campaign is a full-bleed banner using the new NexaCore light-showroom visual at `public/images/nexacore/hero-banner.webp`.

Mobile styles collapse the menu and preserve the category-first hierarchy. Existing API contracts and SPA routes are preserved; where a category image/count or brand logo is absent, the relevant optional visual/metadata is omitted rather than fabricated.


## Full-stack catalog implementation — 2026-12-09

- EF Core migration: `20261209220000_AddStorefrontCatalogCapabilities`.
- Domain entities: `Brand` and `ProductSpecification`; `Category` now supports parent/child hierarchy.
- Product data: brand relationship, compare-at price, featured flag, warranty, structured specification groups. Existing data is preserved: new columns are nullable or use safe defaults.
- Public API: brands, filter facets, hierarchical category data, brand/price/stock/technical specification filters, sale/featured filters, and sort options.
- Merchant API/UI: category parent/metadata management, brand CRUD, and product create/edit for brand, compare-at price, featured state, warranty, and specifications.
- Seeder: `tools/NexaCoreCatalogSeeder/data/nexacore-catalog-seed.json` declares 38 categories (19 roots + 19 children), 72 brands, and five demo products kept in Draft state. It is restricted to the `nexacore` store configured with JOD.
- Multi-tenant integrity: composite store-scoped foreign keys and service-level ownership checks guard product/category/brand/specification links.
- Validation status: TypeScript/TSX syntax transpilation passed for 119 source files. Full React typecheck/build and .NET build/tests were not run in this environment because npm dependencies could not be restored offline and the installed Node/.NET SDK versions do not satisfy the project requirements. Run the full commands in the environment described in the root `WHITE-ANGEL-FULLSTACK-UPGRADE.md`.
