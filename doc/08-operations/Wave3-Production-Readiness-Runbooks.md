# RetailFlow — Wave 3 Operational & Infrastructure Runbooks (`GAP-004`, `GAP-009`, `GAP-011`, `GAP-015`, `GAP-018`)

**Last Updated:** `2026-12-04` | **Branch:** `feature/wp-b-supply-chain` | **HEAD:** `1a20b7a6d95e46837a7afdd270742c3213be1dcd`

> **Governance Note:** These runbooks define the exact operational, SQL, Redis, certificate, SMTP, observability, and load-testing gates required before any production deployment (`Not Ready for Production` until executed and evidenced in a production-representative environment).

---

## 1. `GAP-015` — OTLP / SIEM Integration & Health/Correlation Reality
- **Implemented Today:**
  - `RetailFlowTelemetry` (`src/RetailFlow.Api/Hosting/RetailFlowTelemetry.cs`) exposes `ActivitySource` (`"RetailFlow.Api"`) and `Meter` (`"RetailFlow.Security"`) with `RedactValue` masking sensitive fields.
  - `CorrelationIdMiddleware` propagates/validates `X-Correlation-ID` and enriches `ILogger` scopes with `CorrelationId` and `TraceId`.
  - Structured audit loggers emit events under `RetailFlow.Audit.Auth`, `RetailFlow.Audit.Platform`, `RetailFlow.Audit.Merchant`, and `RetailFlow.Audit.Security`.
  - Readiness checks (`/health/ready`, `/health/ready/details`) include `DatabaseReadinessHealthCheck` (`CanConnectAsync` + `GetPendingMigrationsAsync` -> `Degraded` on pending migrations) and `EmailOutboxHealthCheck` (`Degraded` when `Pending` > 15 min or `DeadLettered` > 0).
- **Production Gate:** Add OpenTelemetry OTLP exporter package (`OpenTelemetry.Exporter.OpenTelemetryProtocol`) with `--locked-mode` lockfile update, configure `OTEL_EXPORTER_OTLP_ENDPOINT` + TLS + SIEM retention/alerting rules, and verify delivery to the target SIEM.

## 2. `GAP-018` — Bounded Load & Performance Baseline (`scripts/perf/retailflow-load-baseline.ps1`)
- **Workloads:** Anonymous catalog reads, authenticated customer checkout, merchant fulfillment/retry, concurrent inventory updates.
- **Safety Limits:** Isolated staging environment only; `MaxConcurrency <= 50`, `MaxDurationSeconds <= 300`, stop immediately on `5xx > 1%` or SQL deadlock spike; clean up test stores after run.
- **Metrics Required:** Throughput (req/s), `p50`/`p95`/`p99` latency, error rate, SQL CPU, connection pool saturation, GC/ThreadPool.

## 3. `GAP-004` — Production Data Protection X.509 Certificate & Distributed Redis Rate Limiting
- **Data Protection Certificate:** Issue a dedicated X.509 certificate (RSA >= 2048-bit) independent of SQL TDE/TLS keys; grant private key read ACL **only** to the RetailFlow App Identity. Configure `DataProtection:CertificatePath` / `CertificatePassword` / `CertificateThumbprint` (`DataProtection:RequireCertificateInProduction` defaults to `true` and fails closed on startup) and use `DataProtection:PreviousCertificates` for rotation.
- **Distributed Redis Rate Limiting (`RedisAccountRateLimiter`):** Implemented in `src/RetailFlow.Infrastructure/Identity/RedisAccountRateLimiter.cs` and selected by default outside `Development` in `DependencyInjection.cs` (unless `RateLimiting:UseRedis=false`). Because `RedisAccountRateLimiter` **fails closed** (`RateLimitServiceUnavailableException`) when Redis is disconnected, and live Redis is unavailable locally, Production/Staging must provision managed Redis with TLS, configure `RateLimiting:RedisConnectionString` (or `ConnectionStrings:Redis`) + shared `RateLimiting:HmacKeyBase64`, and verify multi-instance enforcement.
- **Verification Gate:** Multi-instance protect/unprotect drill + certificate rotation drill + live Redis rate-limit verification.

## 4. `GAP-009` — Commercial SMTP, Email Outbox & MFA/Passkeys
- **Implemented Today:** `EmailOutboxProcessor`, `EmailOutboxBackgroundService`, `EmailOutboxRetentionBackgroundService`, `EmailOutboxHealthCheck`, and `SmtpEmailSender` (`Email:RequireConfiguredInProduction = true`, `Email:EnableSsl = true`, `Email:PublicBaseUrl` HTTPS) are implemented and validated on startup.
- **SMTP (`D-06`):** Provision managed HTTPS API / `MailKit` SMTP provider (`SES` / `SendGrid` / `ACS`) with SPF/DKIM/DMARC and bounce/suppression webhooks; never hardcode secrets; monitor `/health/ready/details` `email_outbox` (`stalePendingCount`, `deadLetterCount`).
- **Lifecycle (`D-03` / `D-05`):** Set Product Owner rollout date for `RequireConfirmedEmail = true` legacy-user migration, and complete `IUserPasskeyStore` `.NET 10` PoC for `PlatformAdmin`.

## 5. `GAP-011` — SQL Server 2022 Production Security & Restore Drill (`scripts/sql/least-privilege-roles.sql`)
- **Least Privilege:** Separate `RetailFlowRuntimeRole` (no `db_owner`, `SELECT/INSERT/UPDATE/DELETE/EXECUTE` on `dbo` only), `RetailFlowMigrationRole`, and `RetailFlowBackupRole`.
- **Transport & Storage:** Enforce `Encrypt=Mandatory;TrustServerCertificate=False` with CA-signed cert, enable `TDE` with backed-up master key/certificate, enable `SQL Server Audit`, and execute an isolated **Backup + Restore Drill** measuring `RPO`/`RTO`.
