# RetailFlow Frontend Architecture

This document describes the current feature-oriented source layout. It is an organizational refactor: public API contracts, route URLs, DTOs, authentication/session behavior, cart and checkout workflows, and business rules are intentionally unchanged.

## Source tree

```text
src/
├── api/                    # HTTP client, DTO contracts, endpoint adapters
├── app/
│   ├── App.tsx             # Root application shell and route rendering
│   ├── components/         # Shell composition (e.g., AppHeader.tsx)
│   ├── hooks/              # App-level shell hooks
│   ├── view-models/        # App-level view models
│   └── router.tsx          # SPA URL parsing and route state
├── components/
│   ├── shared/             # Cross-feature application UI (footer, banners)
│   └── ui/                 # Design-system primitives used across features
├── features/
│   ├── auth/               # Authentication, invitation and recovery pages/components
│   ├── cart/               # Cart/checkout pages, components and guest-cart state
│   ├── catalog/            # Catalog validation and cross-feature product image cache
│   ├── customer-orders/    # Customer order pages and order-specific components
│   ├── merchant/           # Merchant dashboard, merchant sections and navigation
│   ├── platform-admin/     # Platform administration experience, auth/MFA and overview components
│   ├── portal/             # Root portal/entry page
│   └── storefront/         # Catalog, product detail, home, commerce pages and saved/compare state
├── lib/                    # Framework-light shared utilities (formatting, navigation, storage, motion)
├── state/                  # App-wide store session and cross-surface events
├── styles/
│   ├── base/               # Shared tokens and application foundations
│   ├── components/         # Shared component-level styles
│   ├── features/           # Feature CSS grouped by purpose
│   └── themes/storefront/    # Tenant-specific Storefront theme layers
└── test/
    ├── integration/       # Tests spanning multiple feature boundaries
    └── setup.ts            # Vitest setup
```

## Dependency direction

The intended dependency direction is:

1. `app` composes route-level feature pages, owns URL parsing/navigation state, and contains shell orchestration UI such as `AppHeader`.
2. `features/*` own their pages, components, and domain-specific client state.
3. Feature modules may consume shared `api`, `components/ui`, `components/shared`, `lib`, and app-wide `state` contracts. Shell-level `app/components` may compose small state projections from several features.
4. Shared components and `lib` must not import feature pages or route composition from `app`. Shared navigation event behavior therefore lives in `lib/navigation.ts`; the route parser remains in `app/router.tsx`.
5. `api` remains the only frontend boundary for backend contracts and HTTP operations. Do not duplicate DTOs in features.

Cross-feature dependencies are deliberately narrow and currently flow through barrel entrypoints (`features/{cart,catalog,storefront}/index.ts`; other feature folders do not currently expose `index.ts`): `storefront` uses the public cart actions and catalog cache; `cart` and `customer-orders` use catalog image-cache data; `app` composes storefront/cart state for the global header. There are no feature-to-feature cycles. Keep internal implementation files private to their owning feature.

## Feature ownership

| Feature | Owns |
|---|---|
| `auth` | Login, store auth, invitations, email confirmation, password recovery |
| `cart` | Checkout pages, cart UI, guest cart storage/hook |
| `catalog` | Store-scoped public product image cache shared by cart and order surfaces |
| `customer-orders` | Customer order list/detail and order status UI |
| `merchant` | Merchant dashboard sections, merchant navigation and settings |
| `platform-admin` | Platform administration page and platform-specific UI |
| `portal` | Root portal page |
| `storefront` | Catalog, categories/brands, product details, home sections, saved and compare state |

App-wide store session and cross-surface cart update events remain under `state/`. Store-scoped catalog validation and image-cache logic live with `features/catalog`; the generic same-tab/cross-tab subscription helper, browser JSON storage helper, and SPA anchor-interception helper live under `lib/`.

## Styling organization and cascade safety

