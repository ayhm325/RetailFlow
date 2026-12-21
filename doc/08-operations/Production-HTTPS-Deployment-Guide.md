# RetailFlow — Production HTTPS/TLS Deployment Guide & Runbook

**Status:** Derived NGINX/Certbot images, SQL Server startup and application integration, Node Exporter source build, container vulnerability gate, and PR-only security checks are verified only when the matching GitHub Actions run at the recorded commit completes successfully. External VPS/DNS/PKI provisioning remains a separate production operation.
**Last updated:** `2026-12-21`

> This guide documents only what is implemented in the repository (`deploy/docker-compose.prod.yml`, `deploy/nginx/`, `scripts/ops/init-letsencrypt.sh`, `scripts/ops/certbot-renew-loop.sh`, `scripts/ops/duckdns-update.sh`, and `src/RetailFlow.Api/Hosting/ProductHostExtensions.cs`). A generated Nginx configuration is **not** proof of a publicly trusted TLS certificate.

---

## A. Production HTTPS Deployment Guide

### 1. Architecture Summary

RetailFlow uses a **same-origin hosting model** (`ADR-007`, `ADR-FE-001`): `RetailFlow.Api` serves both `/api/*` and the built React SPA assets from `/app/wwwroot`.

- **Edge layer (`retailflow-nginx`):** Derived from the digest-pinned NGINX 1.30.9 Alpine base with security updates applied at build. Public ports `80` and `443` only. Terminates TLS 1.2/1.3, serves ACME HTTP-01 challenges from `/var/www/certbot`, redirects all other HTTP traffic to `https://${PUBLIC_HOSTNAME}$request_uri`, sets `Strict-Transport-Security: max-age=31536000` (no `includeSubDomains`, no `preload`), and proxies to `http://retailflow-api:8080` over a fixed-subnet bridge network (`edge-net`, `172.28.0.0/24`).
- **Certificate lifecycle (`retailflow-certbot`):** Derived from the digest-pinned Certbot 5.12.1 base with OS and setuptools updates; stale upstream SBOM records for superseded setuptools are removed. Automated HTTP-01 webroot renewal every 12 hours via `scripts/ops/certbot-renew-loop.sh`. **Zero `/var/run/docker.sock` mounts.** Nginx detects renewed certificates via its internal SHA-256 watcher (`deploy/nginx/docker-entrypoint-wrapper.sh`), runs `nginx -t`, and reloads only if valid.
- **Application (`retailflow-api`):** Listens on private HTTP port `8080` (`ASPNETCORE_URLS=http://+:8080`, `HttpsRedirection__Enabled=false`), trusts `X-Forwarded-For` and `X-Forwarded-Proto` **exclusively** from Nginx's static IP (`172.28.0.10`), and enforces `__Host-` `Secure` `HttpOnly` cookies, strict nonce CSP, path-specific `Referrer-Policy`, and `AllowedHosts` filtering.
- **Data plane (`sqlserver`, `backup-metrics-exporter`):** Strictly isolated on `retailflow-net` (`internal: true`) with **no public ports** and **no outbound internet access**.
- **Redis:** External managed Redis with TLS (`ssl=true`) and a named ACL user (`REDIS_CONNECTION_STRING`).

### 2. Prerequisites (VPS & OS)

- **OS & Architecture:** Ubuntu 24.04 LTS x86-64 (`linux/amd64`). **Do not deploy SQL Server 2022 to ARM64**; `sqlserver` and `sql-backup` pin `platform: linux/amd64`.
- **Software:** Docker Engine + Docker Compose v2 plugin.
- **Firewall (UFW / Cloud Security Group):**
  - Allow inbound `80/tcp` (ACME HTTP-01 challenge + HTTP→HTTPS redirect).
  - Allow inbound `443/tcp` (HTTPS).
  - Restrict inbound `22/tcp` (SSH) to administrator IPs only.
  - Block inbound `1433`, `6379`, `6380`, `8080`, `8443`, `9100`, `4317`, and `4318`.

### 3. Free Hostname / Dynamic DNS (DuckDNS)

