# Frontend Engineering Delivery — 12 December 2026

## 1. Delivery objective

Improve the existing RetailFlow frontend without rebuilding its architecture or changing the established backend contract. The implementation prioritizes safe, tenant-scoped UI consistency, accessibility behaviour, and image presentation while keeping the current page flows and interactions intact.

## 2. Scope preserved

This delivery changes frontend presentation and a small browser-preference utility only. It does not change:

- API endpoints, request/response DTOs, or API clients.
- Authentication, authorization, cookie/session handling, or CSRF integration.
- Cart persistence, checkout transitions, order workflows, or store/tenant identity.
- Existing route definitions, product selection, favorites, or comparison state.

The source archive contains the frontend workspace only; no backend source or running Product Host was supplied. Backend integration therefore remains outside the verified scope.

## 3. Work completed

### 3.1 NexaCore visual consistency

The older NexaCore stylesheet layers still contained blue accents and blue-tinted backgrounds alongside the approved light/red design tokens. These inconsistencies affected several areas, including older mega-menu states, campaign elements, product/category accents, the brand rail, and some customer/checkout controls.

The remaining legacy blue declarations in the NexaCore-scoped styles were normalized to the current red/rose palette and neutral surface tokens. The change is scoped to the existing NexaCore styles; it does not establish a new global theme for other tenants or merchant screens.

A CSS regression guard was added to prevent the retired palette from silently returning.

### 3.2 Respect reduced-motion preferences in JavaScript scrolling

Added `src/lib/motion.ts` with `getMotionSafeScrollBehavior()`:

- Returns `auto` when the user has enabled `prefers-reduced-motion: reduce`.
- Returns `smooth` when reduced motion is not requested.
- Falls back to `auto` when `matchMedia` is unavailable or execution is outside a browser.

Updated the existing horizontal rails, category navigation, back-to-top actions, storefront anchor scrolling, and merchant settings shortcut scrolling to use the helper. Existing CSS reduced-motion rules remain in place.

Unit tests were added for reduced, normal, and unsupported `matchMedia` cases.

### 3.3 Product image presentation

Added `decoding="async"` to the shared `ProductImage` component. This is a browser hint that allows the next paint to proceed without waiting for image decoding; it is not a guarantee of a measurable speed-up for every static image. Existing lazy/eager loading, fetch priority, aspect-ratio wrapper, loading skeleton, and error fallback behaviour are retained.

### 3.4 Existing interaction decisions retained

The compact 40×40px circular language toggle and its current AR/EN active-language label are unchanged. The existing footer normal-flow/flex layout foundation is also retained rather than replaced with fixed viewport calculations.

## 4. Verification performed in this delivery environment

| Check | Result | Scope / limitation |
|---|---|---|
| JSON parsing | Passed | `package.json` and `package-lock.json` parse successfully. |
| CSS parsing | Passed | Five active CSS files parsed; zero parser errors. |
| TypeScript syntax parsing | Passed | 128 `.ts` / `.tsx` files parsed with zero syntax diagnostics. This is syntax parsing, not a full TypeScript typecheck. |
| Legacy NexaCore palette scan | Passed | Checked the active style files for the retired blue accent values. |
| Chromium responsive CSS smoke test | Passed | CSS fixture tested at 360, 390, 768, 1024, 1366, and 1920 CSS px. No horizontal overflow was detected; footer remained in normal flow; language control remained 40×40px; reduced-motion CSS resolved to `auto`; representative NexaCore accent states matched the red palette. |
| `npm run typecheck` | Not run | Project dependencies are not installed in this environment. |
| `npm run lint` | Not run | ESLint dependency is not installed in this environment. |
| `npm test` | Not run | Vitest and project dependencies are not installed in this environment. |
| `npm run build` | Not run | Project dependencies are not installed. The available runtime is Node `22.16.0`, below the `.nvmrc` version `24.22.1` and below the declared Node `22.22.2+` / `24.15.0+` engine floors. |
| Playwright application E2E | Not run | The supplied frontend archive does not include a running Product Host or backend. The Chromium check above is an isolated CSS fixture, not a full React/API E2E run. |

Do not interpret the isolated browser smoke test as proof of backend integration, complete WCAG conformance, or a production build. Those checks require the supported Node runtime, installed dependencies, and a reachable Product Host with representative test data.

## 5. Official references used

- **MDN — `prefers-reduced-motion`:** the user preference communicates that non-essential motion should be reduced, removed, or replaced. The helper ensures JavaScript-triggered scroll animations respect the same preference as CSS.  
  https://developer.mozilla.org/en-US/docs/Web/CSS/Reference/At-rules/%40media/prefers-reduced-motion
- **MDN — HTML `<img>` `decoding`:** `async` is a hint that image decoding can occur after other page content is presented; the reference also notes that the visible benefit can be small for static images.  
  https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/img#decoding
- **W3C — WCAG 2.2, SC 2.5.8 Target Size (Minimum):** pointer targets are generally at least 24×24 CSS px unless an exception applies. The existing 40×40px language control remains above that baseline. This does not imply that every interactive target in the application has been audited.  
  https://www.w3.org/WAI/WCAG22/Understanding/target-size-minimum
- **W3C — WCAG 2.2, SC 1.4.3 Contrast (Minimum):** normal text generally requires at least 4.5:1 contrast and large text at least 3:1. This standard informed the accessibility review criteria; a complete contrast audit of every runtime state was not performed in this delivery.  
  https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum

## 6. Apply the replacement package

1. Replace the old `web` directory with the `web` directory from this archive. Keep the parent solution and backend directories untouched.
2. Open a terminal in the new `web` directory and select Node `24.22.1` (the project `.nvmrc` version).
3. Run:

   ```powershell
   npm ci
   npm run typecheck
   npm run lint
   npm test
   npm run build
   ```

4. Run `npm run e2e` only after the configured Product Host is running and reachable.

The old `dist` directory is intentionally omitted from the replacement archive because the source bundle identified it as a previous, unre-built output. Recreate it from the delivered source with `npm run build`; do not deploy the old `dist` files as if they contain these changes. `node_modules` is also intentionally omitted and is restored by `npm ci`.
