# Frontend Engineering Repair Report

**Project:** RetailFlow / NexaCore  
**Review reference:** `1b8d2cfb58ab587d5a730ddc7096829d86782340`  
**CI run inspected:** [GitHub Actions run #221](https://github.com/ayhm325/RetailFlow/actions/runs/48527533016)  
**Assessment date:** 2026-12-10  
**Scope:** Frontend audit and safe repair; preserve the existing visual identity and backend contracts.

---

## 1. Project Overview

The supplied archive contains the RetailFlow solution and its React storefront/admin frontend under `web/`. The frontend uses React, TypeScript, Vite, Tailwind CSS, Vitest, Testing Library, and Playwright. The backend is an ASP.NET Core / .NET 10 solution.

The archive contained 706 files before this repair. The frontend source contains 134 files under `web/src/` at the time of the static inventory. The package scripts include `typecheck`, `lint`, `test`, and a TypeScript-backed production build. The GitHub workflow uses Node.js 24, while `web/.nvmrc` selects Node `24.22.1`.

The ZIP does not contain `.git` metadata. The supplied SHA was therefore used to locate the corresponding GitHub Actions run and inspect its workflow/job logs; it cannot be used to prove that every file in the uploaded ZIP is an exact checkout of that commit.

## 2. Audit Findings

### High priority — confirmed CI blocker

- The frontend CI job installed dependencies successfully and passed TypeScript typechecking, then failed at ESLint with **8 errors and 1 warning**. As a result, the Vitest and production-build steps were skipped in that run.
- The eight lint errors were caused by synchronous state updates inside React effects and an impure `Date.now()` call during render. The warning was an incomplete effect dependency in the product details page.
- The frontend failure-artifact step had a separate workflow configuration error: the upload action was missing its required `path` input.

### Moderate — confirmed backend pipeline/security finding, outside frontend scope

- The separate backend job built the Product Host successfully, but the NuGet vulnerability gate failed on `GHSA-47j5-f64q-w7xc` (Moderate / CVE-2026-136581).
- The CI log reported `Microsoft.AspNetCore.Identity.EntityFrameworkCore` `10.0.15` in the API, Infrastructure, and API Integration Tests dependency graphs, and `Microsoft.Extensions.Identity.Core` `10.0.15` in the API Integration Tests graph.
- The GitHub advisory lists .NET 10 package versions below `10.0.16` as affected and `10.0.16` as patched. This backend finding was intentionally not modified in this frontend-only repair. See the [GitHub Security Advisory](https://github.com/advisories/GHSA-47j5-f64q-w7xc).

### Medium — latent frontend correctness / maintainability risks addressed

- A malformed percent-encoded route segment could throw during `decodeURIComponent`; the route parser now returns the existing Not Found route for malformed segments.
- Footer category state could outlive a store transition because the component instance was retained; the footer is now keyed by the active store slug.
- Compare-list and guest-cart hooks performed state synchronization directly inside effects, triggering the Hooks lint rule and an avoidable extra render. Their current tenant state is derived from a tenant-keyed snapshot; updates still arrive through the existing storage/custom-event subscriptions.
- The Vite configuration eagerly loaded a machine-specific Windows HTTPS certificate on config import. Certificate loading is now deferred to the actual local development-server case, not Vitest, production build, or preview.

### Low — code smells retained deliberately

- Several CSS files contain long runs of accumulated rules/overrides. They were not mass-rewritten because the requested priority was to preserve the existing design and visual behavior.
- Some UI components are unusually large, including merchant product/order sections and the shared header. No speculative component split or duplicate-component merge was performed without executable regression and visual tests.

No confirmed Critical frontend vulnerability or destructive data-flow defect was established by this review.

## 3. Critical & High Priority Issues

| Priority | Issue | Evidence / outcome |
|---|---|---|
| High | Frontend lint gate blocked CI | 8 React Hooks/purity errors and 1 exhaustive-deps warning in run #221. The reported source locations were repaired in this archive; a new CI execution is still required to verify them. |
| Moderate | Backend NuGet security gate failed | The pipeline reported the four package occurrences described above. Backend package files were not changed. |
| Medium | CI diagnostic upload step was itself misconfigured | Added `path: test-results/**` to the frontend failure upload step. The workflow has not yet been rerun. |

## 4. Duplicated Components and Cleanup

A source-level review was performed for repeated component responsibilities and large UI files. The review did not find a safe, low-risk opportunity to merge components purely because they had similar names. Existing storefront, merchant, and shared components often have different state, permissions, and API behavior.

No component or asset was deleted. Large files were retained rather than mechanically split, as that would create broad JSX/CSS churn without running the frontend test suite or visual checks.

## 5. React & TypeScript Fixes

The eight ESLint errors and one warning from the inspected CI run were addressed as follows:

| File | Root cause | Repair |
|---|---|---|
| `web/src/components/merchant/MerchantBrandsSection.tsx` | `setLoading(true)` called synchronously in an effect | Loading is derived from whether the current tenant/reload key has completed; the effect records completion only after the async request settles. |
| `web/src/components/shared/AppHeader.tsx` | Effect cleared featured product state synchronously | Featured product state is keyed by store/category; stale results are hidden by derivation, and request cancellation remains in place. |
| `web/src/components/storefront/StoreProductCard.tsx` | `Date.now()` executed during render | Uses a stable module-load reference time for the existing 30-day badge calculation. |
| `web/src/pages/ProductDetailsPage.tsx` | Effect dependency referenced the containing `recentProducts` object | Destructures and depends on the stable `addRecentProduct` callback. Brand products are derived as empty when the current product has no brand; the synchronous state clear was removed. |
| `web/src/pages/StoreCommercePages.tsx` | Product archive effect synchronously set loading; compare effect synchronously cleared details | Loading is derived from a query/tenant key; comparison details are keyed by tenant and compared product IDs. Empty comparison state derives an empty details object without a synchronous effect update. |
| `web/src/state/compare-products.tsx` | Effect synchronously copied localStorage into React state | Uses a tenant-keyed state snapshot and derives the active tenant's stored list; event subscriptions continue to refresh external changes. |
| `web/src/state/guest-cart.tsx` | Effect synchronously copied localStorage into React state | Uses a tenant/currency-keyed state snapshot and derives the active tenant's cart; event subscriptions continue to refresh external changes. |

Additional repairs:

- `web/src/app/router.tsx` now safely decodes route segments and maps invalid percent-encoding to Not Found.
- `web/src/app/App.test.tsx` adds malformed slug/product route cases.
- New `web/src/state/compare-products.test.tsx` and `web/src/state/guest-cart.test.tsx` cover switching between tenant scopes and restoring each store's own saved state.
- `web/src/app/App.tsx` remounts `StoreFooter` when `activeSlug` changes. Existing `user={session.user}` props for the header and page components were preserved; only the unused `StoreFooter` user prop was removed.
- `get-nonce` was added as a direct dependency in `web/package.json`, because frontend source imports it directly and the package had previously only been present transitively in the lockfile. The existing resolved package version was retained.

No `any`-based workaround, lint suppression, TypeScript rule relaxation, or `|| true` CI bypass was introduced.

## 6. CSS & Layout Fixes

No CSS, visual token, font, image, icon, color, or layout file was changed. This was intentional: the supplied requirement explicitly prioritizes preserving the current NexaCore/RetailFlow design over redesign.

The tenant footer fix is behavioral and does not alter its markup or styling. Visual issues such as responsive overflow, stacking contexts, sticky elements, and mobile menu interactions could not be certified without a browser-based pass.

## 7. Performance Improvements

- Removed synchronous effect-driven state resets from the reported lint sites, avoiding the extra render those effects could trigger.
- Preserved existing `AbortController` cancellation around async category/product requests.
- Kept the existing product-card badge logic but made its time reference stable across React renders.
- No new runtime library was added. `get-nonce` was promoted from transitive to direct dependency only.
- No broad memoization was added without profiling evidence.

Bundle-size and runtime performance measurements were not run because dependencies could not be installed in this environment.

## 8. Accessibility Improvements

No broad ARIA or semantic markup edits were made, as the current task was a conservative code/CI repair and the visual/browser environment was unavailable. The existing skip link, route behavior, and component markup were preserved.

Manual keyboard navigation, focus visibility, screen-reader behavior, contrast, responsive viewport checks, and Axe/Playwright scans were **not executed** in this repair environment. The CI configuration currently makes browser E2E conditional on `vars.PLAYWRIGHT_E2E_ENABLED == 'true'`; the inspected run skipped that job.

## 9. CI Failure Root Cause

The supplied SHA was used to locate [GitHub Actions run #221](https://github.com/ayhm325/RetailFlow/actions/runs/48527533016).

### Frontend Quality Gates job

1. `npm ci`: **passed**.
2. `npm run typecheck`: **passed**.
3. `npm run lint`: **failed** with the 8 errors and 1 warning detailed in Section 5.
4. Vitest: **skipped** because the lint step failed.
5. Production build: **skipped** because the lint step failed.
6. Failure artifact upload: also errored because its `path` input was absent. The workflow now includes `path: test-results/**`.

The actual frontend CI root cause was the current React Hooks ESLint rules rejecting the listed effect updates and render-time impure call. The earlier Vite certificate coupling was a separate portability issue, not the cause recorded in run #221.

### Backend Build, SQL Integration & Playwright E2E job

- Product Host Release build: **passed**, with one `xUnit2031` analyzer warning and zero build errors.
- NuGet vulnerability scan: **failed** on `GHSA-47j5-f64q-w7xc` for `10.0.15` dependencies.
- Remaining migration/integration/Playwright test steps were skipped because the security scan failed first.

The GitHub advisory states the patched .NET 10 package version is `10.0.16`. Updating the backend dependencies and validating their lockfiles/build/tests remains a separate backend change; it was not included here.

## 10. Files Changed

The following 19 files were modified or added:

1. `.github/workflows/ci.yml`
2. `doc/09-traceability/Feature-Code-Test-Matrix.md`
3. `web/package.json`
4. `web/package-lock.json`
5. `web/src/app/App.test.tsx`
6. `web/src/app/App.tsx`
7. `web/src/app/router.tsx`
8. `web/src/components/merchant/MerchantBrandsSection.tsx`
9. `web/src/components/shared/AppHeader.tsx`
10. `web/src/components/shared/StoreFooter.tsx`
11. `web/src/components/storefront/StoreProductCard.tsx`
12. `web/src/pages/ProductDetailsPage.tsx`
13. `web/src/pages/StoreCommercePages.tsx`
14. `web/src/state/compare-products.tsx`
15. `web/src/state/guest-cart.tsx`
16. `web/src/state/compare-products.test.tsx` — added
17. `web/src/state/guest-cart.test.tsx` — added
18. `web/vite.config.ts`
19. `web/vite.config.test.ts`

`FRONTEND-ENGINEERING-REPAIR-REPORT.md` is the additional report deliverable.

## 11. Files Removed

**None.** No source files, pages, components, assets, configuration files, or dependencies were removed.

## 12. Tests Executed

### Remote evidence from the original CI run

- `npm ci` — passed.
- TypeScript typecheck — passed.
- ESLint — failed before repair with 8 errors and 1 warning.
- Vitest — skipped.
- Production build — skipped.
- Frontend Playwright/Axe job — skipped by workflow condition.
- Product Host Release build — passed with one analyzer warning.
- NuGet vulnerability scan — failed.

### Local static validation during this repair

- TypeScript/TSX local import-reference scan: **0 missing local imports found**.
- TypeScript transpilation/syntax diagnostics for 15 modified `.ts` / `.tsx` files: **0 syntax diagnostics**. This checks parsing/transpilation only; it is not a substitute for project typechecking.
- `package.json` and `package-lock.json` JSON parsed successfully; root dependencies and devDependencies match.
- CI workflow YAML parsed successfully; the frontend failure-artifact step contains `path: test-results/**`.
- Source ZIP comparison: 706 original files; 2 new hook regression-test files were added; no original file was missing.
- No `node_modules`, `bin`, `obj`, or `.git` directories were included in the deliverable archive.

### Local validation that could not be completed

- `npm ci --no-audit --no-fund` could not complete because the environment could not resolve `registry.npmjs.org` (`EAI_AGAIN`). A subsequent `npm ping` reproduced the DNS failure.
- The available local Node version is `22.16.0`, which does not meet the repository's declared Node engine range (`^22.22.2 || ^24.15.0 || >=26.0.0`). The repository's `.nvmrc` selects `24.22.1`; CI uses Node 24.
- Because a complete dependency install was unavailable, local ESLint, Vitest, and production-build execution could not be performed. A local typecheck attempt against the incomplete dependency directory produced missing type-package errors and is not treated as a valid source-code typecheck result.
- `.NET` CLI was not installed in the repair environment, so no local backend build or database test was run.
- No browser was available for visual, responsive, keyboard, or Axe validation.

## 13. Tests Passed

| Check | Result |
|---|---|
| GitHub run #221 dependency installation | Passed (before repair) |
| GitHub run #221 TypeScript typecheck | Passed (before repair) |
| Local source import scan | Passed — 0 unresolved local imports found |
| `package.json` / lockfile JSON and dependency parity | Passed |
| CI workflow YAML parse and artifact `path` check | Passed |

The new and modified Vitest cases have **not** been executed. No claim is made that post-repair CI is green.

## 14. Tests Failed / Blocked

- Baseline GitHub ESLint: 8 errors, 1 warning (the source sites were repaired in this archive; post-repair execution pending).
- Baseline GitHub backend vulnerability gate: failed on `GHSA-47j5-f64q-w7xc`.
- Baseline GitHub frontend artifact-upload step: failed because `path` was missing (workflow repaired in this archive; rerun pending).
- Local npm installation: blocked by DNS/network resolution to npm registry.
- Local frontend tests/build/lint: not run because dependencies could not be installed.
- Local .NET tests/build: not run because the .NET CLI was unavailable.

## 15. Known Remaining Issues

1. The GitHub Actions workflow has not been rerun against these edits. Therefore, the ESLint repairs and the artifact-upload correction are not yet confirmed by a green CI run.
2. The backend NuGet vulnerability gate remains unresolved in the supplied source tree. The affected package references are outside this frontend repair; the advisory identifies `10.0.16` as the fixed .NET 10 version.
3. Visual/responsive/accessibility verification remains outstanding because no browser test session was available.
4. CSS override accumulation and oversized merchant/header components remain maintainability concerns, not verified runtime bugs.
5. The archive has no `.git` metadata; the CI workflow run was matched by the supplied SHA, but the ZIP cannot independently attest that every included source file is byte-for-byte from that commit.

## 16. Recommendations for Future Work

1. Run the frontend gates with Node `24.22.1`: `npm ci`, `npm run typecheck`, `npm run lint`, `npm test`, and `npm run build`.
2. Rerun GitHub Actions for the repaired branch/commit and verify that the frontend test-results upload step no longer emits an input error.
3. Handle the .NET security advisory in a dedicated backend change: align direct/transitive Identity package references and any deployed runtime with the patched .NET 10 version, then restore in locked mode and rerun backend security, build, migration, SQL integration, and E2E gates.
4. Re-enable/execute the Playwright + Axe job and capture desktop/tablet/mobile screenshots before any future CSS cleanup.
5. Decompose the largest merchant/header components only with behavior-focused tests and screenshot comparisons to protect the existing NexaCore layout.

---

## Final Engineering Status

The source archive has received targeted Frontend and CI-configuration repairs without a visual redesign, API contract change, backend change, file deletion, or asset deletion. Static checks were completed. Runtime/CI success after the edits is **not verified** because package installation was blocked by DNS and no post-repair GitHub run was available during this task. The backend vulnerability finding remains open and explicitly documented.
