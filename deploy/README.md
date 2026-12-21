# RetailFlow Production Deployment & Recovery Guide (`GAP-011`)

## 1. Topology Overview

`deploy/docker-compose.prod.yml` defines a hardened, TLS-enforced production stack (see [`doc/08-operations/Production-HTTPS-Deployment-Guide.md`](../doc/08-operations/Production-HTTPS-Deployment-Guide.md) for the full HTTPS/TLS deployment guide, certificate lifecycle runbook, and DuckDNS instructions):
- **`nginx`**: Reverse proxy and TLS 1.2/1.3 termination (`nginx:1.30.9-alpine`) publishing ports `80`/`443` only, handling ACME HTTP-01 bootstrap and challenges, redirecting HTTP to HTTPS, emitting a single authoritative `Strict-Transport-Security: max-age=31536000` header, and reloading safely via a certificate SHA-256 watcher (no Docker socket mount).
- **`certbot`**: Automated Let's Encrypt HTTP-01 renewal loop (`certbot/certbot:v5.12.1`) running every 12h with persistent certificate, webroot, and status volumes.
- **`retailflow-api`**: ASP.NET Core 10 Product Host (`Production` environment, private HTTP port `8080` behind Nginx, `HttpsRedirection__Enabled=false`, explicit `ForwardedHeaders__KnownProxies__0=172.28.0.10`, `read_only` root filesystem, `no-new-privileges`, `cap_drop: ALL`, X.509 DataProtection key encryption at rest).
- **`sqlserver`**: SQL Server 2022 with `Encrypt=True;TrustServerCertificate=False` and `RECOVERY FULL` (`deploy/sql/init-least-privilege.sql`).
- **`sql-backup`**: Automated backup scheduler sidecar (`scripts/ops/backup-scheduler.sh`, `scripts/ops/backup-sql.sh`, `scripts/ops/retention-sql.sh`) executing `FULL` (daily), `DIFF` (every 6h), and `LOG` (every 15m) backups with `CHECKSUM`, `COMPRESSION`, `RESTORE VERIFYONLY`, `msdb.dbo.backupset` LSN metadata manifests, durable scheduler state (`schedule_state.env`), exponential-backoff off-site retries without duplicate backups, chain-safe retention, and atomic Prometheus textfile metrics (`/var/opt/mssql/backup/metrics/*.prom`).
- **`backup-metrics-exporter`**: `prom/node-exporter:v1.9.1` (`--collector.textfile`) exposing backup/chain/offsite metrics internally on `retailflow-net:9100` (no public host port), scraped by `otel-collector`'s `prometheus` receiver into the OTLP/SIEM `metrics` pipeline (`deploy/otel-collector-config.yaml`).
- **External Managed Redis**: `deploy/docker-compose.prod.yml` does not run an in-stack plaintext Redis container; it requires an external managed Redis endpoint with TLS (`ssl=true`) and a dedicated ACL user (not `default`) supplied via `REDIS_CONNECTION_STRING` (`RateLimiting__UseRedis=true`).
- **`otel-collector`**: OpenTelemetry Collector sidecar receiving OTLP traces, metrics, and security audit logs and forwarding them to an HTTPS SIEM endpoint (`OTEL_SIEM_ENDPOINT`, `OTEL_SIEM_TOKEN`).

## 2. Pre-Launch & Least-Privilege SQL Identity Lifecycle (`WP-SEC-02`)

1. Copy `deploy/.env.example` to `deploy/.env` (outside Git) and populate all secrets using a CSPRNG.
2. Provision least-privilege SQL Server identities using `deploy/sql/init-least-privilege.sql` (as DBA/`sa` one time):
   - **`retailflow_app` (`SQL_RUNTIME_USER` / `SQL_RUNTIME_PASSWORD`)**: Runtime identity used by `retailflow-api` (`SELECT, INSERT, UPDATE, DELETE` on `dbo` only; DDL explicitly denied). Never use `sa` in `RETAILFLOW_CONNECTION`.
   - **`retailflow_migrator`**: Out-of-band migration identity (`db_ddladmin` + `db_datareader` + `db_datawriter`), used only during deployment and never passed to `retailflow-api`.
   - **`retailflow_backup`**: Backup operator identity (`db_backupoperator`).
3. Place `tls.pfx` and `dataprotection.pfx` in `deploy/certs/` with restricted host permissions (`0400`). If SQL Server uses a private/internal CA certificate (`TrustServerCertificate=False`), also mount the CA certificate and set `SSL_CERT_FILE` on `retailflow-api` so `.NET`/OpenSSL trusts the SQL TLS chain.
4. On a fresh empty database with no `PlatformAdmin`, provide `PlatformAdmin__SeedEmail` and `PlatformAdmin__SeedPassword` out-of-band for initial bootstrap, then remove them after enrollment.
5. Apply EF Core migrations using **`retailflow_migrator`** before starting traffic:
   `dotnet ef database update --project src/RetailFlow.Infrastructure --startup-project src/RetailFlow.Api --connection "Server=...;Database=RetailFlowProduct;User Id=retailflow_migrator;Password=...;Encrypt=True;TrustServerCertificate=False"`
6. Verify `/health/live` and `/health/ready` return `200 OK`.

## 3. Automated Backup & Restore Drill Procedure

1. **Automated Schedule (`sql-backup` sidecar):**
   - `FULL`: every `86400s` (24h), retained `BACKUP_RETENTION_DAYS` (default 14 days).
   - `DIFF`: every `21600s` (6h), retained `BACKUP_RETENTION_DAYS`.
   - `LOG`: every `900s` (15m), retained `BACKUP_LOG_RETENTION_DAYS` (default 7 days).
   - Every backup runs `WITH CHECKSUM, COMPRESSION, INIT` followed by `RESTORE VERIFYONLY ... WITH CHECKSUM`.
   - **Off-site & Encryption Gates:** Set `BACKUP_OFFSITE_COMMAND` + `REQUIRE_OFFSITE_BACKUP=true` and `BACKUP_CERT_NAME` + `REQUIRE_BACKUP_ENCRYPTION=true` in production `.env`; missing or failing off-site upload fails the backup job (`exit != 0`) and records `retailflow_backup_job_status = 0`.
2. **DataProtection Certificate Backup:** Store `dataprotection.pfx`, all `PreviousCertificates`, and their passphrases in an offline HSM/Key Vault (required to decrypt persisted `DataProtectionKeys` and `SqlSessionTicketStore` sessions after restore).
3. **Automated Isolated Restore Drill:** Run `scripts/ops/Invoke-SqlRestoreDrill.ps1` against a non-production SQL Server instance to verify the `FULL -> DIFF -> LOG` restore chain, schema (`__EFMigrationsHistory`), and data integrity, or manually execute `RESTORE VERIFYONLY` + `RESTORE DATABASE ... WITH NORECOVERY/RECOVERY` and boot `retailflow-api` with `dataprotection.pfx` to verify `/health/ready` and session decryption.
