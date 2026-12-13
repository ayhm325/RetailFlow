# Frontend Foundation Architecture

**Status:** Historical architecture proposal — implementation now exists under `web/`; use the reconciliation section below for current source status.
**Historical evidence baseline:** `main` at `2c014d80092560b6f7960c52a1e8961866b55e24` (2026-12-05).
**Historical scope:** First React foundation architecture only; it predates the current implementation and is not a current inventory.
**Official Sources:** [Frontend Official Documentation Register](../11-references/Frontend-Official-Documentation-Register.md)
**Traceability:** [Frontend Standards Traceability Matrix](../09-traceability/Frontend-Standards-Traceability-Matrix.md)

> [!NOTE] Normative Language
> Throughout this document: `MUST` / `MUST NOT` indicate mandatory requirements; `SHOULD` / `SHOULD NOT` indicate strong engineering defaults; `MAY` indicates optional choices; `PROPOSED` indicates recommendations awaiting owner approval; `DEFERRED` indicates choices intentionally postponed until a later work package.

## Current source-archive reconciliation — 2026-12-09

The React/TypeScript/Vite client is now implemented in `web/`. Current source uses the central API client (`credentials: 'same-origin'`, `X-CSRF: 1` on unsafe methods), typed API modules, feature pages/components, CSS/Tailwind, and Vitest coverage. CI includes `npm ci`, TypeScript typecheck, ESLint, Vitest, and Vite production build. This document's original proposed package and baseline remain useful as decision history, but statements below about “not implemented” or “future selection” must be checked against `web/` before being used as current status. Product Host Playwright/Axe remains conditional; Production publication of `web/dist` to `wwwroot/` is not proven by this archive. See [Frontend-CI-Quality-Gates.md](../07-quality/Frontend-CI-Quality-Gates.md) and [Security-Implementation-Update-2026-12-09.md](../06-security/Security-Implementation-Update-2026-12-09.md).

---

## 1. Baseline recommendation

Use `main @ 2c014d8` as the frontend-development baseline. The earlier documentation baseline (`feature/wp-b-supply-chain @ 1a20b7a`) is an ancestor of this commit and is historical documentation, not an alternative live implementation line. `main` contains later Product Host and supply-chain work, and the `WP-00`, `WP-FE-01`, and `WP-FE-SEC-01` documentation outputs are reconciled against `main @ 2c014d8`.

## 2. Proposed architecture

```mermaid
flowchart LR
  subgraph source["Tracked source — proposed"]
    SPA["web/ — React + TypeScript + Vite"]
    SPEC["artifacts/openapi/ — CI-generated contract"]
    GEN["web/src/api/generated/ — Generated, not hand-edited"]
    SPA --> GEN
    SPEC --> GEN
  end
  subgraph host["Existing Product Host"]
    API["RetailFlow.Api — API, auth, CSRF, tenancy"]
    STATIC["wwwroot/ — production build assets"]
    API --> STATIC
  end
  Browser -->|"development proxy, same host semantics"| API
  Browser -->|"production same origin"| STATIC
  SPA -. "build output copied/published by approved build integration" .-> STATIC
```

Propose `web/` for authored frontend code and a Product Host `wwwroot/` for generated production assets only. This maintains a clear source/output boundary, avoids implying that ASP.NET owns npm inputs, and preserves `ADR-007`'s same-origin production target. It does not authorise creation of either directory until `ADR-FE-001` is accepted.

## 3. Decision register

| Proposed ADR | Recommendation | Owner decision required |
|---|---|---|
| [ADR-FE-001](./adr/ADR-FE-001-React-Boundary-and-Same-Origin-Hosting.md) | `web/` source, host-served production assets | Yes |
| [ADR-FE-002](./adr/ADR-FE-002-API-Contract-Ownership-and-Type-Generation.md) | build-time OpenAPI artifact and generated TS declarations | Yes |
| [ADR-FE-003](./adr/ADR-FE-003-Browser-Session-and-CSRF-Integration.md) | same-origin cookies and current `X-CSRF` contract | Yes |
| [ADR-FE-004](./adr/ADR-FE-004-Tenant-Context-and-Client-Cache-Isolation.md) | authoritative `/me`, store-keyed cache, clearing on transition | Yes |
| [ADR-FE-005](./adr/ADR-FE-005-Routing-Error-Handling-and-SPA-Host-Contract.md) | browser route ownership with guarded host fallback | Yes |
| [ADR-FE-006](./adr/ADR-FE-006-Frontend-CI-and-Quality-Gates.md) | staged, measurable frontend gates | Yes |

## 4. Technology direction (not package approval)

