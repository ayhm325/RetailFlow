# WP-FE-01B — Implementation Readiness

**Status:** Not approved for implementation. This is the smallest proposed sequence after all ADR-FE decisions and owner dependencies are accepted.

## Preconditions

1. Owner accepts ADR-FE-001 through ADR-FE-006 and resolves the API-versioning/contract compatibility policy (`GAP-013`).
2. Exact Node/npm and dependency versions are selected from supported releases, reviewed for licence/security/browser support, and pinned in a lockfile.
3. The build-time OpenAPI generation proof has no secret, live SQL, or deployment dependency.

## Sequence and acceptance criteria

| Step | Scope | Acceptance evidence |
|---|---|---|
| 1 | Create approved `web/` React/TypeScript/Vite foundation and production output integration | dev server/proxy and production static assets run; no product pages |
| 2 | Generate OpenAPI and TS declarations; add minimal transport wrapper | clean generation/type check; no hand-authored duplicate DTOs |
| 3 | Add minimal routing/error boundary and safe not-found route | deep link, API 404 and missing asset tests |
| 4 | Add session/CSRF wrapper and identity bootstrap | request matrix: 401, 403, CSRF, logout, expiry tests |
| 5 | Add confirmed store context and non-persistent scoped cache | store transition cancels/clears old data; cross-store test |
| 6 | Add foundation CI gates | clean `npm ci`, generate-check, type/lint/unit/build gates |

**Explicit non-scope:** dashboard, storefront, merchant workflows, design tokens/visual system, full UI library, business forms, payment, and visual regression/performance budgets. Each later package must retain tenant isolation and server authorization.

