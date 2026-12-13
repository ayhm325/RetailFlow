# RetailFlow Component Decomposition — 12 December 2026

## Goal

Move independent state, deterministic derivation, and presentation out of large page components while preserving the existing page as the workflow composition boundary. This is an incremental decomposition, not a rewrite of the merchant or platform workflows.

## Extracted responsibilities

| Area | New module | Responsibility |
|---|---|---|
| App header | `src/app/hooks/useHeaderCommerceSummary.ts` | Saved/compare/cart count and subtotal state, subscriptions, guest/authenticated cart read paths |
| App header | `src/app/view-models/header-navigation.ts` | NexaCore category/brand fallback data and localized category names |
| Merchant overview | `src/features/merchant/hooks/useMerchantOverviewData.ts` | Four independently cancellable API slices and refresh orchestration |
| Merchant overview | `src/features/merchant/view-models/merchant-overview.view-model.ts` | Counts, readiness and actionable setup/operations notices |
| Merchant products | `src/features/merchant/view-models/merchant-product-list.view-model.ts` | Available stock, category fallback and status presentation for product list rows/cards |
| Merchant products | `src/features/merchant/view-models/merchant-status.view-model.ts` | Pure localized product-status mapping shared by merchant surfaces |
| Merchant products | `src/features/merchant/components/products/merchant-product-form.utils.ts` | Specification text formatting/parsing and brand slug validation |
| Merchant products | `src/features/merchant/components/products/MerchantProductActions.tsx` | Presentational product action controls |
| Merchant orders | `src/features/merchant/components/orders/merchant-order-rules.ts` | Pure COD, delivery-failure and next-fulfillment eligibility rules |
| Merchant orders | `src/features/merchant/components/orders/MerchantOrderActions.tsx` | Presentational order action controls |
| Platform admin | `src/features/platform-admin/components/PlatformAdminAuthCard.tsx` | Login and password-reset presentation |
| Platform admin | `src/features/platform-admin/components/PlatformAdminMfaEnrollment.tsx` | TOTP setup, verification, recovery-code presentation and logout flow |
| Platform admin | `src/features/platform-admin/components/PlatformAdminOverviewMetrics.tsx` | Platform KPI cards and loading skeleton |
| Platform admin | `src/features/platform-admin/view-models/platform-admin.view-model.ts` | Status labels and store lifecycle capability mapping |

## Page orchestrators after extraction

| Orchestrator | Before | After | Change |
|---|---:|---:|---:|
| `AppHeader.tsx` | 894 lines | 768 lines | -126 |
| `MerchantOverviewSection.tsx` | 848 lines | 591 lines | -257 |
| `MerchantProductsSection.tsx` | 1,461 lines | 1,401 lines | -60 |
| `MerchantOrdersSection.tsx` | 1,344 lines | 1,222 lines | -122 |
| `PlatformAdminPage.tsx` | 1,690 lines | 1,374 lines | -316 |
| **Total** | **6,237** | **5,356** | **-881** |

These are orchestrator line-count changes, not a claim that the whole codebase lost 881 lines. Responsibilities were moved to named modules and covered with focused tests.

## Tests added in this pass

- `merchant-overview.view-model.test.ts`
- `merchant-product-list.view-model.test.ts`
- `merchant-product-form.utils.test.ts`
- `merchant-order-rules.test.ts`
- `platform-admin.view-model.test.ts`
- `header-navigation.test.ts`

Existing tests were kept in place. New tests cover pure derivation, validation and state-transition eligibility. Full component/flow tests remain necessary after dependency installation.

## Boundaries preserved

- `src/api` is byte-identical to the source archive: API client, DTOs, endpoint adapters and API tests were not changed.
- `package.json`, `package-lock.json`, TypeScript configuration, Vite/Vitest/Playwright configuration and `.nvmrc` are byte-identical.
- No route URL patterns, authentication/session protocol, CSRF behavior, cart/checkout endpoint contract or backend business transition was intentionally changed.
- Page-level components continue to own mutation orchestration, conflict handling and modal state where those workflows are tightly coupled.

## Static verification performed

- TypeScript/TSX parsing: 156 files; zero syntax diagnostics.
- Local and `@/` import resolution: 184 import references checked; zero unresolved references.
- CSS: 28 files; balanced braces and no missing relative CSS imports.
- Feature dependency graph: no cycles and no cross-feature imports into another feature's private implementation files.
- API folder and build/package configuration: byte-for-byte comparison against the source archive succeeded.
- ZIP archive integrity and file manifest: checked after packaging.

## Verification not performed

`npm ci --offline --ignore-scripts --no-audit --no-fund` could not complete because the npm cache does not contain the package `zod-validation-error@4.0.2`. The environment is Node `22.16.0`; the project declares `^22.22.2 || ^24.15.0 || >=26.0.0` and `.nvmrc` is `24.22.1`.

Therefore semantic `tsc`, ESLint, Vitest, production Vite build and Playwright E2E were not run. A syntax parse and import-path scan are not substitutes for those checks.

## Remaining large orchestrators

`MerchantProductsSection` and `MerchantOrdersSection` remain large because their product/stock forms, optimistic concurrency recovery, fulfillment actions and confirmation dialogs share tightly coupled state. The safe next step is to extract their controller hooks and dialogs behind the existing typed callback seams, after installing dependencies and adding interaction-level regression coverage. Avoid mechanical splitting that moves business mutations into generic presentation components.
