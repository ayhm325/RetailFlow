# RetailFlow monitoring and alert rules

## Scope and current activation state

`alert-rules.yaml` is a Prometheus-compatible starting template. It is **not loaded or active by this repository's production compose stack**.

The current `deploy/docker-compose.prod.yml` runs:
- Product Host / API.
- SQL Server and SQL backup sidecar.
- Node Exporter textfile collector for backup metrics.
- OpenTelemetry Collector receiving OTLP and scraping the backup exporter, then forwarding traces, metrics, and logs to the configured OTLP/HTTP SIEM endpoint.

It does **not** run Prometheus rule evaluation or Alertmanager. Consequently this file by itself creates neither firing alerts nor notifications. Do not claim monitoring alert coverage is operational until an external evaluator is configured and a notification path is tested.

## Metric mapping contract

Application instruments are emitted by:
- `RetailFlow.Security` Meter: API/security counters and histograms.
- `RetailFlow.Infrastructure` Meter: EmailOutbox and HIBP counters.

The rule template uses the conventional Prometheus representation of OpenTelemetry counters: dots converted to underscores, counters suffixed with `_total`. The HTTP 5xx expression assumes the ASP.NET Core instrumentation semantic-convention mapping:
- `http.server.request.duration` -> `http_server_request_duration_seconds_count`
- `http.response.status_code` -> `http_response_status_code`

These names and labels **must be confirmed against the actual SIEM/Prometheus data source** before loading the rules. The current OTLP exporter path does not guarantee that every SIEM normalizes names exactly as Prometheus does.

Backup metrics are written to the Node Exporter textfile directory by the backup scripts and are scraped by the existing Collector Prometheus receiver. Their source names include:
- `retailflow_backup_job_status`
- `retailflow_backup_chain_validation_status`
- `retailflow_backup_manifest_validation_status`
- `retailflow_backup_offsite_upload_status`
- `retailflow_backup_pending_offsite_count`
- `retailflow_backup_last_full_success_timestamp_seconds`

## Activation procedure

1. Select and provision an external Prometheus-compatible evaluator or translate each expression into the SIEM's native alert language.
2. Configure ingestion of both application OTLP metrics and the backup metrics collected by the existing Collector.
3. Inspect the metric catalogue and labels in the live backend. Confirm each rule expression against observed series; update mapping where the backend differs.
4. Load `alert-rules.yaml` through the evaluator's `rule_files` configuration (or its equivalent).
5. Validate the file with `promtool check rules deploy/monitoring/alert-rules.yaml` when using Prometheus.
6. Configure Alertmanager or the SIEM notification layer with owning team, severity routing, grouping, inhibition, silences, and escalation.
7. Run controlled Staging tests for each critical/warning rule, validate notification delivery, and record the incident drill.
8. Only then update the operational readiness record to state that alerts are active.

The current thresholds are initial defaults. Tune them using Staging baselines, request volume, backup schedules, and the agreed RPO/RTO. The full-backup freshness rule intentionally preserves the `database` label and evaluates each database independently; it must not aggregate with `max()`, which could hide a stale database behind another database's recent backup. The 5xx expression requires the request-duration metric/labels above and a minimum traffic guard to avoid noise during low traffic.

## Security constraints

- Never use email, user ID, store ID, message ID, password hash, raw URL/query, token, cookie, or exception text as metric labels or alert annotations.
- Preserve low-cardinality labels such as `task`, `stage`, `reason_class`, `type`, and `database`.
- Password screening is fail-closed. A HIBP outage must not be resolved by disabling screening without a reviewed security decision.
- Backup chain or manifest integrity failures must block destructive retention operations until the cause is understood.

## Official references

- Prometheus alerting rules: https://prometheus.io/docs/prometheus/latest/configuration/alerting_rules/
- Prometheus rule syntax validation: https://prometheus.io/docs/prometheus/latest/configuration/recording_rules/#syntax-checking-rules
- OpenTelemetry .NET metrics API: https://opentelemetry.io/docs/languages/dotnet/metrics/
- Microsoft .NET HTTP resilience: https://learn.microsoft.com/en-us/dotnet/core/resilience/http-resilience
