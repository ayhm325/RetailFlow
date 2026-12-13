# RetailFlow — Comprehensive Frontend Engineering Audit & Hardening

**Baseline:** `retailflow-frontend-white-header-2026-12-12.zip`  
**Scope:** `web/` only  
**Status:** Source audit and targeted hardening completed; full project verification remains environment-blocked.

## 1. Non-negotiable boundaries

This work preserves the existing React + TypeScript + Vite application, route model, API endpoints and DTO contracts, authentication/session behavior, CSRF integration, tenant/store context, cart/checkout workflows, order state transitions, and merchant/platform workflows. No backend source, API contract, package manifest, package lock, or dependency version was changed.

The existing visual identity is retained: white application canvas, warm neutral surfaces, oxblood primary action, NexaCore storefront styling, Arabic/English support, RTL/LTR behavior, and the approved compact language control.

## 2. Audit inventory and observed complexity

The supplied UI inventory lists 15 pages, 56 component/helper modules, 16 UI primitive modules, 33 test files, 4 Playwright specs, and 10 CSS files (8 under `src/styles`, plus 2 component stylesheets). The latest source archive additionally contains the current white-shell stylesheet and the previously added merchant-header regression coverage.

A fresh filesystem scan found:

- `src/styles/retailflow.css`: approximately 189 KB / 5,439 lines.
- `src/styles/nexacore-whiteangel-layout.css`: approximately 46 KB / 1,271 lines.
- `src/styles/nexacore-refresh.css`: approximately 35 KB / 605 lines.
- `src/styles/nexacore-commerce-polish.css`: approximately 21 KB / 747 lines.
- `src/pages/PlatformAdminPage.tsx`: 1,690 lines.
- `src/components/merchant/MerchantProductsSection.tsx`: 1,461 lines.
- `src/components/merchant/MerchantOrdersSection.tsx`: 1,344 lines.
- `src/components/shared/AppHeader.tsx`: 891 lines.

An approximate selector-string scan across the eight stylesheets found 1,276 distinct selector strings, with 300 repeated in at least two stylesheets, 85 repeated across at least three stylesheets, and 15 repeated across four stylesheets. These are static selector-string counts, not proof that every repetition is a harmful conflict; some are deliberate cascade overrides. They do establish that the cascade needs an explicit ownership strategy and browser regression coverage before deletion or consolidation.

## 3. Findings

### P1 — CSS cascade ownership is unclear

The global stylesheet is large and several NexaCore stylesheets restyle the same header, product-card, category, hero, and footer selectors. This increases regression risk and makes future visual tuning harder. Do not delete duplicate selector blocks mechanically: later files intentionally override earlier component rules. Recommended next step is a component-by-component migration to CSS layers or scoped component styles, backed by screenshots and route-level visual tests.

### P1 — Large feature components have multiple responsibilities

The Platform Admin page, Merchant Products, Merchant Orders, and AppHeader are very large modules. They combine data orchestration, state, interaction, and rendering in single files. Split by feature responsibility (data hooks, dialogs/forms, list/table views, and small presentational sections) while preserving props and event contracts. This audit does not perform a blind split because these files contain critical workflows and no live Product Host was available for end-to-end regression verification.

### P1 — Browser storage is an untrusted boundary

Guest cart, saved products, compared products, recent products, and image cache each had repeated JSON parsing and storage exception handling. Browser storage can be malformed, manually edited, stale across versions, or unavailable. A shared best-effort storage boundary was added and adopted by these state modules. Guest-cart normalization now rejects blank product identifiers/names, negative or non-finite prices, non-integer quantities, quantities outside 1–99, and malformed currency codes; totals continue to be derived from normalized line items rather than trusting a persisted subtotal.

This does not make Local Storage confidential. No authentication token, cookie, session credential, or other secret should be moved there. Server authorization remains authoritative for price, stock, ownership, and checkout decisions.

