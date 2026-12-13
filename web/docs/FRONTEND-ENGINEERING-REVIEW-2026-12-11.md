# RetailFlow Frontend Engineering Review

**Date:** 11 December 2026  
**Review status:** **Partially Verified**  
**Task tier:** Tier 2 — frontend behavior, visual consistency, accessibility and responsive UI  
**Baseline:** the latest supplied `web(4).zip` source archive. The archive does not include `.git`, so branch name and commit SHA could not be independently established.

## 1. Mission and non-negotiable boundaries

The objective was to improve the existing RetailFlow frontend without replacing its established product experience or disturbing working behavior.

The following boundaries were preserved:

- React + TypeScript + Vite application and its existing folder/layer structure.
- Existing API client, endpoint paths, request/response DTOs and OpenAPI-derived contract assumptions.
- Authentication, cookie/session handling, CSRF behavior, store context, cart, checkout, order state and merchant workflows.
- Existing brand palettes and visual identities. The review improves contrast using the existing palette family; it does not introduce a new brand color system.
- Existing semantic elements and reusable `Button` API. Native buttons remain native where they are part of feature-specific controls.

No backend source, API contract, authentication/session implementation, cart/checkout business logic, route behavior, package manifest or lockfile was changed. Component-source edits are limited to header presentation and button text-color classes; they do not change their event handlers or business behavior.

## 2. Scope inspected

The project inventory in `UI-COMPONENT-INVENTORY.md` records:

| Area | Inventory |
|---|---:|
| Pages | 15 |
| Component/helper modules | 56 |
| Shared UI primitive modules | 16 |
| Unit/component test files | 31 |
| Playwright test files | 4 |
| CSS files | 8 |

A fresh TypeScript AST scan of non-test `.tsx` source files covered 77 files and found:

| JSX pattern | Count |
|---|---:|
| Shared `<Button>` openings | 244 |
| Native `<button>` openings | 83 |
| Native buttons with an explicit `type` attribute | 83 / 83 |

The counts are source-level inventory, not a runtime count of every button visible in every application state. Dynamic accessible names require runtime/browser inspection; this review does not claim that every route and every conditional state has received a full axe/browser audit.

## 3. Findings and changes

### 3.1 Weak or hard-to-read supporting text

**Finding:** A set of NexaCore text labels used very light grey on white or near-white surfaces. The most visible examples were category subtitles, new-arrival product names, mega-menu metadata, search placeholders, account/filter helper text and footer metadata. Some values were too faint to read comfortably, and some micro-labels were unnecessarily small.

**Change:** Updated those supporting text colors to a darker neutral already compatible with the NexaCore palette (`#536171`), improved the category subtitle and arrival-title sizes, and darkened the rating gold where necessary for contrast. Existing red/blue brand actions and the RetailFlow warm palette were retained.

**Impact:** Presentation-only. No product data, formatting logic, navigation, selection or filtering behavior was changed.

### 3.2 Keyboard focus visibility

**Finding:** The NexaCore sort select removed its native outline, and search/filter inputs did not provide a sufficiently visible focus treatment on their containing controls.

**Change:** Restored the standard focus-visible outline for sorting and added a visible focus-within border/ring to the search and filter-search wrappers. The language toggle also receives a clearly visible focus-visible outline.

**Impact:** Keyboard affordance only; input values and event handlers are unchanged.

### 3.3 Compact language toggle

The previously approved compact language control is applied consistently to the platform, merchant and storefront headers: a 40×40 circle showing only the active `AR` or `EN` code. Its existing `toggleLang` handler, accessible label, title and pressed state are retained. Each shell keeps its existing colors; no new palette was introduced.

### 3.4 Category navigation marquee

The NexaCore category rail uses two matching groups so the animation can loop without a visible reset seam. The duplicated group is `aria-hidden` and its links are removed from keyboard focus order. The rail pauses while the pointer or keyboard focus is inside it, resumes after leaving, and respects `prefers-reduced-motion`. Existing category URLs and manual previous/next controls are retained. Category links scale on hover/focus (desktop 1.10×; compact layouts 1.06×) with a restrained transition.

### 3.5 Button visibility and control consistency

