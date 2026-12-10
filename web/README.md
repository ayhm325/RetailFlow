# RetailFlow Frontend (`web/`)

Same-origin React 19 + TypeScript + Vite + Tailwind CSS v4 + Radix UI single-page application hosted by `RetailFlow.Api` (Product Host).

## Architecture & Capabilities

- **Routing (`src/app/router.tsx`):** Portal (`/`), Storefront (`/s/{slug}`), Product Detail (`/s/{slug}/products/{productId}`), Store Auth (`/s/{slug}/auth`), Cart & COD Checkout (`/s/{slug}/cart`), Saved Items (`/s/{slug}/saved`), Customer Orders & Detail (`/s/{slug}/orders`, `/s/{slug}/orders/{orderId}`), Merchant Workspace (`/s/{slug}/merchant/{overview|orders|products|categories|zones|settings}`), and Platform Console (`/platform`).
- **API & Security (`src/api/client.ts`):** Central `fetch` wrapper enforcing `credentials: 'same-origin'`, `X-CSRF: 1` on unsafe methods, RFC 9457 `ProblemDetails` normalization, and per-request CSP `nonce` injection for Radix UI runtime styles (`src/main.tsx`).
- **Design System & Localization (`src/styles/tokens.css`, `src/styles/retailflow.css`, `src/lib/`):** Shared platform tokens with tenant-scoped NexaCore light retail overrides, Arabic RTL (`ar`) and English LTR (`en`) switching persisted in `localStorage` (`retailflow.lang`), Latin digits (`0–9`), `<bdi dir="ltr">` identifier isolation, and `Currency.MinorUnit` formatting parity. See [`docs/FRONTEND-REDESIGN.md`](docs/FRONTEND-REDESIGN.md) for the design rationale, scope, references, and validation notes.

## Local runtime

Use the Node version declared in [`.nvmrc`](.nvmrc) before installing dependencies. The matching `engines.node` field documents the supported runtime range.

## Scripts

- `npm run dev` — Start Vite dev server at `http://127.0.0.1:5173`
- `npm run typecheck` — Run strict TypeScript project-reference check (`tsc -b`)
- `npm run lint` — Run ESLint flat config (`eslint .`)
- `npm test` — Run Vitest unit & component test suite
- `npm run build` — Run `tsc -b && vite build`
- `npm run e2e` — Run Playwright + `@axe-core/playwright` E2E suite against Product Host


## Visual redesign

The frontend now uses a shared visual system across the storefront, product discovery, product details, cart/checkout, customer orders, merchant workspace, and portal. The pass preserves existing API contracts and commerce behavior. It also adds a skip link, clearer keyboard focus states, responsive product-card layout, and reduced-motion support.

See [`docs/FRONTEND-REDESIGN.md`](docs/FRONTEND-REDESIGN.md) for the first design pass and [`docs/FRONTEND-REDESIGN-PHASE-2.md`](docs/FRONTEND-REDESIGN-PHASE-2.md) for the expanded header, mega menu, autocomplete, category discovery, footer, saved-items behavior, real-store research, backend readiness map, and verification notes.


## NexaCore tenant brand integration

The NexaCore storefront identity from the supplied `NexaCore Ecommerce UI Kit` is integrated as a tenant-scoped visual theme. It activates when the public store name/slug identifies NexaCore. Other tenants, the merchant dashboard, and platform administration keep their existing visual systems and behavior.

See `docs/NEXACORE-BRAND-INTEGRATION.md` for the applied assets, tokens, scope boundaries, and verification steps.

## NexaCore UX engineering review

See [`docs/NEXACORE-UX-ENGINEERING-REVIEW.md`](docs/NEXACORE-UX-ENGINEERING-REVIEW.md) for the Phase 3 review, conservative improvements, API-dependent image limitations, online-only fulfillment configuration checks, and validation status.

See [`docs/NEXACORE-BRAND-ASSET-USAGE.md`](docs/NEXACORE-BRAND-ASSET-USAGE.md) for the standalone SVG logo usage rules and React examples.

See [`docs/NEXACORE-DESIGN-TOKENS.json`](docs/NEXACORE-DESIGN-TOKENS.json) for the tenant color and semantic token handoff.

## NexaCore Phase 4 UX engineering delivery

Phase 4 adds shareable product-detail links, category-matched local comparison using only currently available catalog fields, expandable category discovery, responsive image galleries, recently viewed and related-product journeys, and a bounded store-scoped image cache that improves cart/order photos when the product has been loaded or saved in that browser. It preserves the tenant-scoped NexaCore identity and existing checkout/auth behavior. See [`docs/NEXACORE-PHASE-4-UX-ENGINEERING-REVIEW.md`](docs/NEXACORE-PHASE-4-UX-ENGINEERING-REVIEW.md) for the full implementation inventory, research basis, known API/content gaps, and validation requirements.


## Full-stack catalog upgrade

See `../WHITE-ANGEL-FULLSTACK-UPGRADE.md` for the EF Core migration, new catalog entities, public/merchant API routes, catalog seeder, local verification commands, and known validation boundaries.
