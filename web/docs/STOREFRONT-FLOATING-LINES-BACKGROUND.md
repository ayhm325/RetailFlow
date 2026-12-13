# Storefront FloatingLines Background

## Scope

`FloatingLines` is mounted once by `AppShell` for public store routes that have an active store slug, excluding merchant dashboard routes. This includes the storefront, catalog, product details, customer account, saved products, cart, checkout, customer orders, tracking and store authentication flows.

The layer is shared across SPA navigation, so moving between store pages does not create another WebGL context.

## Implementation

- WebGL component: `src/components/ui/FloatingLines.tsx`
- Store integration: `src/features/storefront/components/StorefrontAtmosphere.tsx`
- Layer styles: `src/styles/components/floating-lines.css`
- App shell mount: `src/app/App.tsx`

The layer is fixed to the viewport, marked `aria-hidden`, and uses `pointer-events: none`; it cannot intercept clicks, touch, text selection or keyboard focus. Store header, main content and footer are explicitly layered above it.

## Visual settings

The supplied React Bits palette is retained (`#e945f5` to `#ffffff`) with all three waves enabled. The effect uses a more restrained glow/opacity for the white NexaCore storefront than the isolated demo so that content remains the visual priority.

Compact viewports use fewer lines, a lower device-pixel ratio, reduced glow and no pointer interaction/parallax/click swirl.

## Performance and accessibility

- WebGL2 draws one full-screen canvas shared across all customer-facing store routes.
- `ResizeObserver` resizes the canvas only when its container changes.
- `IntersectionObserver` and `visibilitychange` suspend rendering when it is not visible.
- The component responds to live `prefers-reduced-motion` changes and draws one static frame instead of running a continuous animation-frame loop in reduced-motion mode.
- No external package was added; the component uses React and browser WebGL2 APIs only.
- If WebGL2 is unavailable, CSS radial gradients preserve a subtle ambient background.

## Boundaries

The background is not mounted on the portal, platform administration or merchant dashboard. Store customer pages share one background instance; individual pages must not instantiate their own copy.