1. Register an available subdomain at DuckDNS (do not assume a specific name is available).
2. Store credentials in a root-only file outside Git (e.g., `/etc/retailflow/duckdns.env`, `chmod 600`):
   ```env
   DUCKDNS_SUBDOMAIN=your-subdomain
   DUCKDNS_TOKEN=CHANGE_ME_DUCKDNS_TOKEN
   ```
3. Run the updater (passes token via `curl --config -` stdin so it never appears in process arguments or logs):
   ```bash
   DUCKDNS_ENV_FILE=/etc/retailflow/duckdns.env bash scripts/ops/duckdns-update.sh
   ```
4. Verify DNS propagation before issuing certificates:
   ```bash
   dig +short your-subdomain.duckdns.org A
   ```

### 4. Environment Configuration & Certificate Bootstrap

1. Copy `deploy/.env.example` to `deploy/.env` (`chmod 600 deploy/.env`) and replace **every** placeholder with CSPRNG-generated secrets.
2. Mount the Data Protection X.509 certificate (`deploy/certs/dataprotection.pfx`, `chmod 0400`).
3. Apply EF Core migrations using the out-of-band `retailflow_migrator` SQL login (never `sa` or `retailflow_app`).
4. Start the stack (`nginx` automatically enters **ACME HTTP-01 bootstrap mode** on port 80 when no certificate exists — returning `503` on non-ACME routes rather than serving HTTP or crashing):
   ```bash
   docker compose --env-file deploy/.env -f deploy/docker-compose.prod.yml up -d --build
   ```
5. Validate ACME issuance with Let's Encrypt **staging dry-run** first (never writes a staging certificate into the production `certbot-certs` volume):
   ```bash
   bash scripts/ops/init-letsencrypt.sh --staging --dry-run
   ```
   *(Direct `--staging` without `--dry-run` is intentionally rejected by `init-letsencrypt.sh` to prevent contaminating production certificate storage.)*
6. Issue the publicly trusted certificate and switch Nginx to HTTPS mode:
   ```bash
   bash scripts/ops/init-letsencrypt.sh
   ```

### 5. HTTPS Verification Checklist

Run against the real public hostname after bootstrap:
- `curl -I http://<PUBLIC_HOSTNAME>/` → `301 Moved Permanently` to `https://<PUBLIC_HOSTNAME>/`
- `curl -sI https://<PUBLIC_HOSTNAME>/health/live` → `200 OK` with `Strict-Transport-Security: max-age=31536000`
- `openssl s_client -connect <PUBLIC_HOSTNAME>:443 -servername <PUBLIC_HOSTNAME> </dev/null` → valid Let's Encrypt chain, TLS 1.2/1.3
- Verify `https://www.ssllabs.com/ssltest/analyze.html?d=<PUBLIC_HOSTNAME>`
- Verify login, `__Host-RetailFlow.Session` cookie (`Secure`, `HttpOnly`, `SameSite=Lax`, `Path=/`), and zero Mixed Content in browser DevTools
- Confirm `1433`, `6380`, `8080`, `9100` are **not** reachable from outside the VPS.

---

## B. TLS Certificate Lifecycle Runbook

| Aspect | Detail |
|---|---|
| Initial issuance | `scripts/ops/init-letsencrypt.sh` (HTTP-01 webroot) |
| Certificate storage | Docker volume `certbot-certs` mounted at `/etc/letsencrypt` (`ro` in Nginx, `rw` in Certbot) |
| Renewal schedule | Every `43200s` (12h) inside `certbot` container via `scripts/ops/certbot-renew-loop.sh` |
| Nginx reload | Internal SHA-256 watcher checks every `NGINX_CERT_CHECK_INTERVAL_SECONDS` (default `3600s`), validates with `nginx -t`, and reloads only on change |
| Renewal dry-run | `docker compose --env-file deploy/.env -f deploy/docker-compose.prod.yml run --rm --entrypoint certbot certbot renew --webroot -w /var/www/certbot --dry-run` |
| Status & monitoring | Check volume `certbot-status` → `/var/lib/letsencrypt/status/renewal-status.env` (`LAST_ATTEMPT_UTC`, `RENEWAL_STATUS`, `LAST_EXIT_CODE`, `CONSECUTIVE_FAILURES`) and `docker compose logs certbot` |
| Recovery on failure | Verify port `80` is reachable, DNS A record matches VPS IP, inspect `docker compose logs certbot`, run dry-run above, then rerun `scripts/ops/init-letsencrypt.sh` if expired |
| Backup & rotation | Back up `certbot-certs` volume (`tar`) offline with restricted permissions; never commit certificates or private keys to Git. If switching hostnames, update `PUBLIC_HOSTNAME`, `RETAILFLOW_ALLOWED_HOSTS`, `EMAIL_PUBLIC_BASE_URL`, and rerun `init-letsencrypt.sh` |