A targeted source-level pass restored readable foreground colors to actions that had regressed to muted text: password visibility, clear-search, cart clear/remove, forgot-password and return-to-sign-in actions. Disabled states remain visually subdued by design. The shared `Button` API and feature-specific native controls were not mechanically converted or merged. All 83 native button elements in the scanned non-test TSX source have an explicit `type` attribute.

### 3.6 Layout and responsive behavior

The isolated CSS regression coverage retains checks for natural content height, footer separation and long Checkout content. It also checks the compact language control, focus visibility and readable NexaCore labels. The tests do not substitute for running the full application against its backend and seeded test data.

## 4. Verification evidence

| Check | Result | Evidence / limitation |
|---|---|---|
| TypeScript project build (`tsc -b`) | **PASS** | Completed with exit code 0. |
| ESLint | **PASS** | Completed over the frontend source with exit code 0. |
| CSS parsing | **PASS** | PostCSS parsed the five main style sheets without syntax errors. |
| Isolated Playwright responsive/CSS regression | **PASS — 5/5** | Executed in system Chromium; checks isolated layout fixtures for footer/content sizing, Checkout row sizing, AR/EN toggle, focus treatment and key label contrast/size. This is not the full live React application. |
| Vitest unit/component suite | **BLOCKED** | Test runner cannot start because the supplied `node_modules` does not contain the Linux Rolldown native binding. |
| Vite production build | **BLOCKED** | Build runner stops at the same missing Linux Rolldown native binding before application bundling. |
| Full browser E2E against Product Host | **NOT RUN** | A running backend and matching test data/environment are not available in this execution environment. |
| Full manual visual review of all 15 pages | **NOT COMPLETED** | The current environment did not provide a running application instance for an end-to-end visual pass. |

The provided runtime was Node `v22.16.0`, while the repository specifies Node `24.22.1` in `.nvmrc` and declares a minimum compatible Node 22 patch of `22.22.2`. The supplied `node_modules` also contains platform-specific packages that do not include the required Linux Rolldown binary. The package manifest and lockfile were intentionally not modified to work around this environment issue.

## 5. Changed files

- `src/components/shared/AppHeader.tsx` and `src/components/shared/AppHeader.test.tsx` — compact language control and marquee markup/regression coverage.
- `src/components/auth/Login.tsx`, `src/components/cart/CartItemRow.tsx`, `src/components/storefront/StoreDiscoveryBar.tsx`, `src/components/ui/password-input.tsx`, `src/pages/CartCheckoutPage.tsx`, `src/pages/GuestCartCheckoutPage.tsx`, and `src/pages/PlatformAdminPage.tsx` — restore visible foreground treatment for selected active actions.
- `src/styles/retailflow.css`, `src/styles/nexacore-refresh.css`, and `src/styles/nexacore-whiteangel-layout.css` — contrast, focus and interaction presentation.
- `e2e/layout-css-regression.spec.ts` — isolated CSS/responsive regression cases.
- `BUTTON-MIGRATION-REPORT.md`, `docs/FRONTEND-ENGINEERING-REVIEW-2026-12-11.md`, and `FRONTEND-PACKAGE-RESTORE.md` — review and handoff documentation.

No API client, authentication/session implementation, route contract, cart/checkout business rules or business-state source was changed. Component edits are limited to header presentation and button text-color classes; event handlers and business behavior remain as supplied.

## 6. Package and local verification instructions

The delivered archive excludes `node_modules` and `dist`:

- `node_modules` is platform-specific generated dependency output and should be recreated on the target machine.
- `dist` is generated build output and must be regenerated from the reviewed source; shipping the old `dist` would risk deploying stale files.
- `package.json` and `package-lock.json` are included unchanged.

On a machine with Node `24.22.1`, from the extracted `web` directory run:

```powershell
node --version
npm ci
npm run lint
npm run typecheck
npm test
npm run build
```

Then run the project's full Playwright suite with the expected Product Host and test data configured:

```powershell
npm run e2e
```

## 7. Remaining risks and closure

The agreed UI changes and targeted button/focus/contrast improvements are implemented, and the isolated regression checks are green. The task remains **Partially Verified**, not fully verified, until `npm ci`, the complete Vitest suite, production build and full Product Host Playwright suite pass on the supported Windows/Node environment. A full route-by-route visual and accessibility pass should also be completed against representative Platform Admin, Merchant, Customer and NexaCore storefront states before production release.

No unsupported success claim is made for blocked or unexecuted checks.