### P2 — Repeated storage behavior has been centralized

Added `src/state/browser-storage.ts` with `readStoredJson` and `writeStoredJson`. Saved-products, comparison, recent-product and guest-cart modules now use the same safe JSON boundary. Added unit coverage for malformed JSON, missing keys, unavailable storage, successful writes, and hostile guest-cart records.

### P2 — Rendering performance should be measured before memoization

The application already lazy-loads most route-level pages with `React.lazy`. Avoid blanket `memo`, `useMemo`, or `useCallback` additions. Use React Profiler/DevTools to locate expensive renders and keep render functions pure. The largest likely bundles are feature pages and rich visual effects; inspect production chunk reports before deciding whether to split the header, WebGL effects, and platform/merchant modules further.

### P2 — External media and contact data need a consistent trust policy

The source contains many direct image `src` values from catalog/store DTOs and `tel:`/`mailto:` links from store contact data. React escapes text, but URLs still need scheme and destination policy. Apply one reusable URL policy to all untrusted media/link sources, allow only expected `https:` (and explicitly required same-origin relative URLs), and avoid unsafe HTML injection. Validate this against actual backend URL contracts before rollout; this audit did not rewrite every media surface because a broad URL transformation could break legitimate CDN or relative media URLs.

### P2 — Security headers are partly host-owned

The Vite dev/preview server has a recovery-route `Referrer-Policy` plugin. Production CSP, HSTS, Permissions-Policy, frame protections, cookie flags, and CSRF enforcement are host/backend deployment responsibilities and must be verified in the ASP.NET Core host and reverse proxy. Do not assume Vite preview behavior proves production headers.

## 4. Changes made in this pass

- Added a shared, exception-safe browser JSON storage boundary.
- Replaced repeated storage parsing/writing in guest cart, saved products, image cache, recent products, and compare products.
- Hardened guest-cart hydration against malformed persisted records and invalid numeric/currency values.
- Added tests for safe storage behavior and invalid persisted cart entries.
- Kept all API, DTO, route, authentication, session, CSRF, tenant, checkout, and business-state contracts unchanged.
- Did not add dependencies or change `package.json` / `package-lock.json`.

## 5. Security review checklist

| Area | Static review result | Required follow-up |
|---|---|---|
| API origin/path | API client constrains paths to `/api/` and uses same-origin credentials | Verify production host routing and cookie flags |
| CSRF | Client attaches `X-CSRF` to unsafe methods | Verify server validates token/header on every unsafe endpoint |
| Session secrets | No session token persistence found in Local Storage scan | Keep session in secure HttpOnly cookies; confirm host config |
| Local Storage | Store-scoped catalog/cart preferences only; now parsed defensively | Never treat client cart price/stock as authoritative |
| DOM XSS | No `dangerouslySetInnerHTML`, `innerHTML`, `eval`, or `new Function` found in application source scan | Re-scan future rich text/description rendering and sanitize if HTML is ever supported |
| External URLs | Dynamic image and contact URLs exist | Centralize allow-list validation after confirming accepted URL formats |
| Recovery URLs | Sensitive recovery query/hash values are removed by page flow and Vite referrer policy exists | Verify production `Referrer-Policy: no-referrer` on recovery endpoints |
| Dependencies | Manifest and lockfile preserved | Run `npm audit`/approved SCA and review advisories on supported Node runtime |

## 6. UX and visual direction informed by expert research

The design direction should borrow patterns, not copy another store's assets or proprietary layout. Use research-backed patterns:

- Product lists: meaningful filters, combinable filters, visible applied-filter summary, essential sorting, useful thumbnails, and stable card information hierarchy. Baymard's 2025 benchmark describes common failures in these areas and provides annotated examples from leading retailers.
- Product details: clear product identity, recognizable images, price, availability, options, concise specifications, and a highly visible add-to-cart action with immediate feedback. Nielsen Norman Group identifies these as baseline product-page responsibilities.
- Navigation: keep category taxonomies understandable and avoid overwhelming mega menus; use product imagery and category landing pages to support discovery.
- Mobile: treat filter discovery, card density, tap targets, and persistent purchase actions as first-class design constraints, not a compressed desktop layout.

