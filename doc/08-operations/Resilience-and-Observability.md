# RetailFlow Resilience & Observability — Phase 4

**Branch:** `feature/phase4-resilience-observability`  
**Baseline:** `main` at `b90f1be98ec733aa44fa1abd1a1224f0ed0052db`  
**Status:** Implementation and automated regression verification passed in RetailFlow CI run **#895** (`50774969838`) on commit `3fbf29f25dc119cb7d23c3ea2462df136947f1d7`; Security & Supply Chain run `50774969584` also passed on that commit. A later documentation-only commit records this evidence.

## Implemented controls

| Area | Control | Verification |
|---|---|---|
| API exception responses | Generic `ArgumentException` details are fixed/sanitized; trace and machine-readable error fields are retained. | `RetailFlowExceptionHandlerTests` |
| Browser HTTP transport | 30s default timeout with request override, caller cancellation, Retry-After parsing, first-party path enforcement, same-origin credentials and CSRF behavior. | `client.test.ts` |
| Binary export | CSV export uses the same guarded blob transport as JSON API calls; no automatic replay. | `merchant-endpoints.test.ts` |
| SPA stale-chunk recovery | `vite:preloadError` triggers one guarded reload per path during the 60s session cooldown; storage failure leaves the original error visible. | `vite-preload-recovery.test.ts` |
| Background operations | Maintenance and EmailOutbox failures, retries/dead-letter transitions, and HIBP failures/circuit events emit low-cardinality counters. | `MaintenanceTelemetryTests`, `ObservabilityHardeningTests`, `F06EmailOutboxTests` |
| HIBP dependency | 3 consecutive upstream failures open a shared process-local breaker for 30s; one Half-Open probe; fail-closed behavior retained. | `SecCode05RBreachedPasswordTests` |
| Alert definitions | Prometheus-compatible starter rules based on repository backup and application instrument contracts. YAML syntax parsed successfully: 3 groups / 14 unique rule names. | `promtool check rules`, live backend metric-name/label mapping, external evaluator, notification routing, and Staging drill remain required before activation. |

## Operational boundaries

- Client timeout is a transport bound, not a retry policy. No automatic retries are made, especially for unsafe HTTP methods.
- HIBP breaker state is per process/replica. It is not distributed. Each process can perform one Half-Open recovery probe after the cooldown.
- Metric dimensions are bounded classifications only. Do not attach tenant/user/message IDs, email addresses, password values or hashes, tokens, cookies, raw URLs, or exception messages.
- The current production compose stack forwards OTLP metrics/logs/traces to the configured SIEM and scrapes the backup Node Exporter textfile endpoint. It does not deploy Prometheus rule evaluation or Alertmanager.
- `deploy/monitoring/alert-rules.yaml` is therefore **not active alerting** until an external evaluator is configured, metric names/labels are confirmed, routing is provisioned, and a Staging alert drill passes.

## Official references

- ASP.NET Core exception handling / `IExceptionHandler`: https://learn.microsoft.com/en-us/aspnet/core/fundamentals/error-handling
- Problem Details for APIs: https://learn.microsoft.com/en-us/aspnet/core/fundamentals/error-handling-api
- HTTP `Retry-After`: https://developer.mozilla.org/en-US/docs/Web/HTTP/Reference/Headers/Retry-After
- Vite load error handling: https://vite.dev/guide/build.html#load-error-handling
- Prometheus alerting rules: https://prometheus.io/docs/prometheus/latest/configuration/alerting_rules/
- .NET HTTP resilience and circuit breaker: https://learn.microsoft.com/en-us/dotnet/core/resilience/http-resilience
- OpenTelemetry .NET metrics: https://opentelemetry.io/docs/languages/dotnet/metrics/
