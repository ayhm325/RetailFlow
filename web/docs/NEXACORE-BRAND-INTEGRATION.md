# NexaCore Brand Integration — RetailFlow Web

## Scope and architectural boundary

This change applies the supplied NexaCore visual identity to the NexaCore tenant's public/customer area (storefront, cart, saved items, authentication, and customer orders) only. It does not change routes, API contracts, DTOs, authentication, cart operations, checkout behavior, database models, or the merchant/platform application shell. Other tenants continue using their uploaded store logo and the existing RetailFlow storefront theme. The merchant dashboard and platform administration retain their existing application theme.

Tenant detection uses the existing public store identity (`storeName`, `storeSlug`) and current route slug. No new backend field is required. If the store is renamed and no longer identifies as NexaCore, it falls back to the normal tenant theme.

## Applied brand assets

- `public/brand/nexacore/logo.svg`: supplied horizontal concept wordmark.
- `public/brand/nexacore/logo-compact.svg`: supplied compact symbol used in tight header/footer/hero placements.
- `public/brand/nexacore/favicon.svg`: supplied concept favicon, retained as an asset for a future tenant-aware favicon hook.
- `public/images/nexacore/hero-workstation.webp`: supplied workstation hero image, optimized from the kit PNG (about 82 KB).

The uploaded store logo takes precedence for non-NexaCore tenants. NexaCore uses the supplied kit mark to keep the brand identity consistent.

## Applied visual language

The NexaCore storefront uses the kit tokens:
- Background: `#0B0F14`
- Surface: `#111821`
- Secondary surface: `#151E29`
- Elevated surface: `#1A2532`
- Primary accent: `#EF343B`
- Primary dark: `#BC1524`
- Text: `#F4F6F9`
- Muted text: `#99A5B4`
- Border: `#273342`
- Success: `#4DD39B`

The app shell applies the theme across public/customer routes. The header, search, category navigation, hero, product cards, category tiles, cart/order surfaces, and footer are themed with these values. The hero image is used as a decorative background, not as product data. The supplied concept uses Inter/Tajawal recommendations; existing application font loading and fallback configuration were not replaced in this pass.

## Data integrity

No demo prices, stock levels, product ratings, delivery promises, reviews, promotions, or category names were introduced. Existing API data continues to populate the product catalog, store identity, categories, availability, and contact details. The NexaCore tagline is brand copy from the supplied identity guide.

## Future backend / admin integration

If brand customization should be configurable for arbitrary tenants, add a store-level theme/brand configuration later (logo variants, primary/accent colors, typography preset, hero media URL, tagline). This pass intentionally avoids adding that backend capability or changing contracts.

## Verification

Run from `web/` after dependencies are installed:

```bash
npm ci
npm run typecheck
npm run lint
npm test
npm run build
npm run e2e
```

Browser-level RTL/LTR and responsive review is still required before production release.
