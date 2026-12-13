# Frontend Engineering Delivery — Commerce Polish Pass 2

**Scope:** Storefront UI/UX refinement for the existing RetailFlow `web/` application.  
**Base:** The previously delivered `retailflow-frontend-replacement-2026-12-12.zip`.  
**Primary focus:** NexaCore storefront components and the header cart summary.

## 1. What changed

### Header cart summary

- The header cart now presents the cart icon, item-quantity badge, cart label, and subtotal in one compact summary surface, following the supplied reference image.
- The quantity remains the sum of item quantities, not the number of distinct product rows.
- Guest cart count and subtotal are read from the existing store-scoped guest-cart model (`readGuestCart`).
- Authenticated cart count and subtotal are read from the existing `customerApi.getCart` response (`CartDto`).
- The displayed currency is taken from the cart's `currencyCode`, and the amount uses the existing `formatMoneyAmount` helper. This preserves the frontend's currency minor-unit rules (including three decimal places for JOD).
- The accessible name includes the item quantity and formatted total.
- The small-screen variant keeps the amount visible while reducing label and spacing to fit the header.

### Storefront components refined

- **Header and search:** clearer visual hierarchy, refined search field, stronger focus treatment, calmer borders, and more legible actions.
- **Product cards:** more consistent media panels, elevated card surfaces, stronger price hierarchy, improved stock/action controls, and more deliberate hover/focus states.
- **Category tiles and chips:** better spacing, selected state, icon wells, and interaction feedback.
- **Discovery tools:** more cohesive filter/search/sort container and improved focus styling.
- **Deals, arrivals, and brands:** consistent surfaces, product rail spacing, and action treatments.
- **Footer:** clearer surface treatment and more consistent interaction states.
- **Checkout/cart surfaces:** presentation-only refinements to existing form controls and panels.

The new visual overrides live in `src/styles/nexacore-commerce-polish.css` and are loaded last from `src/styles/index.css`. They do not replace the current theme or redesign other tenants.

## 2. Behavior and contract preservation

This pass does not change:

- API routes, request/response DTOs, backend code, or persistence.
- Authentication, session, authorization, CSRF, or tenant/store resolution.
- Cart add/update/remove operations, checkout submission, or order transitions.
- Existing route paths or navigation callbacks.

The header summary is a read-only presentation of values already returned by the existing cart sources. No independent price calculation was introduced for the authenticated cart.

## 3. Verification performed

| Check | Result |
|---|---|
| CSS parser | 7 CSS files parsed; no top-level parse errors |
| TypeScript/TSX parser | 124 source files parsed; no parser diagnostics |
| Cart-summary regression test | Added in `AppHeader.test.tsx`; not executed in this environment |
| Full TypeScript typecheck | Not executed |
| ESLint | Not executed |
| Vitest suite | Not executed |
| Vite production build | Not executed |
| Playwright / browser regression | Not executed |
| Backend integration | Not executed; no running Product Host/backend supplied |

Dependency installation was attempted with `npm ci --no-audit --no-fund` and exceeded the 120-second environment limit. The available runtime is Node `v22.16.0`, while this project pins Node `24.22.1` in `.nvmrc` and declares a minimum supported Node engine of `^22.22.2 || ^24.15.0 || >=26.0.0`. npm reported `EBADENGINE` warnings for the project, jsdom, and undici. Therefore the test and build statuses above are **not run**, not passing and not failing.

## 4. Standards and implementation references

- [W3C — WCAG 2.2, Understanding Success Criterion 2.5.8: Target Size (Minimum)](https://www.w3.org/WAI/WCAG22/Understanding/target-size-minimum): informs the sizing and spacing of pointer targets. This delivery is not a full WCAG conformance audit.
- [MDN — `prefers-reduced-motion`](https://developer.mozilla.org/en-US/docs/Web/CSS/Reference/At-rules/%40media/prefers-reduced-motion): informs reduced-motion behavior for non-essential transitions and transforms.

## 5. Replacement instructions

1. Keep a backup of the current `web/` folder.
2. Extract the ZIP and replace the existing `web/` folder with the included `web/` folder.
3. In PowerShell, from the new `web/` directory, run:

   ```powershell
   nvm install 24.22.1
   nvm use 24.22.1
   npm ci
   npm run typecheck
   npm run lint
   npm test
   npm run build
   ```

4. Start the actual Product Host/backend and run `npm run e2e` against the configured environment before promoting the bundle to production.

The archive intentionally excludes `node_modules/` and `dist/`. Rebuild `dist/` from the updated source after dependency installation.
