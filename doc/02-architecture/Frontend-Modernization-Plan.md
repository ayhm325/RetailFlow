# RetailFlow Frontend Engineering Modernization

- **Status:** Active — initial code audit and first security hardening slice
- **Baseline:** `main` @ `b219b3da5294e64010a5dc8ea5e889f9aecef8aa`
- **Started:** 2026-12-18
- **Scope:** React / TypeScript application under `web/`, its component and styling system, client-side navigation, browser security, and frontend verification.
- **Current implementation branch:** `feature/frontend-url-boundary-hardening`

## 1. Mission and constraints

Modernize the existing frontend without changing its business behavior, API contracts, tenant authorization model, or established visual identity. Improve the smallest proven boundary first, then refactor by feature and stable component responsibility.

This is not a visual redesign. Existing Arabic RTL and English LTR behavior, merchant workflows, storefront presentation, responsive layouts, keyboard behavior, and reduced-motion support are compatibility requirements.

**Non-scope:** Broad Backend/domain redesign, new persistence entities, authentication/session redesign, new frontend frameworks, new runtime dependencies, and production deployment. A narrowly scoped additive `FeaturedProductImageUrl` projection on the public category read model is included in this work package only because it removes per-category product-list requests; it does not change authorization or mutation contracts.

## 2. Verified baseline

The repository tree at the baseline commit contains:

- 267 tracked source files under `web/src/`, including 60 `.test.ts/.test.tsx` files.
- A feature-oriented structure under `web/src/features/`, plus shared `api/`, `app/`, `components/`, `lib/`, `state/`, and `styles/` boundaries.
- React 19, TypeScript 5.9, Vite 8, and Tailwind CSS 4.
- Route-level lazy loading and a Suspense boundary in `web/src/app/App.tsx`.
- A central API transport in `web/src/api/client.ts` using `credentials: 'same-origin'`, `X-CSRF: 1` on unsafe methods, and normalized ProblemDetails.
- An established server-side session-cookie model. No bearer/session secret is stored in browser localStorage by the reviewed session flow.
- Frontend Quality Gates and three Playwright/Axe-Core shards passed on `main` in CI run `50124161484` (2026-12-17). Security analysis jobs passed in run `50124161663`.

The passing baseline is commit-specific. It does not prove production Core Web Vitals, manual screen-reader conformance, or production readiness.

## 3. Initial audit findings

| Area | Evidence from source | Assessment |
|---|---|---|
| API destination validation | `client.ts` previously checked raw `startsWith('/api/')`; browser URL parsing normalizes dot segments and special-scheme backslashes before a request is sent. | Security hardening in the first implementation slice. |
| SPA navigation validation | `navigation.ts` previously accepted any string beginning with `/` except protocol-relative `//`; URL parsing can normalize backslash-prefixed authority references. | Share the normalized same-origin guard with API transport. |
| Repeated public catalog reads | `AppHeader`, `StorefrontPage`, and `StoreFooter` each call `storePublicApi.getCategories(slug)` independently; the footer is mounted beside the page and header on public store routes. | Confirmed duplicate call sites by source inspection. Actual browser request count/latency must be captured before changing loading or cache behavior. |
| Large modules | Initial candidates by tracked size include `StoreCommercePages.tsx` (76.8 KB), `MerchantProductsSection.tsx` (62.3 KB), `MerchantOrdersSection.tsx` (62.3 KB), `MagicBento.tsx` (61.0 KB), and `AppHeader.tsx` (53.9 KB). | Size is a review signal, not proof of poor design. Split only on stable state/prop boundaries with behavior tests. |
| CSS cascade | `styles/index.css` imports the established token/component/legacy/theme layers in a defined order. | Preserve import order and visual tokens; broad CSS reordering is prohibited without screenshot-backed regression evidence. |
| Tenant cache strategy | `ADR-FE-004` remains proposed; the current app uses store-scoped keys and request cancellation in several features. | Do not add a global query/cache library or private cache policy without owner approval. |

## 4. Work packages