`styles/index.css` is the sole global style entrypoint. It imports tokens and shared component styles first, the ordered `retailflow.css` aggregator second, and Storefront tenant layers last. The old 5,439-line `retailflow.css` source was divided into 18 contiguous CSS modules. Their concatenation was verified byte-for-byte against the source archive (SHA-256 `8ebb225fa2c88bec44b4f35804a1911d7a8688a56a54ad67efd33680afb5167b`). The import sequence intentionally preserves the original cascade; do not reorder modules casually.

Storefront layers are now under `styles/themes/storefront/` (`14` CSS files total): `index.css` imports `refresh`, `storefront-layout`, `commerce-polish`, and `white-shell-polish` in order, while the remaining `10` theme modules are imported inside `retailflow.css`. Avoid adding a new global override at the end as a first response; prefer updating the owning feature/theme module.

## Tests

Feature behavior tests are colocated with the feature module they cover. Cross-feature journeys and contract integration tests live in `test/integration/`. Add tests alongside new feature code and add an integration test only when behavior crosses a feature boundary.

## Controller, view-model, and presentation decomposition

The latest decomposition pass extracted independent responsibilities from the largest screens:

| Area | Extracted responsibility | Owner |
|---|---|---|
| Merchant overview | Abortable slice loading and refresh orchestration | `features/merchant/hooks/useMerchantOverviewData.ts` |
| Merchant overview | Counts, setup warnings, action items and readiness derivation | `features/merchant/view-models/merchant-overview.view-model.ts` |
| Merchant products | Product list status, category label and available-stock derivation | `features/merchant/view-models/merchant-product-list.view-model.ts` |
| Merchant products | Product action controls and form parsing/validation | `features/merchant/components/products/` |
| Merchant orders | Fulfillment/COD/failure transition rules and action controls | `features/merchant/components/orders/` |
| Platform admin | Login card, TOTP enrollment flow and overview KPI presentation | `features/platform-admin/components/` |
| Platform admin | Status labels and lifecycle capability mapping | `features/platform-admin/view-models/platform-admin.view-model.ts` |
| App shell | Cart/saved/compare summary state and navigation fallback data | `app/hooks/` and `app/view-models/` |

The page components remain the composition boundary for their workflows. Hooks own asynchronous slice state where that state is independent, view-models contain deterministic derivation, and presentational components receive typed values and callbacks. Do not move API mutations or status transitions into generic UI components.

## File decomposition rules

- Keep files cohesive around one page, feature component, hook, API adapter, or pure utility.
- Split a large page when there are independent sections with stable inputs/outputs; keep state orchestration in the page or a feature hook.
- Extract pure formatting/mapping logic to a model/helper module only when it is reused or independently testable.
- Avoid extracting every small JSX fragment into a file; component boundaries should represent reusable behavior or meaningful ownership.
- Do not split CSS by selector count alone. Split by contiguous semantic sections and preserve import order, then use visual regression to validate the cascade.
- Keep backend DTOs, endpoint paths, authentication semantics and business transitions unchanged unless a separately reviewed backend contract change is approved.

## Remaining large orchestrators

The pass reduced `AppHeader`, `MerchantOverviewSection`, and `PlatformAdminPage`, and extracted independent rules/actions/view models from merchant products and orders. `MerchantProductsSection` and `MerchantOrdersSection` remain comparatively large because their forms, optimistic-concurrency conflict handling, fulfillment transitions, and confirmation dialogs share state. Keep these orchestration boundaries intact until dialog/controller extraction can be covered by interaction tests. Their current extracted seams are the safe starting points for the next incremental pass.

## Storefront atmosphere layer

The decorative `WebThreads` WebGL background is mounted once in `AppShell` for public store routes (excluding merchant dashboard routes). It lives in `features/storefront/components/StorefrontAtmosphere.tsx`, uses the reusable primitive in `components/ui/WebThreads.tsx`, and is layered behind the header, main content and footer. Individual pages must not instantiate their own background. See `docs/STOREFRONT-WEB-THREADS-BACKGROUND.md` for the motion, performance and fallback behavior.
