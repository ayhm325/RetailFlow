# Frontend API Contract Strategy

**Status:** Proposed (`ADR-FE-002`, `WP-FE-01A-R1`); depends on owner approval of `ADR-FE-002` and `GAP-013`.
**Code Evidence:** `services.AddOpenApi()` and Development-only `app.MapOpenApi()` in [ProductHostExtensions.cs](../../src/RetailFlow.Api/Hosting/ProductHostExtensions.cs#L48-L479); RFC 9457 `ProblemDetails` + `code`/`traceId` extensions in [RetailFlowExceptionHandler.cs](../../src/RetailFlow.Api/Hosting/RetailFlowExceptionHandler.cs#L350-L355).

---

## 1. Separation of Concerns: Spec Version vs API Versioning vs Compatibility

| Concept | Definition in RetailFlow | Current State |
|---|---|---|
| **OpenAPI Specification Version** | Format of the generated machine-readable contract | **OpenAPI 3.1** emitted by ASP.NET Core 10 `Microsoft.AspNetCore.OpenApi` |
| **RetailFlow API Versioning (`GAP-013`)** | Public route/header versioning for external/multi-version consumers | **Unversioned (`/api/...`)** for first-party MVP |
| **Contract Compatibility Policy** | Rules governing additive vs breaking DTO/endpoint changes | **Same-release first-party lockstep** in MVP |
| **Deployment Compatibility** | Runtime coupling between React SPA and Product Host | **Atomic same-origin release** (`wwwroot/` bundled with `RetailFlow.Api` per `ADR-007`) |

### `GAP-013` Resolution Proposal (Remains `Open` Pending Owner Approval)
- **Current status:** `GAP-013` in [Production-Gaps-and-Decision-Backlog.md](../10-open-items/Production-Gaps-and-Decision-Backlog.md) remains **`Open`** and `ADR-FE-002` remains **`Proposed`** until formal owner approval.
- **Proposed MVP model (First-Party Same-Release):** Do not introduce URL-based `/api/v1/...` versioning for the Commercial MVP. Because the React SPA is hosted inside `RetailFlow.Api` (`wwwroot/`) and ships atomically with the backend in the same release (`ADR-007`), URL versioning adds route churn without an active external consumer.
- **Additive changes** (new optional response fields, new endpoints): Safe within the same release; regenerate OpenAPI + TS declarations in the same PR.
- **Breaking changes** (removing/renaming fields, changing status codes or required fields): Allowed **only** when the Product Host and React SPA are updated together in the same PR and validated by TypeScript compilation (`tsc --noEmit`) + integration/E2E tests.
- **Formal versioning trigger:** Introduce explicit API versioning (`/api/v1/...` or header versioning) **only** when third-party API consumers, mobile clients, or independent SPA/API deployment cadences are approved.

---

## 2. Generated Artifact Ownership (Unambiguous Policy)

To guarantee deterministic builds, offline developer productivity, and reviewable contract diffs in PRs:
1. **Commit both generated artifacts:**
   - OpenAPI 3.1 snapshot: `artifacts/openapi/retailflow.openapi-3.1.json` (generated at build time without live SQL/secrets; filename reflects OpenAPI 3.1 format rather than an unadopted `/api/v1` URL version).
   - TypeScript declarations: `web/src/api/generated/schema.d.ts` (generated via `openapi-typescript`).
2. **Never hand-edit generated files.**
3. **Mandatory CI Schema-Drift Gate:** CI must regenerate the OpenAPI 3.1 document from `RetailFlow.Api` and re-run `openapi-typescript`, failing the build if `git diff` detects any drift against committed artifacts.
4. **Transport Wrapper Boundary:** A small hand-written transport wrapper (`web/src/api/client.ts`) owns `credentials: 'same-origin'`, `X-CSRF: 1`, `AbortSignal`, and `ProblemDetails` normalization; it must **not** hand-duplicate backend DTOs.

```mermaid
flowchart LR
  CS["Minimal API DTOs and Endpoints"] --> OAS["Build-time OpenAPI 3.1 Snapshot (committed)"]
  OAS --> DRIFT["CI Regeneration and Schema-Drift Gate"]
  OAS --> TS["openapi-typescript Declarations (committed)"]
  TS --> CLIENT["Hand-written Transport Wrapper"]
  CLIENT --> UI["React Features"]
```

---

## 3. `ProblemDetails` Contract & OpenAPI Transformer Requirement

Verified in [RetailFlowExceptionHandler.cs](../../src/RetailFlow.Api/Hosting/RetailFlowExceptionHandler.cs#L350-L355):
- **RFC 9457 Standard Members:** `type`, `title`, `status`, `detail`, `instance`.
- **RetailFlow Application Extensions:** `code` (stable machine-readable string such as `"order_state_conflict"`, `"rate_limit_unavailable"`, `"password_screening_unavailable"`, `"validation_error"`) and `traceId` (`Activity.Current?.Id ?? httpContext.TraceIdentifier`). Some validation errors also include `errors` (`HttpValidationProblemDetails`).
- **OpenAPI Transformer Requirement:** Default `services.AddOpenApi()` emits standard `ProblemDetails` properties only and does **not** automatically document custom `Extensions` (`code`, `traceId`). Therefore, when build-time OpenAPI generation is enabled in `WP-FE-01B`, an **OpenAPI schema/operation transformer** must be registered in `RetailFlow.Api` so `code` and `traceId` appear in the generated OpenAPI 3.1 schema and `openapi-typescript` output.
- **UI Control Rule:** Never branch React business/control logic solely on human-readable `title` or `detail` strings when a stable `code` or HTTP status (`401`, `403`, `409`, `412`, `428`, `429`, `503`) is available.

---

## 4. Official References
- [ASP.NET Core OpenAPI in .NET 10](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/aspnetcore-openapi?view=aspnetcore-10.0)
- [openapi-typescript CLI](https://github.com/openapi-ts/openapi-typescript/blob/main/docs/cli.md)
- [RFC 9457 — Problem Details for HTTP APIs](https://www.rfc-editor.org/rfc/rfc9457.html)