### WP-FE-MOD-01 — Browser URL and transport boundary

- Parse URL references using the WHATWG URL algorithm before allowing use by `fetch` or SPA navigation.
- For the authenticated API wrapper, require both same-origin resolution and a canonical pathname still within `/api/`.
- Keep absolute external resources out of the authenticated transport.
- Preserve the current same-origin cookie and CSRF contract.
- Verify dot-segment, encoded dot-segment, backslash, absolute URL, and protocol-relative negative cases.

**First slice:** implemented on `feature/frontend-url-boundary-hardening`; PR CI verification is pending.

### WP-FE-MOD-02 — Request lifecycle and duplicate reads

**Implemented on `feature/nexacore-storefront-polish` (CI verification required for the current head):** `getCategories`, `getBrands`, and `getProducts` use a shared typed in-flight request coalescer. Product requests are keyed by normalized store slug plus the complete serialized request path/query, so identical in-flight reads share one transport while different stores or filters remain isolated. Each subscriber retains an independent `AbortSignal`; when the final subscriber leaves, transport cancellation is deferred by one microtask so React `StrictMode` cleanup/setup replay can rejoin the request. Fulfilled responses are not retained. `StorefrontPage.test.tsx` verifies that NexaCore category images come from category response metadata rather than one product-list request per category, and that a store DTO refresh does not reload offers/brands when the derived tenant kind is unchanged. `store-public.api.test.ts` covers Product request coalescing, independent cancellation, StrictMode re-subscription, query separation, and fresh reads after settlement. The public categories response now includes a deterministic representative product image, selected in one bounded SQL query for each populated category; root departments use the best visible descendant candidate.

- Record baseline network requests on representative storefront routes (initial load, category, product, cart, checkout, customer account).
- Quantify repeated category/brand requests and identify component ownership before centralizing any request.
- Preserve per-store scoping, `AbortSignal` cleanup, stale-response rejection, and loading/error states.
- Do not implement persistent cache behavior covered by proposed `ADR-FE-004` without owner approval.

### WP-FE-MOD-03 — Component and module boundaries

**First slice implemented (PR CI pending):** moved the 26.6 KB `ProductArchive` component and its private filter/presentation helpers from `StoreCommercePages.tsx` into `ProductArchive.tsx`, then changed the parent route switch to load it through `React.lazy`. The storefront page router now keeps the product-archive implementation out of non-archive routes. A focused `StoreCommercePages.test.tsx` regression test exercises the lazy-loaded shop route and empty-catalog state. This is a module/chunk boundary change only; route props, API calls, filters, and rendered markup were moved without intended behavior changes. The new chunks and E2E routes still require PR CI verification.

- Inventory exports, consumers, hooks, styles, and tests for each large module.
- Extract cohesive view-only components and feature-owned hooks; keep form state, concurrency, optimistic updates, and dialog lifecycles with their current owner until a tested boundary is clear.
- Preserve existing public component APIs where feasible; avoid rename-only churn.
- Keep feature import direction and avoid circular dependencies.

### WP-FE-MOD-04 — Rendering and asset performance

**First slice implemented (PR CI pending):** `App.tsx` now lazy-loads the decorative `StorefrontAtmosphere` only on public store-customer routes, and `AppHeader` lazy-loads its merchant-only `Silk` WebGL backdrop. Both use `Suspense fallback={null}` so their absence while downloading does not block primary navigation or page content. An `OptionalVisualEffectBoundary` catches failed lazy imports/rendering and removes only the optional effect. The first build identified an ineffective dynamic import because the storefront barrel still re-exported `StorefrontAtmosphere`; that eager barrel export was removed so the direct lazy import can become a real chunk boundary. Existing effect parameters, reduced-motion behavior, and CSS fallback remain unchanged. The boundary has a regression test. A second slice is implemented on `feature/performance-merchant-visual-effects`: `MerchantDashboardPage.tsx` and `MerchantOverviewSection.tsx` lazy-load optional `Dither`/`Silk` WebGL backdrops only after the browser reaches an idle callback (with a short post-paint timer fallback on browsers without `requestIdleCallback`). Each effect stays behind `Suspense fallback={null}` and `OptionalVisualEffectBoundary`; the existing CSS gradients remain visible during the defer window and if a chunk fails. The new `useDeferredVisualEffects` hook has fake-timer regression tests for activation and cancellation. Production build evidence on the lazy-only slice reduced `MerchantDashboardPage` from 85.04 KB / 25.64 KB gzip to 68.97 KB / 19.73 KB gzip; the full entry chunk remained effectively unchanged (376.09 KB to 376.07 KB). The idle-deferral follow-up requires a fresh CI run and browser waterfall verification before claiming reduced interaction latency or total transferred bytes.

