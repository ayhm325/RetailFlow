# FloatingLines Store Background — Implementation Report

**Date:** 12 December 2026  
**Base archive:** `retailflow-frontend-component-decomposed-2026-12-12.zip`

## Delivered behavior

The supplied React Bits `FloatingLines` component is now integrated as one shared ambient background for public store routes. It is mounted by `AppShell`, not by each page, so SPA route changes reuse the same canvas and WebGL context.

Included routes: storefront/home, product details, shop/catalog/category/brand/deals/new arrivals, compare, saved items, account, cart, checkout, tracking, customer orders/order details, store login, invitation acceptance, email confirmation and password recovery.

Excluded routes: root portal, platform administration and merchant dashboard. The merchant dashboard intentionally remains visually separate from the customer-facing storefront.

## Code changes

| File | Responsibility |
|---|---|
| `src/components/ui/FloatingLines.tsx` | Reusable WebGL2 primitive based on the user-supplied React Bits implementation |
| `src/features/storefront/components/StorefrontAtmosphere.tsx` | Shared responsive configuration and single decorative layer |
| `src/features/storefront/components/StorefrontAtmosphere.test.tsx` | Component-level regression test without requiring WebGL in jsdom |
| `src/features/storefront/index.ts` | Public feature export for AppShell integration |
| `src/app/App.tsx` | Mounts the background once for public store routes |
| `src/styles/components/floating-lines.css` | Fixed layer, fallback gradients and stacking rules |
| `src/styles/index.css` | Imports the new component stylesheet |

## Visual configuration

- Gradient retains the supplied `#e945f5` → `#ffffff` palette.
- Top, middle and bottom waves are enabled.
- Desktop: 10 lines per wave, 1px line width, 0.72 animation speed, controlled glow and parallax/click interaction.
- Compact screens (≤700px): 5 lines per wave, lower DPR and glow, slower movement, and pointer interaction disabled.
- `lightMode` is enabled because the storefront uses a light surface palette; the supplied dark-mode default would be less suitable behind white/light cards.
- Visual intensity is deliberately lower than the isolated demo so product imagery, prices, CTAs and forms remain the primary focus.

## Performance and accessibility safeguards

- One fixed full-viewport WebGL canvas is reused while navigating between customer-facing pages.
- No third-party package was added; `package.json` and `package-lock.json` are unchanged.
- `pointer-events: none` ensures the canvas never blocks clicking, touch, text selection or keyboard focus.
- The layer is `aria-hidden` and contributes no screen-reader content.
- Canvas resolution is capped to the configured DPR (1.75 desktop / 1.25 compact) and the source component already caps DPR at 2.
- Existing `ResizeObserver`, `IntersectionObserver` and `visibilitychange` handling controls resize and visibility.
- The component listens for live `prefers-reduced-motion` changes. Reduced-motion mode draws a static frame and stops the continuous `requestAnimationFrame` loop.
- CSS radial gradients remain as a visual fallback if a WebGL2 context cannot be created.
- The store header keeps its original sticky positioning and z-index; main content and footer are layered above the background.

## Verification

- 159 TypeScript/TSX source and test files parsed with zero syntax diagnostics using the globally available TypeScript parser/transpiler.
- 707 relative and `@/` import references checked; zero unresolved imports.
- 29 CSS files checked; braces are balanced and relative CSS imports resolve.
- Component test added to verify the shared decorative layer and desktop settings.
- No API, DTO, route URL, authentication, session, CSRF, cart or checkout code was changed.

### Verification limits

The full TypeScript semantic typecheck, ESLint, Vitest, production build and E2E suites were not run because this archive does not include `node_modules`, and the available Node v22.16.0 is below the project's declared engine range (`.nvmrc` specifies v24.22.1). A headless Chromium shader runtime check was attempted, but the environment could not initialize EGL/SwiftShader WebGL; therefore WebGL shader runtime rendering has not been independently verified in this container. The CSS fallback remains available in browsers where WebGL2 is unavailable.

## Install / validate

Replace the existing `web` folder with the archive's `web` folder, then run in PowerShell:

```powershell
nvm use 24.22.1
npm ci
npm run typecheck
npm run lint
npm test
npm run build
npm run e2e
```

E2E needs the Product Host/Backend and the configured Playwright browser.