React (`19.x`), TypeScript (`5.x`), Vite, and Tailwind CSS (`4.x`) represent the intended technology direction. The foundation package must select and pin exact supported versions in its `package-lock.json` and re-check Node/browser compatibility immediately before implementation. Vite is appropriate for a static same-origin SPA; TypeScript must be separately type-checked (`tsc --noEmit`) because Vite transpilation is not a complete type check. Tailwind is a styling utility candidate only; choosing it does not select a visual component library. Accessible primitives, router, server-state library, forms, and validation remain explicit owner decisions (`DEFERRED`) after UX/design-system work.

References: [React versions](https://react.dev/versions), [TypeScript project installation](https://www.typescriptlang.org/download/), [Vite releases](https://vite.dev/releases), [Tailwind 4.3](https://tailwindcss.com/blog/tailwindcss-v4-3).

## 5. React Architecture (React 19.x)

### Official Requirement
- **Reference:** `REF-B-10` (React Official Reference & Learn Docs), `REF-B-08` (OWASP XSS Prevention), `REF-B-14` (TanStack Query Keys & Cancellation, Candidate).
- React components should keep state minimal and non-redundant, lift state only to the closest common ancestor that needs it, use `key` to intentionally preserve or reset component state across identity transitions, reserve `useEffect` for external synchronization with explicit cleanup, wrap renders in `StrictMode` during development and Error Boundaries in runtime, treat `useMemo` as a performance optimization rather than a semantic guarantee, and avoid unsafe HTML injection sinks (`dangerouslySetInnerHTML`).

### RetailFlow Evidence
- No React application exists yet (`WP-00`).
- `ADR-003` and `ADR-FE-004` require strict tenant/store isolation so Store A state never leaks into Store B on store switches.
- `ProductHostExtensions.cs` enforces strict same-origin session cookies and CSRF headers, which do not protect against XSS if unsafe DOM sinks are introduced (`REF-B-08`).

### Engineering Interpretation
- **Component responsibility & composition:** Components `SHOULD` be small, single-purpose, and composed via `children` and explicit props rather than monolithic multi-concern components or prop-drilling workarounds.
- **State ownership (local vs. shared):** UI state (e.g., modal open/closed, form input drafts, local filter toggles) `MUST` remain local to the component or feature that owns it. State `SHOULD` only be lifted to a shared ancestor or context when multiple sibling subtrees genuinely coordinate on it. Global client-side state stores (e.g., Redux/Zustand) are **not** mandated (`DEFERRED`); server state belongs in a dedicated server-state cache (`ADR-FE-004`).
- **Derived vs. duplicated state:** Values computable from props, state, or server-cache data `MUST` be derived during render rather than duplicated into separate `useState` variables or synchronized via `useEffect`.
- **Key-based state preservation and reset:** Route and workspace boundaries that represent distinct tenant or entity identities (such as switching between stores) `MUST` use explicit React `key` props (e.g., `key={normalizedStoreSlug}` or `key={confirmedStoreId}`) on the store-scoped subtree so React unmounts and remounts clean local state on transition rather than carrying stale state across stores.
- **Effect lifecycle & cleanup:** `useEffect` `MUST NOT` be used for derived state or event-handler logic. Every effect that subscribes to external events, timers, or async requests `MUST` return a cleanup function (e.g., `AbortController.abort()`, `clearTimeout`, listener removal) so unmounted or superseded renders cannot mutate stale state.
- **Error Boundaries:** The application `MUST` provide a top-level Error Boundary in `shell` and `SHOULD` provide feature/route-level Error Boundaries so rendering failures degrade gracefully with recovery actions instead of crashing the entire SPA.
- **`StrictMode`:** The application root `MUST` be wrapped in `<StrictMode>` during development to surface impure renders, missing effect cleanups, and deprecated APIs early.
- **Rendering performance & `useMemo`:** Per `REF-B-10`, `useMemo` and `useCallback` are strictly performance hints—React does **not** guarantee cached values will be retained across renders. Teams `MUST NOT` rely on `useMemo` for correctness or side-effect suppression, and `MUST NOT` prematurely memoize every component or value. Measure rendering bottlenecks first before adding memoization.
- **Unsafe HTML (`dangerouslySetInnerHTML`):** `dangerouslySetInnerHTML` `MUST NOT` be used with user-supplied, store-supplied, or unverified API strings (`REF-B-08`, `REF-B-10`). Rely on React's default text escaping and strict CSP headers. Any future rich-text requirement `MUST` undergo separate security review and owner approval.

### Proposed Decision
- `PROPOSED` (`ADR-FE-001` / `FE-REQ-01`): Adopt these React 19.x architectural rules as the baseline engineering standard for `web/src/`.

### Verification
- ESLint React rules (hooks rules, no `dangerouslySetInnerHTML` without explicit security exception), `StrictMode` enabled in `main.tsx`, and unit/component tests verifying key-based store-switch state reset and Error Boundary fallback rendering.

## 6. Feature-Based Architecture

### Official Requirement
- **Reference:** `REF-B-10` (React component structure), `REF-B-11` (TypeScript module boundaries), `FE-REQ-01`.
- Maintain strict unidirectional dependencies and clear separation between application shell, workspace entrypoints, domain features, shared UI primitives, and API transport.

### RetailFlow Evidence
- RetailFlow serves two distinct user journeys from the same Product Host (`ADR-007`): public/customer **Storefront** flows and authenticated **Merchant** management flows, alongside shared authentication, session, and API transport contracts.

### Engineering Interpretation
Proposed `web/src/` module structure and dependency rules:

```mermaid
flowchart TD
  SHELL["shell/ — App bootstrap, providers, router, global ErrorBoundary"]
  MERCHANT["merchant/ — Merchant workspace routes & layouts"]
  STOREFRONT["storefront/ — Storefront workspace routes & layouts"]
  FEATURES["features/* — Domain modules (auth, catalog, cart, checkout, orders)"]
  COMPOSITE["shared/patterns/ — Domain-agnostic composite UI patterns"]
  PRIMITIVES["shared/ui/ — Accessible UI primitives (no business/API logic)"]
  API["api/ — Transport client, ProblemDetails normalizer, generated OpenAPI types"]

  SHELL --> MERCHANT
  SHELL --> STOREFRONT
  SHELL --> API
  MERCHANT --> FEATURES
  STOREFRONT --> FEATURES
  MERCHANT --> COMPOSITE
  STOREFRONT --> COMPOSITE
  FEATURES --> COMPOSITE
  FEATURES --> PRIMITIVES
  FEATURES --> API
  COMPOSITE --> PRIMITIVES
```

- **Boundary definitions:**
  - `shell/`: Application bootstrap, top-level providers, `<StrictMode>`, global Error Boundary, and top-level route composition.
  - `merchant/`: Merchant-facing workspace layouts, navigation, and route composition.
  - `storefront/`: Customer-facing storefront layouts, navigation, and route composition.
  - `features/*`: Self-contained domain modules (e.g., `auth`, `catalog`, `cart`, `checkout`, `orders`). Each feature owns its domain hooks, views, and local state.
  - `shared/ui/`: Low-level accessible UI primitives (buttons, inputs, dialogs, focus traps) with **zero** business logic, **zero** tenant logic, and **zero** API imports.
  - `shared/patterns/`: Reusable, domain-agnostic composite UI patterns (e.g., data-table shells, form error summaries per `REF-C-03`) composed from `shared/ui/` primitives.
  - `api/`: Single owner of HTTP transport (`fetch` wrapper with `credentials: 'same-origin'`, `X-CSRF: 1`, `ProblemDetails` normalization) and `api/generated/` OpenAPI declarations (`ADR-FE-002`, `ADR-FE-003`).
- **Dependency direction:** Dependencies `MUST` flow downward only.
  - `features/*` `MUST NOT` import from `shell/`, `merchant/`, or `storefront/`.
  - `features/*` `MUST NOT` cross-import internal files of another feature; shared cross-feature contracts belong in `api/` or explicit shared types, or are composed at the workspace (`merchant/` / `storefront/`) level.
  - `shared/ui/` and `shared/patterns/` `MUST NOT` import from `features/*`, `merchant/`, `storefront/`, `shell/`, or `api/`.
- **Circular dependency prevention:** Circular imports between modules or files `MUST NOT` exist.
- **Public feature interfaces:** Each `features/<name>/` directory `MUST` expose a minimal public interface (`index.ts`) exporting only intentional components, hooks, and types. Deep imports into another feature's internal files `MUST` be blocked by lint rules.

### Proposed Decision
- `PROPOSED` (`ADR-FE-001` / `FE-REQ-01`): Enforce this feature-based directory and dependency boundary in `web/src/` once foundation implementation is approved.

### Verification
- ESLint `eslint-plugin-import` / boundary rules (`no-restricted-imports`, `import/no-cycle`) and CI dependency-graph check (`madge` or `dependency-cruiser`) reporting zero boundary violations and zero circular dependencies.

## 7. TypeScript (`5.x`) Standards

### Official Requirement
- **Reference:** `REF-B-11` (TypeScript TSConfig Reference `5.x`), `REF-B-13` (`openapi-typescript`).
- Configure strict compiler options compatible with Vite bundler resolution and build-time OpenAPI type generation.

### RetailFlow Evidence
- `RetailFlow.Api` emits OpenAPI 3.1 contracts (`AddOpenApi()`) and RFC 9457 `ProblemDetails` with `code` and `traceId` extensions (`RetailFlowExceptionHandler.cs`).
- Vite uses esbuild/Rollup for fast transpilation and does **not** perform full TypeScript type checking during `vite build`.

### Engineering Interpretation
Required `tsconfig.json` compiler options and coding standards:

| Setting / Pattern | Requirement | Rationale |
|---|---|---|
| `strict: true` | `MUST` | Enables `strictNullChecks`, `noImplicitAny`, `strictFunctionTypes`, `useUnknownInCatchVariables`, and core type safety |
| `noUncheckedIndexedAccess: true` | `MUST` | Adds `undefined` to index signature and array element access, preventing runtime crashes on missing keys or empty lists |
| `exactOptionalPropertyTypes: true` | `PROPOSED` (Evaluate) | Distinguishes omitted optional properties from explicit `undefined`; `SHOULD` be enabled if compatible with chosen form/UI libraries, otherwise documented with rationale |
| `useUnknownInCatchVariables: true` | `MUST` | Forces `catch (error: unknown)` narrowing instead of unsafe `any` |
| `noFallthroughCasesInSwitch: true` | `MUST` | Prevents accidental fallthrough bugs in `switch` statements |
| `moduleResolution: "bundler"` | `MUST` | Matches Vite's ESM + package `exports` resolution semantics (`REF-B-11`, `REF-B-12`) |
| `verbatimModuleSyntax: true` | `MUST` | Enforces explicit `import type` / `export type` so Vite cleanly strips type-only imports without runtime side effects |
| `noEmit: true` (type-check script) | `MUST` | Separates `tsc --noEmit` verification from Vite bundling |

- **Discriminated unions & exhaustive checks:** Async states, API transport results, and `ProblemDetails` error branches `SHOULD` use discriminated unions (e.g., `status: 'idle' | 'loading' | 'success' | 'error'`). `switch` statements over discriminated unions `MUST` include an exhaustiveness helper (`assertNever(x: never): never`) so newly added union members fail at compile time.
- **Avoiding unsafe `any`:** Explicit `any` `MUST NOT` be used in `api/`, `features/`, or domain DTOs. Use `unknown` with runtime type guards at untrusted boundaries (e.g., `JSON.parse`, `catch` blocks, external browser events).

### Proposed Decision
- `PROPOSED` (`ADR-FE-001`, `ADR-FE-002` / `FE-REQ-01`): Require `tsc --noEmit` with the mandatory compiler flags above as a blocking CI gate (`ADR-FE-006`).

### Verification
- `npx tsc --noEmit` passes with zero errors in CI; ESLint `@typescript-eslint/no-explicit-any` blocks `any` in `src/api/` and `src/features/`.

## 8. Architecture Acceptance Criteria

Before `WP-FE-01B` (foundation implementation) can be marked complete, the following objective checks `MUST` pass:

| Criterion | Objective Check | Pass Condition |
|---|---|---|
| **No circular dependencies** | Automated dependency graph scan (`madge` / `eslint import/no-cycle`) | `0` circular dependency cycles |
| **No duplicate DTOs** | Code review + OpenAPI drift check against `web/src/api/generated/` | `0` hand-written duplicates of OpenAPI-covered request/response DTOs |
| **Clear feature boundaries** | ESLint import boundary rules across `shell`, `merchant`, `storefront`, `features/*`, `shared/*`, `api` | `0` disallowed cross-layer or cross-feature internal imports |
| **API transport ownership** | Static lint/grep rule prohibiting raw `fetch()` outside `web/src/api/` | `0` direct `fetch()` calls in `features/`, `merchant/`, `storefront/`, or `shared/` |
| **No business logic in primitives** | Dependency & review check on `web/src/shared/ui/` | `0` imports from `api/`, `features/`, or store/tenant context in `shared/ui/` |
| **Strict TypeScript** | `tsc --noEmit` + `@typescript-eslint/no-explicit-any` | `0` compiler errors; `0` unsafe `any` in API boundary |
| **Testable interfaces** | Unit/component test suite execution in CI | Transport, error normalizer, and feature hooks/components pass isolated tests without live backend |

## 9. Risks and traceability

| ID | Requirement/evidence | Control and later verification |
|---|---|---|
| `FE-01A-R1` | `ADR-007` mandates same-origin target | Production deep-link/static-asset/API-404 tests |
| `FE-01A-R2` | `ProductHostExtensions` implements cookie/CSRF/headers | Browser request matrix tests in `WP-FE-01B` |
| `FE-01A-R3` | `ADR-003` store tenancy and tenant filters | Cache-key, store-switch (`key` reset), and stale-request E2E tests |
| `FE-01A-R4` | `GAP-013` API versioning open | Owner-approved contract lifecycle and CI drift check |
| `FE-01A-R5` | `WP-00` found no frontend baseline | Stage gates before a11y/performance thresholds are enforced |
