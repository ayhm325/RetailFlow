# RetailFlow — Wave 3 Operational & Infrastructure Runbooks (`GAP-004`, `GAP-009`, `GAP-011`, `GAP-015`, `GAP-018`)

> **Governance Note:** These runbooks define the exact operational, SQL, certificate, SMTP, observability, and load-testing gates required before any production deployment (`Not Ready for Production` until executed and evidenced in a production-representative environment).

---

## 1. `GAP-015` — OTLP / SIEM Integration
- **Built-in Instrumentation:** `RetailFlowTelemetry` (`src/RetailFlow.Api/Hosting/RetailFlowTelemetry.cs`) exposes `ActivitySource` (`"RetailFlow.Api"`) and `Meter` (`"RetailFlow.Security"`) with `RedactValue` masking `password`, `token`, `secret`, `cookie`, `authorization`, `connectionstring`, `note`, `email`, `code`, `recoverycode`.
- **Production Gate:** Add OpenTelemetry OTLP exporter package (`OpenTelemetry.Exporter.OpenTelemetryProtocol`) with `--locked-mode` lockfile update, configure `OTEL_EXPORTER_OTLP_ENDPOINT` + TLS + SIEM retention/alerting rules, and verify delivery to the target SIEM.

## 2. `GAP-018` — Bounded Load & Performance Baseline (`scripts/perf/retailflow-load-baseline.ps1`)
- **Workloads:** Anonymous catalog reads, authenticated customer checkout, merchant fulfillment/retry, concurrent inventory updates.
- **Safety Limits:** Isolated staging environment only; `MaxConcurrency <= 50`, `MaxDurationSeconds <= 300`, stop immediately on `5xx > 1%` or SQL deadlock spike; clean up test stores after run.
- **Metrics Required:** Throughput (req/s), `p50`/`p95`/`p99` latency, error rate, SQL CPU, connection pool saturation, GC/ThreadPool.

## 3. `GAP-004` — Production Data Protection X.509 Certificate
- **Provisioning:** Issue a dedicated X.509 certificate (RSA >= 2048-bit) independent of SQL TDE/TLS keys; grant private key read ACL **only** to the RetailFlow App Identity.
- **Configuration:** Set `DataProtection:CertificateThumbprint` (or PFX path via secret store) + `DataProtection:ApplicationDiscriminator`.
- **Verification Gate:** Multi-instance protect/unprotect drill + rotation drill proving old payloads remain decryptable during key-ring overlap.

## 4. `GAP-009` — Commercial SMTP, Email Confirmation & MFA/Passkeys
- **SMTP (`D-06`):** Provision managed HTTPS API / `MailKit` SMTP provider (`SES` / `SendGrid` / `ACS`) behind `IRetailFlowEmailSender` with SPF/DKIM/DMARC and bounce/suppression webhooks; never hardcode secrets.
- **Lifecycle (`D-03` / `D-05`):** Set Product Owner rollout date for `RequireConfirmedEmail = true`, run legacy-user migration, and complete `IUserPasskeyStore` `.NET 10` PoC for `PlatformAdmin`.

## 5. `GAP-011` — SQL Server 2022 Production Security & Restore Drill (`scripts/sql/least-privilege-roles.sql`)
- **Least Privilege:** Separate `RetailFlowRuntimeRole` (no `db_owner`, `SELECT/INSERT/UPDATE/DELETE/EXECUTE` on `dbo` only), `RetailFlowMigrationRole`, and `RetailFlowBackupRole`.
- **Transport & Storage:** Enforce `Encrypt=Mandatory;TrustServerCertificate=False` with CA-signed cert, enable `TDE` with backed-up master key/certificate, enable `SQL Server Audit`, and execute an isolated **Backup + Restore Drill** measuring `RPO`/`RTO`.
