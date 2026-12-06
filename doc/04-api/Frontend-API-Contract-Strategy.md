# Frontend API Contract Strategy

**Status:** Proposed (`ADR-FE-002`, `WP-FE-01A-R1`); depends on owner approval of `ADR-FE-002` and `GAP-013`.
**Official References:** [Frontend-Official-Documentation-Register.md](../11-references/Frontend-Official-Documentation-Register.md) (`REF-A-04`, `REF-A-05`, `REF-A-06`, `REF-B-01`, `REF-B-02`, `REF-B-11`, `REF-B-13`)
**Traceability:** [Frontend-Standards-Traceability-Matrix.md](../09-traceability/Frontend-Standards-Traceability-Matrix.md) (`FE-REQ-02`, `FE-REQ-03`)

---

## 1. Official Requirement

- **OpenAPI 3.1 Specification (`REF-A-05`):** Defines the machine-readable schema and path contract format emitted by ASP.NET Core 10 `Microsoft.AspNetCore.OpenApi`.
- **ASP.NET Core OpenAPI Build-Time Generation (`REF-B-01`, `REF-B-02`):** Microsoft documents that build-time generation via `Microsoft.Extensions.ApiDescription.Server` invokes the application's `Program.cs` entry point and requires explicit Document/Operation/Schema Transformers to include custom extension members not present on base framework types.
- **Static Type Generation (`REF-B-13`):** `openapi-typescript` generates compile-time TypeScript declarations (`schema.d.ts`) from OpenAPI 3.1 without imposing an opinionated runtime HTTP client.
- **RFC 9457 Problem Details (`REF-A-04`):** Distinguishes standard members (`type`, `title`, `status`, `detail`, `instance`) from application-specific extension members (`code`, `traceId`).

---

## 2. RetailFlow Evidence