---

## C. Production Environment Configuration Guide

All variables are templated in [`deploy/.env.example`](../../deploy/.env.example):

- **TLS / Proxy / DNS:** `PUBLIC_HOSTNAME`, `RETAILFLOW_ALLOWED_HOSTS`, `CERTBOT_EMAIL`, `CERTBOT_RENEW_INTERVAL_SECONDS`, `NGINX_CERT_CHECK_INTERVAL_SECONDS`, `DUCKDNS_SUBDOMAIN`, `DUCKDNS_TOKEN`
- **Database & Backup:** `SQL_SA_PASSWORD`, `SQL_RUNTIME_USER`, `SQL_RUNTIME_PASSWORD`, `SQL_BACKUP_USER`, `SQL_BACKUP_PASSWORD`, `BACKUP_FULL_INTERVAL_SECONDS`, `BACKUP_DIFF_INTERVAL_SECONDS`, `BACKUP_LOG_INTERVAL_SECONDS`, `BACKUP_RETENTION_DAYS`, `BACKUP_LOG_RETENTION_DAYS`, `BACKUP_CERT_NAME`, `REQUIRE_BACKUP_ENCRYPTION`, `BACKUP_OFFSITE_COMMAND`, `REQUIRE_OFFSITE_BACKUP`
- **Redis:** `REDIS_CONNECTION_STRING` (TLS + named ACL user required outside Development)
- **Data Protection & HMAC:** `DP_CERT_PASSWORD`, `RATE_LIMIT_PARTITION_KEY_BASE64`, `EMAIL_COOLDOWN_KEY_BASE64`
- **Email & Observability:** `BREVO_API_KEY`, `BREVO_WEBHOOK_SECRET`, `EMAIL_PUBLIC_BASE_URL`, `EMAIL_FROM_ADDRESS`, `EMAIL_FROM_NAME`, `OTEL_SIEM_ENDPOINT`, `OTEL_SIEM_TOKEN`

---

## D. Security Decisions & Known Limitations

