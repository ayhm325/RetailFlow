# ADR-FE-002: API Contract Ownership and Type Generation

**Status:** Proposed — Owner Approval Required (`GAP-013` remains `Open` until owner acceptance)

**Decision:** Minimal API/OpenAPI 3.1 is the single contract source of truth. Commit both the build-time OpenAPI 3.1 snapshot (`artifacts/openapi/retailflow.openapi-3.1.json`, named by specification format rather than an unadopted API version) and generated `openapi-typescript` declarations (`web/src/api/generated/schema.d.ts`) for PR reviewability, enforced by a mandatory CI regeneration drift gate. Propose deferring URL-based API versioning (`GAP-013`) under a first-party same-release compatibility model until external consumers or decoupled deployments are introduced. Register an OpenAPI transformer when enabling build-time generation so RetailFlow `ProblemDetails` extensions (`code`, `traceId`) are typed alongside RFC 9457 standard members.

**Context/evidence:** `AddOpenApi()`, Development-only `MapOpenApi()`, `RetailFlowExceptionHandler` (`code` and `traceId` extensions), `GAP-013` (`Open`), and [Frontend-API-Contract-Strategy.md](../../04-api/Frontend-API-Contract-Strategy.md).

**Alternatives rejected:** Hand-maintained TS DTOs (contract drift); unversioned CI-only artifacts without PR diff visibility; premature `/api/v1` URL churn without external consumers.

**Consequences:** Requires secret-free build-time OpenAPI generation and an OpenAPI `ProblemDetails` extension transformer in `WP-FE-01B`; never branch UI logic solely on display-oriented `title` strings.
