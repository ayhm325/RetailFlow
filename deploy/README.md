# RetailFlow Production Deployment & Recovery Guide (`GAP-011`)

## 1. Topology Overview

`deploy/docker-compose.prod.yml` defines a hardened, TLS-enforced production stack:
- **`retailflow-api`**: ASP.NET Core 10 Product Host (`Production` environment, `read_only` root filesystem, `no-new-privileges`, TLS Kestrel certificate, X.509 DataProtection key encryption at rest).
- **`sqlserver`**: SQL Server 2022 with `Encrypt=True;TrustServerCertificate=False`.
- **`redis`**: Redis 8 with `requirepass` and AOF persistence for distributed rate limiting (`RateLimiting__UseRedis=true`).
- **`otel-collector`**: OpenTelemetry Collector sidecar receiving OTLP traces and security metrics (`RetailFlow.Api` / `RetailFlow.Security`).

## 2. Pre-Launch Checklist

1. Copy `deploy/.env.example` to `deploy/.env` (outside Git) and populate all secrets using a CSPRNG.
2. Place `tls.pfx` and `dataprotection.pfx` in `deploy/certs/` with restricted host permissions (`0400`).
3. Apply EF Core migrations before starting traffic:
   `dotnet ef database update --project src/RetailFlow.Infrastructure --startup-project src/RetailFlow.Api`
4. Verify `/health/live` and `/health/ready` return `200 OK`.

## 3. Backup & Restore Drill Procedure

1. **Database Backup:**
   ```bash
   docker compose -f deploy/docker-compose.prod.yml exec sqlserver /opt/mssql-tools18/bin/sqlcmd \
     -S localhost -U sa -P "$SQL_SA_PASSWORD" -No \
     -Q "BACKUP DATABASE [RetailFlowProduct] TO DISK = '/var/opt/mssql/backup/RetailFlowProduct_$(date +%F).bak' WITH CHECKSUM, INIT;"
   ```
2. **DataProtection Certificate Backup:** Store `dataprotection.pfx` and its passphrase in an offline HSM/Key Vault (required to decrypt persisted `DataProtectionKeys` and `SqlSessionTicketStore` sessions after restore).
3. **Restore Verification:** Restore the `.bak` file into an isolated staging SQL instance with `RESTORE VERIFYONLY` + `RESTORE DATABASE`, boot `retailflow-api` against it with `dataprotection.pfx`, and verify `/health/ready` and existing session decryption.