1. **TLS termination at Nginx:** Keeps certificate lifecycle decoupled from .NET while preserving portability to managed load balancers/PaaS (only `ForwardedHeaders:KnownProxies` / `KnownNetworks` and `HttpsRedirection:Enabled` need adjustment).
2. **Trusted proxy boundary:** `ForwardedHeaders:Enabled` is strictly paired with `ForwardedHeaders:KnownProxies:0=172.28.0.10` (Nginx's fixed IP on `edge-net`). `ASPNETCORE_FORWARDEDHEADERS_ENABLED` and `FORWARDEDHEADERS_ENABLED` remain **rejected** outside Development.
3. **HSTS policy:** Single authoritative `Strict-Transport-Security: max-age=31536000` header emitted by Nginx on TLS responses (`proxy_hide_header` removes duplicate upstream header). `includeSubDomains` and `preload` are intentionally **omitted** until all subdomains are verified HTTPS-only.
4. **CSP & Referrer-Policy preservation:** Nginx does **not** overwrite upstream `Content-Security-Policy` or `Referrer-Policy` headers so ASP.NET Core's per-request CSP nonce and path-specific `no-referrer` on recovery routes remain intact.
5. **No WebSocket/SignalR config:** RetailFlow currently has no SignalR or WebSocket endpoints; upgrade headers are intentionally omitted to minimize attack surface.
6. **Gzip disabled on dynamic proxied responses:** `gzip off;` avoids BREACH-class compression side channels on authenticated responses.
7. **Upload limit alignment (`client_max_body_size 1m`):** RetailFlow has no `IFormFile`/`multipart/form-data` upload endpoints (`products/export` is a JSON-filtered CSV download). The `1m` edge limit matches `ProductHostExtensions.DefaultMaxRequestBodyBytes` (`1_048_576` bytes).
8. **Immutable image inputs and derived runtimes:** All external production images and Dockerfile base images are pinned by immutable SHA-256 digest. NGINX and Certbot are derived from pinned official bases with security updates at build time. SQL Server uses a pinned Microsoft CU28+GDR base with targeted Ubuntu updates and optional Extensibility removed. Node Exporter is built from its verified signed v1.13.1 upstream commit using Go 1.27.5 and `golang.org/x/net` v0.65.0.
9. **Remaining external limitations:** Real VPS provisioning, public IP, domain selection, DNS credentials, firewall configuration, live Let's Encrypt certificate issuance, managed Redis TLS endpoint, Brevo credentials, Data Protection `.pfx`, and SSL Labs grading cannot be executed from this repository alone.
10. **Official references:**
    - ASP.NET Core Proxy & Load Balancer: https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer
    - ASP.NET Core HTTPS Enforcement: https://learn.microsoft.com/en-us/aspnet/core/security/enforcing-ssl
    - Let's Encrypt Docs: https://letsencrypt.org/docs/
    - Certbot Instructions: https://certbot.eff.org/instructions
    - Nginx Documentation: https://nginx.org/en/docs/
    - Docker Compose Production Guidance: https://docs.docker.com/compose/how-tos/production/
    - OWASP TLS Cheat Sheet: https://cheatsheetseries.owasp.org/cheatsheets/Transport_Layer_Security_Cheat_Sheet.html
    - OWASP Secure Headers Project: https://owasp.org/www-project-secure-headers/

---

## E. Container Image Supply Chain & SQL Server TLS Policy

### 1. Container Image Policy & Verified Digests
- **Automated update proposals:** [`.github/dependabot.yml`](../../.github/dependabot.yml) monitors GitHub Actions, root Dockerfile bases, Dockerfiles under `/deploy`, Docker Compose under `/deploy`, NuGet, and npm weekly. Updates are proposals only and are never auto-deployed. GitHub activates this configuration only after the file is merged into the repository's default branch (`main`).
- **Vulnerability scanning:** The `container-image-security-scan` CI job derives images from `docker compose config --images`, builds all first-party API, NGINX, Certbot, SQL Server, and Node Exporter images, pulls external images by immutable `@sha256` digest, verifies registry `.RepoDigests` identity, and scans exported archives (`docker save` + Trivy `--input`; **no `/var/run/docker.sock` mount**). NGINX and Certbot derive from digest-pinned official bases and update Alpine packages; Certbot upgrades setuptools to `84.2.1` and removes only its stale upstream pip SBOM record for the superseded `70.3.0` distribution. SQL Server derives from the pinned Microsoft CU28-GDR1 image, updates Ubuntu glibc to the fixed package release, and removes the optional external-script Launchpad executables; SQL readiness tests assert `external scripts enabled` remains disabled. Node Exporter is rebuilt from the signed upstream v1.13.1 commit with Go `1.27.5`; the module graph is checked for `golang.org/x/net v0.65.0`. Trivy (`ghcr.io/aquasecurity/trivy:0.77.0` pinned by digest) scans once per image with a shared cache; archived JSON retains all severities and unfixed findings. The release gate blocks HIGH/CRITICAL findings when Trivy supplies a fixed version. Reports and `scan-status.json` are uploaded even on failure. External managed production Redis is audited via provider TLS/ACL configuration; CI Redis uses an immutable GHCR digest in `scripts/ci-start-redis-tls.sh`.
- **Verified production digests (registry-verified Dec 21, 2026):**
  - NGINX base: `nginx:1.30.9-alpine@sha256:83cc137be6094da4a311e2882a048eb15d463ff06250f4c05dd611d27468bdce` (`deploy/Dockerfile.nginx`; OS packages upgraded at build)
  - Certbot base: `certbot/certbot:v5.12.1@sha256:413b8d8eecba42541b89c2e0fa9bcc858ac110447371a7f4fd79b789283344dc` (`deploy/Dockerfile.certbot`; OS packages and setuptools patched at build)
  - SQL Server base: `mcr.microsoft.com/mssql/server:2022-CU28-GDR1-ubuntu-22.04@sha256:aa8b3d8c1fcfbc2613c30c9f47df4cdb83cca7d1af3793809be23d9268dc8aff` (Microsoft Artifact Registry digest; hardened by `deploy/Dockerfile.sqlserver`).
  - `otel/opentelemetry-collector-contrib:0.167.0@sha256:f563e1c93442c64c14b6922c9ec92ef611b74af509987e17014e685d64f2b8d0`
  - Node Exporter source: signed upstream tag `v1.13.1`, verified commit `0192dd896337e6eeb5935024cd5d8aec431caf3a`; builder `golang:1.27.5-alpine3.25@sha256:cf40e1b34de12ac6ed54971f02603801f1ae6071e4cf469d34af8b5f7ac5be3b`.
  - Trivy scanner: `ghcr.io/aquasecurity/trivy:0.77.0@sha256:6c905f47039ccead7e05e9c452b9a880e02d5a410d7eb6b70fa71fd9f7f54a36`
  - `Dockerfile` bases: `node:22-alpine@sha256:83d923b3c7447fd998cbada9d918d67f64efc7375a104f4ce681f0e8cd496400`, `mcr.microsoft.com/dotnet/sdk:10.0@sha256:75e4e163eab3277548a21815b44d3ac4aef3ecfd86150ab7543ba9074555dc2e`, `mcr.microsoft.com/dotnet/aspnet:10.0@sha256:48d998547a4ababd526e52f9d11420393ca8671648025978813ec7f46feae8b4`
- **Production SQL Server certificate directory separation:** Place `mssql.pem`, `mssql.key`, and public `ca.crt` in `deploy/certs/sql/server/` (mounted **only** into `sqlserver`; never mount `ca.key`). Generate the combined public CA bundle (`system roots + private SQL ca.crt`) with `bash scripts/ops/prepare-sql-ca-bundle.sh /path/to/ca.crt deploy/certs/sql/ca/ca-bundle.crt`, mounted read-only into `retailflow-api` and `sql-backup` with `SSL_CERT_FILE=/etc/ssl/certs/retailflow-ca-bundle.crt` so both SQL Server TLS and outbound HTTPS (Brevo, Redis, SIEM, off-site backups) validate strictly. `sqlserver`'s healthcheck and `scripts/ops/backup-sql.sh` enforce explicit mandatory encryption (`sqlcmd -Nm`) and forbid `SQL_TRUST_CERT=true` (`-C`).

### 2. SQL Server TLS Verification Policy
- Production startup strictly rejects `TrustServerCertificate=True` with Mandatory encryption and rejects `Encrypt=False`.
- Authoritative CI verification uses [`scripts/ci-start-sqlserver.sh`](../../scripts/ci-start-sqlserver.sh), which generates an ephemeral CI-only CA (`basicConstraints=critical,CA:TRUE`, `keyUsage=critical,keyCertSign,cRLSign`), signs a server certificate whose SAN (`DNS:localhost,IP:127.0.0.1`) and EKU (`serverAuth`) match CI's `Server=localhost,1433;...;Encrypt=True;TrustServerCertificate=False` connection strings, deletes `ca.key`/CSR/EXT/`.srl` immediately after signing, installs `ca.crt` in the runner trust store, configures `forceencryption = 1` + `tlsprotocols = 1.2`, and verifies readiness via `SQLCMDPASSWORD` + `sqlcmd -N` (no `-P` password on CLI).
- Windows `MSSQLLocalDB` does not ship a trusted TLS certificate; therefore LocalDB cannot satisfy the Production TLS validator for `ProductHostIntegrationTests`. CI SQL Server 2022 shards are the authoritative release gate.

### 3. Redis TLS Verification Policy
- Authoritative CI verification uses [`scripts/ci-start-redis-tls.sh`](../../scripts/ci-start-redis-tls.sh), enforcing an immutable GHCR Redis digest, TLS-only port (`--port 0 --tls-port 6379`), named ACL user (`user default off`), and strict `ssl=true,sslHost=localhost,abortConnect=true`.