- Capture production-build chunk sizes and route loading waterfall before changing code splitting.
- Profile slow interactions and expensive renders before applying memoization.
- Review decorative Canvas/WebGL work for device pixel ratio, visibility pause, cleanup, and reduced-motion behavior.
- Use the built-in Vite splitting/preload behavior before introducing custom chunk rules.

### WP-FE-MOD-05 — Accessibility and visual regression

- Keep Arabic RTL and English LTR paths, keyboard operation, focus return, semantic markup, and responsive layouts.
- Continue the existing Playwright/Axe-Core coverage and add focused tests for changed components.
- Keep manual NVDA/VoiceOver verification explicitly open until performed.
- Do not change the established design tokens or CSS cascade without before/after screenshots at representative desktop, tablet, and mobile viewports.

### WP-FE-MOD-06 — Type safety and maintainability

- Review the recorded `noUncheckedIndexedAccess` backlog separately; do not enable it globally while known errors remain.
- Remove duplicated helpers only after proving identical behavior and consumers.
- Avoid adding libraries or broad abstractions for single-use cases.

## 5. Engineering gates

Every implementation slice must:

1. Add a regression test that fails on the old behavior where practical.
2. Pass `npm run typecheck`, `npm run lint`, `npm test`, and `npm run build`.
3. Pass affected Playwright flows and the configured Axe-Core gates when browser behavior or shared UI changes.
4. Preserve request cancellation and tenant context when changing asynchronous data loading.
5. Provide before/after bundle, request-count, or profile evidence for performance claims.
6. Report checks not run and their blockers; never label them passed.

Core Web Vitals are evaluated at the 75th percentile of field data: LCP at or below 2.5 seconds, INP at or below 200 milliseconds, and CLS at or below 0.1. RetailFlow has no verified production RUM dataset in this baseline, so no field-performance pass is claimed and no new numeric application budget is invented here.

## 6. Protected concurrent work

- PR `#58` is an open draft that changes `MerchantDashboardPage.tsx` and its test for section-level chunk loading. Those files are excluded from this branch to avoid conflicting edits.
- This work is based on the audited `main` commit above. It does not reset, amend, or overwrite any local working tree or another contributor's branch.
- No changes are made to `main`; no merge or deployment is performed by this work package.

## 7. Official references

- [OWASP Cross-Site Request Forgery Prevention Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/Cross-Site_Request_Forgery_Prevention_Cheat_Sheet.html) — client-side CSRF and strict request-destination validation.
- [WHATWG URL Standard](https://url.spec.whatwg.org/) — browser URL parsing, origin computation, dot-segment canonicalization, and backslash handling.
- [React `useEffect`](https://react.dev/reference/react/useEffect) — effect setup/cleanup and external-system lifecycle.
- [React `useMemo`](https://react.dev/reference/react/useMemo) — memoization is a performance optimization, not a correctness mechanism.
- [React `lazy`](https://react.dev/reference/react/lazy) and [Vite build optimizations](https://vite.dev/guide/features.html) — route/component code splitting and async chunk loading.
- [web.dev Web Vitals](https://web.dev/articles/vitals) — LCP, INP, CLS and field measurement.
- [W3C WCAG 2.2](https://www.w3.org/TR/WCAG22/) — normative accessibility criteria.

