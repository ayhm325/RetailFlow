# Storefront WebThreads Background

## Scope

`WebThreads` is mounted once by `AppShell` for public store routes that have an active store slug, excluding merchant dashboard and store auth routes. This includes the storefront, catalog, product details, customer account, saved products, cart, checkout, customer orders, and tracking flows.

The layer is shared across SPA navigation, so moving between store pages does not create another WebGL context.

## Implementation

- WebGL component: `src/components/ui/WebThreads.tsx`
- Store integration: `src/features/storefront/components/StorefrontAtmosphere.tsx`
- Layer styles: `src/styles/components/storefront-atmosphere.css`
- App shell mount: `src/app/App.tsx`

The layer is fixed to the viewport, marked `aria-hidden`, and uses `pointer-events: none`; it cannot intercept clicks, touch, text selection or keyboard focus. Store header, main content and footer are explicitly layered above it.

## Visual settings

Uses `colors={['#CF2638', '#FF5E7E', '#E945F5', '#5227FF']}` with `lightMode` enabled for the white storefront canvas, `threadCount={6}` on desktop (`4` on compact viewports), `spread={0.18}`, `frequency={5}`, `taper={1}`, `glow={0.02}`, `falloff={0.6}`, `thickness={1.1}`, `brightness={0.6}`, `mirror`, `intro`, and interactive pointer hover/click surges on non-compact viewports.

## Performance and accessibility

- WebGL2 draws one full-screen canvas shared across all customer-facing store routes.
- `ResizeObserver` resizes the canvas when its container changes.
- `IntersectionObserver` and `document.hidden` suspend rendering when it is not visible.
- The component checks `prefers-reduced-motion: reduce` and renders a static frame without advancing animation phases or click surges.
- No external package was added; the component uses React and browser WebGL2 APIs only.
- If WebGL2 is unavailable, CSS radial gradients preserve a subtle ambient background.

## Boundaries

The background is not mounted on the portal, platform administration or merchant dashboard. Store customer pages share one background instance; individual pages must not instantiate their own copy.
