# Frontend API Contract Strategy

**Status:** Proposed; depends on ADR-FE-002. Code evidence: `AddOpenApi()` is registered, but `MapOpenApi()` is Development-only and no checked-in OpenAPI artifact or generated client exists.

## Recommendation

Keep Minimal API contracts as the source of truth. During CI, generate a deterministic OpenAPI 3.1 document from the Product Host, validate it, then generate TypeScript **declarations** into `web/src/api/generated/`. The generated file is never hand-edited. CI fails if regeneration changes tracked output or validation fails. A separate hand-written transport wrapper owns credentials, CSRF, cancellation and `ProblemDetails` conversion; it does not duplicate DTOs.

```mermaid
flowchart LR
  CSharp[Minimal API DTOs/endpoints] --> OAS[Build-time OpenAPI 3.1 artifact]
  OAS --> VALIDATE[Schema validation + diff policy]
  OAS --> TS[openapi-typescript declarations]
  TS --> CLIENT[Small transport wrapper]
  CLIENT --> UI[React features]
```

Microsoft documents build-time OpenAPI generation in .NET 10, including output directory and document-version controls; it invokes the application entrypoint, so WP-FE-01B must prove generation works without secrets or live dependencies. `openapi-typescript` supports static-schema type generation and an up-to-date check. These types are compile-time information only: response parsing and boundary validation remain runtime responsibilities where untrusted input crosses a boundary.

## Contract policy

| Concern | Proposed policy |
|---|---|
| Artifact | CI build output is the reviewable contract input; publish it as a CI artifact. Whether to commit a snapshot is an owner decision. |
| Errors | Treat RFC 9457 ProblemDetails fields (`status`, `title`, `detail`, `instance`, `code`, `traceId`) as the common error envelope; endpoint-specific success bodies remain generated. |
| Compatibility | Fail PRs on incompatible schema diffs once the external compatibility policy/versioning decision for `GAP-013` is accepted. Until then, report diffs, do not claim an automated compatibility guarantee. |
| Runtime validation | Do not add duplicated schemas simply to mirror generated types. Validate user input at forms and validate exceptional/untrusted external payloads only where risk justifies it. |
| Alternatives | Hand-maintained DTOs duplicate backend contracts; full operation-client generators add an opinionated runtime. `openapi-typescript` keeps transport/security policy owned locally. |

References: [ASP.NET Core OpenAPI .NET 10](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/aspnetcore-openapi?view=aspnetcore-10.0), [openapi-typescript CLI](https://github.com/openapi-ts/openapi-typescript/blob/main/docs/cli.md).

