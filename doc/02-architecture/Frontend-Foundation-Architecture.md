# Frontend Foundation Architecture

**Status:** Proposed decision package — owner approval required.  
**Evidence baseline:** `main` at `2c014d80092560b6f7960c52a1e8961866b55e24` (2026-12-05).  
**Scope:** the first React foundation only; no product screens, visual system, or implementation.

## Baseline recommendation

Use `main @ 2c014d8` as the frontend-development baseline. The earlier documentation baseline (`feature/wp-b-supply-chain @ 1a20b7a`) is an ancestor of this commit and is historical documentation, not an alternative live implementation line. `main` contains later Product Host and supply-chain work, and the `WP-00`, `WP-FE-01`, and `WP-FE-SEC-01` documentation outputs are reconciled against `main @ 2c014d8`.

## Proposed architecture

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

Propose `web/` for authored frontend code and a Product Host `wwwroot/` for generated production assets only. This maintains a clear source/output boundary, avoids implying that ASP.NET owns npm inputs, and preserves ADR-007’s same-origin production target. It does not authorise creation of either directory until ADR-FE-001 is accepted.

## Decision register

| Proposed ADR | Recommendation | Owner decision required |
|---|---|---|
| [ADR-FE-001](./adr/ADR-FE-001-React-Boundary-and-Same-Origin-Hosting.md) | `web/` source, host-served production assets | Yes |
| [ADR-FE-002](./adr/ADR-FE-002-API-Contract-Ownership-and-Type-Generation.md) | build-time OpenAPI artifact and generated TS declarations | Yes |
| [ADR-FE-003](./adr/ADR-FE-003-Browser-Session-and-CSRF-Integration.md) | same-origin cookies and current `X-CSRF` contract | Yes |
| [ADR-FE-004](./adr/ADR-FE-004-Tenant-Context-and-Client-Cache-Isolation.md) | authoritative `/me`, store-keyed cache, clearing on transition | Yes |
| [ADR-FE-005](./adr/ADR-FE-005-Routing-Error-Handling-and-SPA-Host-Contract.md) | browser route ownership with guarded host fallback | Yes |
| [ADR-FE-006](./adr/ADR-FE-006-Frontend-CI-and-Quality-Gates.md) | staged, measurable frontend gates | Yes |

## Technology direction (not package approval)

React (`19.x`), TypeScript (`5.x`), Vite, and Tailwind CSS (`4.x`) represent the intended technology direction. The foundation package must select and pin exact supported versions in its `package-lock.json` and re-check Node/browser compatibility immediately before implementation. Vite is appropriate for a static same-origin SPA; TypeScript must be separately type-checked (`tsc --noEmit`) because Vite transpilation is not a complete type check. Tailwind is a styling utility candidate only; choosing it does not select a visual component library. Accessible primitives, router, server-state library, forms, and validation remain explicit owner decisions after UX/design-system work.

References: [React versions](https://react.dev/versions), [TypeScript project installation](https://www.typescriptlang.org/download/), [Vite releases](https://vite.dev/releases), [Tailwind 4.3](https://tailwindcss.com/blog/tailwindcss-v4-3).

## Risks and traceability

| ID | Requirement/evidence | Control and later verification |
|---|---|---|
| FE-01A-R1 | ADR-007 mandates same-origin target | Production deep-link/static-asset/API-404 tests |
| FE-01A-R2 | `ProductHostExtensions` implements cookie/CSRF/headers | Browser request matrix tests in WP-FE-01B |
| FE-01A-R3 | ADR-003 store tenancy and tenant filters | cache-key, store-switch and stale-request E2E tests |
| FE-01A-R4 | `GAP-013` API versioning open | owner-approved contract lifecycle and CI drift check |
| FE-01A-R5 | WP-00 found no frontend baseline | Stage gates before a11y/performance thresholds are enforced |

