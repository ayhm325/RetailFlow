# RetailFlow Production Deployment & Recovery Guide (`GAP-011`)

## 1. Topology Overview

`deploy/docker-compose.prod.yml` defines a hardened, TLS-enforced production stack:
- **`retailflow-api`**: ASP.NET Core 10 Product Host (`Production` environment, `read_only` root filesystem, `no-new-privileges`, TLS Kestrel certificate, X.509 DataProtection key encryption at rest).
- **`sqlserver`**: SQL Server 2022 with `Encrypt=True;TrustServerCertificate=False`.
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

## 3. Backup & Restore Drill Procedure

1. **Database Backup:**
   ```bash
   docker compose -f deploy/docker-compose.prod.yml exec sqlserver /opt/mssql-tools18/bin/sqlcmd \
     -S localhost -U sa -P "$SQL_SA_PASSWORD" -No \
     -Q "BACKUP DATABASE [RetailFlowProduct] TO DISK = '/var/opt/mssql/backup/RetailFlowProduct_$(date +%F).bak' WITH CHECKSUM, INIT;"
   ```
2. **DataProtection Certificate Backup:** Store `dataprotection.pfx` and its passphrase in an offline HSM/Key Vault (required to decrypt persisted `DataProtectionKeys` and `SqlSessionTicketStore` sessions after restore).
3. **Restore Verification:** Restore the `.bak` file into an isolated staging SQL instance with `RESTORE VERIFYONLY` + `RESTORE DATABASE`, boot `retailflow-api` against it with `dataprotection.pfx`, and verify `/health/ready` and existing session decryption.