The current API and DTO contracts determine which features can be surfaced. Do not fabricate reviews, ratings, inventory, delivery estimates, comparison specs, or price history when the backend does not provide them.

## 7. Verification and environment constraints

- Source archive integrity: checked by extraction and file inventory.
- TypeScript/TSX syntax parsing: 126 files parsed with zero syntax diagnostics using the installed TypeScript transpile API; this is syntax validation, not semantic typechecking.
- Node runtime available: `v22.16.0`.
- Required runtime: `.nvmrc` specifies `24.22.1`; package engines require `^22.22.2 || ^24.15.0 || >=26.0.0`.
- `npm ci --ignore-scripts --no-audit --no-fund` was attempted but exceeded the execution time limit; dependencies are not available for a valid project build/test run.
- Therefore `npm run typecheck`, `npm run lint`, `npm test`, `npm run build`, Playwright E2E, and production dependency audit are not claimed as passed.
- No backend/Product Host or seeded test environment was available, so authenticated merchant, admin, customer, cart, and checkout workflows were not exercised live.

## 8. Local verification sequence

Run on the supported Node version from `web/`:

```powershell
node --version
npm ci
npm run typecheck
npm run lint
npm test
npm run build
npm run e2e
npm audit --omit=dev
```

Run the E2E suite only after configuring the real Product Host, CSRF/session settings, and seeded test accounts. Review all findings before release; do not suppress dependency audit output without triage.

## 9. Recommended next engineering sequence

1. Establish a green baseline on Node 24.22.1 and capture production bundle/chunk sizes.
2. Add route-level Playwright visual snapshots for storefront, product details, cart, checkout, customer orders, merchant sections, and platform admin in Arabic/English and desktop/mobile.
3. Refactor CSS by ownership: tokens → base/reset → shared primitives → feature styles → NexaCore brand layer; migrate one component group at a time and remove only proven-dead overrides.
4. Decompose `AppHeader`, `PlatformAdminPage`, `MerchantProductsSection`, and `MerchantOrdersSection` into hooks and focused subcomponents with unchanged public contracts.
5. Apply centralized URL/media validation after confirming server URL formats; add security tests for unsafe schemes.
6. Profile actual route transitions and catalog rendering; use measured evidence for memoization, virtualization, and additional lazy boundaries.
7. Run full security headers, CSP, cookie, CSRF, dependency, and authorization review with the backend/host team.

---

## References

- React — Components and Hooks must be pure: https://react.dev/reference/rules/components-and-hooks-must-be-pure
- React — `memo` and measured performance guidance: https://react.dev/reference/react/memo
- OWASP — DOM based XSS Prevention Cheat Sheet: https://cheatsheetseries.owasp.org/cheatsheets/DOM_based_XSS_Prevention_Cheat_Sheet.html
- OWASP — HTML5 Security Cheat Sheet: https://cheatsheetseries.owasp.org/cheatsheets/HTML5_Security_Cheat_Sheet.html
- W3C — Web Content Accessibility Guidelines (WCAG) 2.2: https://www.w3.org/TR/wcag/
- Baymard — Product List & Filtering UX Research: https://baymard.com/research/ecommerce-product-lists
- Baymard — Product List UX Best Practices 2025: https://baymard.com/research-articles/current-state-product-list-and-filtering
- Baymard — Homepage & Category Navigation UX Research: https://baymard.com/research/homepage-and-category-usability
- Baymard — Product Page UX Research: https://baymard.com/research/product-page
- Nielsen Norman Group — UX Guidelines for Ecommerce Product Pages: https://www.nngroup.com/articles/ecommerce-product-pages/