Verified in the current repository (`main`):
- `services.AddOpenApi()` and Development-only `app.MapOpenApi()` are registered in [ProductHostExtensions.cs](../../src/RetailFlow.Api/Hosting/ProductHostExtensions.cs).
- `Program.cs` ([Program.cs](../../src/RetailFlow.Api/Program.cs)) unconditionally calls `AddProductHostInfrastructure(...)` and `AddRetailFlowInfrastructure(...)`, which register `ValidateOnStart()` options validators (`HostFilteringOptions` via `HostFilteringAllowedHostsValidator`, `RateLimitingOptions`, `AccountRateLimitingOptions`, `RetailFlowDataProtectionOptions` certificate validation outside `Development`, `BreachedPasswordOptions`, `PlatformSecurityOptions`, `ForwardedHeadersSettings`, `EmailSettings`, `EmailCooldownOptions`, `EmailOutboxOptions`) and hosted services (`MaintenanceBackgroundService`, `EmailOutboxBackgroundService`, `EmailOutboxRetentionBackgroundService`, `PlatformBootstrapHostedService`, and `DataProtectionDiagnosticsHostedService`).
- RFC 9457 `ProblemDetails` with `code` (stable machine-readable string such as `"order_state_conflict"`, `"rate_limit_unavailable"`, `"password_screening_unavailable"`, `"validation_error"`) and `traceId` (`Activity.Current?.Id ?? httpContext.TraceIdentifier`) extensions are emitted in [RetailFlowExceptionHandler.cs](../../src/RetailFlow.Api/Hosting/RetailFlowExceptionHandler.cs#L350-L355). Some validation errors also include `errors` (`HttpValidationProblemDetails`).
- A repository-wide check of `src/RetailFlow.Application/` DTOs confirmed **zero** `long`/`Int64` fields; monetary fields (`FlatFee`, `Price`, `UnitPrice`, `LineTotal`, `Subtotal`, `DeliveryFee`, `Total`) are C# `decimal` values validated in the domain by [MoneyPrecision.cs](../../src/RetailFlow.Domain/Currencies/MoneyPrecision.cs) and serialized as JSON numbers.

---

## 3. Engineering Interpretation

### Separation of Concerns: Spec Version vs API Versioning vs Compatibility

| Concept | Definition in RetailFlow | Current State |
|---|---|---|
| **OpenAPI Specification Version** | Format of the generated machine-readable contract | **OpenAPI 3.1** emitted by ASP.NET Core 10 `Microsoft.AspNetCore.OpenApi` |
| **RetailFlow API Versioning (`GAP-013`)** | Public route/header versioning for external/multi-version consumers | **Unversioned (`/api/...`)** for first-party MVP |
| **Contract Compatibility Policy** | Rules governing additive vs breaking DTO/endpoint changes | **Same-release first-party lockstep** in MVP |
| **Deployment Compatibility** | Runtime coupling between React SPA and Product Host | **Atomic same-origin release** (`wwwroot/` bundled with `RetailFlow.Api` per `ADR-007`) |

### Critical Build-Time OpenAPI Generation Concern
`Microsoft.Extensions.ApiDescription.Server` executes the application's entry point (`Program.cs`) with a mock server implementation during build-time OpenAPI extraction. In RetailFlow's source code:
- **Entry point & DI registration:** `Program.cs` calls `AddProductHostInfrastructure` and `AddRetailFlowInfrastructure`.
- **`ValidateOnStart()` registration vs execution:** Options validators (`HostFiltering`, `RateLimiting`, `AccountRateLimiting`, `DataProtection` certificate checks outside `Development`, `BreachedPassword`) are registered via `ValidateOnStart()`, which executes during host startup.
- **Hosted-service registration vs startup:** **5** hosted services are registered in source (`4` in [ProductHostExtensions.cs](../../src/RetailFlow.Api/Hosting/ProductHostExtensions.cs#L60-L63): `MaintenanceBackgroundService`, `EmailOutboxBackgroundService`, `EmailOutboxRetentionBackgroundService`, `PlatformBootstrapHostedService`; plus `1` in [DataProtectionSetup.cs](../../src/RetailFlow.Api/Hosting/DataProtectionSetup.cs#L131): `DataProtectionDiagnosticsHostedService`). Registration alone does not prove all 5 `StartAsync` loops execute during OpenAPI extraction, but Microsoft warns that startup logic and configuration reads can run.

Therefore, `WP-FE-01B` `MUST` execute a reproducible build-time generation experiment (before claiming CI isolation) capturing:
1. Exact build/CLI command.
2. Target environment (`ASPNETCORE_ENVIRONMENT=Development` or dedicated build-time profile).
3. Configuration sources loaded.
4. Startup log evidence.
5. Any SQL Server connection attempts observed.
6. Any external HTTP/Redis/SMTP attempts observed.
7. Resulting OpenAPI output (`artifacts/openapi/retailflow.openapi-3.1.json`).
8. Process exit status.

### Numeric Precision Assessment
- **64-bit integers:** Verified `src/RetailFlow.Application/` DTOs contain **zero** `long`/`Int64` fields, so there is no immediate `Number.MAX_SAFE_INTEGER` ($2^{53}-1$) truncation risk in current contracts.
- **Monetary `decimal` fields:** C# `decimal` values (`FlatFee`, `Price`, `UnitPrice`, `LineTotal`, `Subtotal`, `DeliveryFee`, `Total`) serialize as JSON numbers, which JavaScript parses into IEEE 754 `double`-precision floating-point values subject to the $2^{53}-1$ safe integer limit and binary rounding artifacts (e.g., `0.1 + 0.2 !== 0.3`).
- **Financial authority & ECMA-402 currency precision (`REF-A-06`):** Backend `decimal` combined with [Currency.cs](../../src/RetailFlow.Domain/Currencies/Currency.cs) (`MinorUnit` `0..4`), [CurrencyConfiguration.cs](../../src/RetailFlow.Infrastructure/Persistence/Configurations/CurrencyConfiguration.cs) (seeded from SIX Financial Information ISO 4217 List One), and [MoneyPrecision.cs](../../src/RetailFlow.Domain/Currencies/MoneyPrecision.cs) **MUST** remain the sole financial authority. Note that `PublicStoreIdentityDto` currently exposes `CurrencyCode` without `MinorUnit`, and ECMA-402 (`13th Edition, June 2026`, §`16.5.1 CurrencyDigits`) defines currency-digit resolution as **implementation-defined** — so `Intl.NumberFormat` is **not** guaranteed by ECMA-402 to match RetailFlow's persisted `Currency.MinorUnit` across all runtimes. The frontend **MUST NOT** perform authoritative price, subtotal, delivery-fee, or order-total arithmetic.

### Unresolved Currency Precision Metadata Decision (`PROPOSED` / Owner Decision Required)
Because `PublicStoreIdentityDto` exposes `CurrencyCode` without `MinorUnit`, choose and approve one synchronization contract before `WP-FE-03` storefront formatting:

| Option | Approach | Trade-offs & Compatibility | Source-of-Truth Ownership |
|---|---|---|---|
| **Option A** | Expose `MinorUnit` (`byte`) in `PublicStoreIdentityDto` (and relevant currency DTOs) | Additive DTO change; guarantees exact UI display precision matching `MoneyPrecision` without runtime guesswork | Backend `Currency.MinorUnit` (`Currencies` table) |
| **Option B** | Keep `CurrencyCode` only; format via `Intl.NumberFormat` with a maintained compatibility rule and verification against RetailFlow's seeded currency list | Zero backend DTO change; requires CI/unit verification across active `Currency` codes because ECMA-402 `CurrencyDigits` is implementation-defined | Backend `CurrencyConfiguration` (verified in client tests) |
| **Option C** | Expose a dedicated public currency metadata endpoint (`GET /api/currencies`) | Decouples store identity from currency catalog; adds an extra public endpoint and request round-trip | Backend `Currencies` table |

---

## 4. Proposed Decision

### `GAP-013` Resolution (`Open` Pending Owner Approval)
- **`PROPOSED` (`GAP-013` remains `Open`, `ADR-FE-002` remains `Proposed`):** Do not introduce URL-based `/api/v1/...` versioning for the Commercial MVP. Because the React SPA is hosted inside `RetailFlow.Api` (`wwwroot/`) and ships atomically with the backend in the same release (`ADR-007`), URL versioning adds route churn without an active external consumer.
- **Additive changes** (new optional response fields, new endpoints): Safe within the same release; regenerate OpenAPI + TypeScript declarations in the same PR.
- **Breaking changes** (removing/renaming fields, changing status codes or required fields): Allowed **only** when the Product Host and React SPA are updated together in the same PR and validated by `tsc --noEmit` + integration/E2E tests.
- **`DEFERRED` (Formal API Versioning):** Introduce explicit API versioning (`/api/v1/...` or header versioning) **only** when third-party API consumers, mobile clients, or independent SPA/API deployment cadences are approved.

### Generated Artifact Ownership & Pipeline
1. **Committed Artifacts (`MUST`):**
   - OpenAPI 3.1 snapshot: `artifacts/openapi/retailflow.openapi-3.1.json` (generated at build time without live SQL or secrets; filename reflects OpenAPI 3.1 format rather than an unadopted `/api/v1` URL version).
   - TypeScript declarations: `web/src/api/generated/schema.d.ts` (generated via `openapi-typescript`).
2. **Immutability (`MUST`):** Never hand-edit generated files.
3. **Build-Time Isolation (`MUST`):** Run build-time OpenAPI generation in a secret-free, SQL-free `Development` (or dedicated build-time) configuration; prove this in `WP-FE-01B` before claiming CI isolation.
4. **CI Schema-Drift Gate (`MUST`):** CI **MUST** regenerate `artifacts/openapi/retailflow.openapi-3.1.json` from `RetailFlow.Api` and re-run `openapi-typescript`, failing the build if `git diff` detects any drift against committed artifacts.
5. **OpenAPI `ProblemDetails` Transformer (`MUST`):** Default `services.AddOpenApi()` emits standard `ProblemDetails` properties only and does **not** document custom `Extensions` (`code`, `traceId`). When build-time OpenAPI generation is enabled in `WP-FE-01B`, register an OpenAPI schema/operation transformer in `RetailFlow.Api` so `code` and `traceId` appear in the generated OpenAPI 3.1 schema and `schema.d.ts`.
6. **Transport Wrapper & Error Branching (`MUST` / `SHOULD`):** A small hand-written transport wrapper (`web/src/api/client.ts`) **MUST** own `credentials: 'same-origin'`, `X-CSRF: 1`, `AbortSignal`, and `ProblemDetails` normalization without hand-duplicating backend DTOs. React UI/control logic **MUST NOT** branch solely on human-readable `title` or `detail` strings when a stable `code` or HTTP status (`401`, `403`, `409`, `412`, `428`, `429`, `503`) is available.
7. **Numeric Authority (`MUST`):** Treat backend `decimal` + `MoneyPrecision` as sole financial authority; use frontend numeric values for display formatting only. If any future DTO introduces `long`/`Int64`, serialize it as a string or verify safe-integer bounds.

```mermaid
flowchart LR
  CS["Minimal API DTOs and Endpoints"] --> OAS["Build-time OpenAPI 3.1 Snapshot (committed)"]
  OAS --> DRIFT["CI Regeneration and Schema-Drift Gate"]
  OAS --> TS["openapi-typescript Declarations (committed)"]
  TS --> CLIENT["Hand-written Transport Wrapper"]
  CLIENT --> UI["React Features"]
```

---

## 5. Verification

| Check | Scope | Target WP | Acceptance Gate |
|---|---|---|---|
| **Secret-Free / SQL-Free OpenAPI Extraction** | `RetailFlow.Api` build-time `Microsoft.Extensions.ApiDescription.Server` run | `WP-FE-01B` | Succeeds with zero live SQL Server connection and zero production secrets |
| **`ProblemDetails` Schema Inspection** | `artifacts/openapi/retailflow.openapi-3.1.json` & `web/src/api/generated/schema.d.ts` | `WP-FE-01B` | `code` and `traceId` extensions present in generated schema and TS types |
| **CI Schema-Drift Gate** | CI regeneration + `openapi-typescript` + `git diff` | `WP-FE-01B` | Zero diff against committed snapshot and `schema.d.ts`; `tsc --noEmit` passes |
| **Transport & Precision Unit Tests** | `web/src/api/client.ts` & currency display helpers | `WP-FE-01B` / `WP-FE-02` | `ProblemDetails` normalized by `status`/`code` (not `title`); display formatting only |

---

## 6. Official References
- [ASP.NET Core OpenAPI in .NET 10](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/aspnetcore-openapi?view=aspnetcore-10.0)
- [Customize OpenAPI documents in ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/customize-openapi?view=aspnetcore-10.0)
- [openapi-typescript Documentation](https://openapi-ts.dev/introduction)
- [RFC 9457 — Problem Details for HTTP APIs](https://www.rfc-editor.org/rfc/rfc9457.html)
