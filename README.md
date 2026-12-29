# RetailFlow

> **Status:** Active engineering development (`main` @ `fbbd62453d36ec22afc750218a45bc04ea510e40`, `2026-12-27`). **Not yet Production-Verified** — live infrastructure provisioning, secrets, and operational sign-off remain pending.

RetailFlow is a **multi-vertical, multi-tenant commerce platform (a mini-Shopify)** built to serve **all types of retail** with strictly isolated stores (`StoreId`). The electronics template (`ADR-011`) is an optional starter template only—not a vertical restriction (the former experimental electronics storefront prototype is not a platform-level domain constraint or required storefront identity). The vertical-neutral target catalog (platform attribute templates, store-owned definitions, controlled option values, variant media/pricing) is documented in PR #110 and remains **proposed—not implemented in the current schema**. New stores currently start blank: the electronics starter helper is optional and additive-only, not an automatic default for every vertical. Core stack: **ASP.NET Core 10 Minimal APIs**, **Entity Framework Core + SQL Server**, **Redis** (distributed rate limiting), and a same-origin **React 19 / TypeScript / Vite** single-page application (`web/`).

---

## Technology Stack (Verified in Source)

| Layer | Technology / Version | Evidence |
|---|---|---|
| Backend Runtime & SDK | `.NET 10` (`net10.0`, SDK `10.0.404` pinned) | `global.json`, `src/*/*.csproj` |
| API & OpenAPI | ASP.NET Core Minimal APIs, `Microsoft.AspNetCore.OpenApi` `10.0.16` | `src/RetailFlow.Api/RetailFlow.Api.csproj` |
| Persistence | EF Core SQL Server `10.0.16` (`42` `DbSet<T>`, `53` migrations) | `src/RetailFlow.Infrastructure/Persistence/` |
| Identity & Data Protection | ASP.NET Core Identity `10.0.16`, `DataProtection.EntityFrameworkCore` `10.0.16` | `src/RetailFlow.Infrastructure/RetailFlow.Infrastructure.csproj` |
| Distributed Rate Limiting | `StackExchange.Redis` `3.5.0` (Lua sliding window, fail-closed) | `src/RetailFlow.Infrastructure/Identity/RedisAccountRateLimiter.cs` |
| Observability | OpenTelemetry `1.22.0` / `AspNetCore` `1.21.0` (OTLP exporter) | `src/RetailFlow.Api/Hosting/ObservabilitySetup.cs` |
| Frontend SPA | React `19.3.1`, TypeScript `5.9.3`, Vite `8.4.0`, Tailwind CSS `4.3.5` | `web/package.json` |
| Testing | xUnit `2.9.3`, `Mvc.Testing` `10.0.16`, Vitest `5.1.2`, Playwright `1.65.2`, Axe-Core `4.14.1` | `tests/*/*.csproj`, `web/package.json` |
| Containers & Deploy | Multi-stage `Dockerfile`, `deploy/docker-compose.prod.yml`, `deploy/otel-collector-config.yaml` | `Dockerfile`, `deploy/` |

---

## Repository Structure

```text
RetailFlow/
├── src/
│   ├── RetailFlow.Domain/          # Entities, enums, domain invariants (35 C# files)
│   ├── RetailFlow.Application/     # Contracts and service interfaces (31 C# files)
│   ├── RetailFlow.Infrastructure/  # EF Core, SQL Server, Identity, Redis, Email, Services (233 C# files; 53 migrations)
│   └── RetailFlow.Api/             # Minimal API host, auth/session, middleware, health checks (59 C# files)
├── web/                            # React/TypeScript/Vite SPA (367 files in web/src/, 75 test files, 10 files in web/e2e/)
├── tests/
│   ├── RetailFlow.Domain.UnitTests/      # Domain unit tests (11 C# files)
│   ├── RetailFlow.Api.IntegrationTests/  # SQL Server & WebApplicationFactory integration tests (106 C# files)
│   └── RetailFlow.E2E.Seeder/            # Isolated E2E seed CLI (3 files, outside RetailFlow.slnx)
├── deploy/                         # Production Compose template, .env.example, OTel config, SQL least-privilege script
├── scripts/                        # CI, publish, SQL/Redis startup, and k6 load test scripts
├── tools/                          # Legacy experimental catalog seeder (isolated, dev only) and operating memory validator
├── experiments/                    # Isolated PoCs (IdentitySpike, SessionTransportSpike) — not Product Host
├── doc/                            # Engineering documentation (261 tracked Markdown files on main)
├── Dockerfile                      # 3-stage non-root production image (web-build -> dotnet-build -> aspnet:10.0)
└── RetailFlow.slnx                 # Solution file (4 src + 2 test projects)
```

---

## Implemented Capabilities (High-Level)

- **Storefront & Public Catalog:** Store resolution by active `slug`, categories, brands, filter facets, product search/details, delivery zones, and public order tracking (`POST /api/stores/{slug}/orders/track`).
- **Authentication & Security:** Store-scoped `Customer` / `MerchantOwner` and `PlatformAdmin` Identity, SQL-backed `ITicketStore` sessions (`__Host-RetailFlow.Session`), mandatory TOTP MFA (`RequireAdminMfa = true`, `RequireMerchantMfa = true` outside Development), 15+ char password policy + HIBP k-anonymity check, `X-CSRF: 1` + Origin/Fetch Metadata checks, and Redis fail-closed rate limiting.
- **Customer Commerce:** Cart with `ETag`/`If-Match` & `RowVersion`, saved products, idempotent COD checkout with inventory reservation and processing lease, order history, and cancellation.
- **Merchant Dashboard:** Store branding/addresses/policies, categories, brands, products, variants, images, inventory adjustments & movement history, stock count sessions (with per-item observation locks), orders workbench & saved views, delivery retry/correction, customer directory, persistent notifications, sales/orders/inventory reports, COD financial ledger & cash reconciliation sessions, and customer returns/COD refunds.
- **Platform Admin & Transactional Email:** Store lifecycle approval/rejection/suspension, merchant invitations, user deactivation, durable SQL `EmailOutbox` (`SmtpEmailSender` / `BrevoEmailSender`), `EmailCooldown`, and Brevo suppression webhook (`POST /api/webhooks/email/brevo`).

---

## Prerequisites & Local Setup

- **.NET SDK:** `10.0.404` (see `global.json`)
- **Node.js:** `24.22.1` (see `web/.nvmrc` and `web/package.json` `engines`)
- **Database:** SQL Server 2022 or LocalDB (`MSSQLLocalDB`)
- **Optional (for live Redis tests):** Redis 8 with TLS

### Build & Run Tests

```powershell
# Restore & build backend solution
dotnet restore RetailFlow.slnx --locked-mode
dotnet build RetailFlow.slnx --no-restore --configuration Release

# Run Domain unit tests (no database required)
dotnet test tests/RetailFlow.Domain.UnitTests/RetailFlow.Domain.UnitTests.csproj -c Release --no-build

# Run SQL integration tests (requires disposable SQL Server / LocalDB env vars)
$env:RETAILFLOW_TEST_SQLSERVER_CONNECTION='Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=true'
$env:RETAILFLOW_TEST_SQLSERVER_EXPECTED_DATA_SOURCE='(localdb)\MSSQLLocalDB'
dotnet test tests/RetailFlow.Api.IntegrationTests/RetailFlow.Api.IntegrationTests.csproj -c Release --no-build

# Frontend quality gates
npm --prefix web ci
npm --prefix web run typecheck
npm --prefix web run lint
npm --prefix web test
npm --prefix web run build
```

---

## Current Status & Known Limitations

- **Implemented & Tested in CI/Local:** Core backend (`RetailFlow.Api`, `Application`, `Domain`, `Infrastructure`), `53` EF Core migrations, and `web/` SPA (`367` files in `web/src/`) with CI workflows (`.github/workflows/ci.yml` and `security-controls.yml`).
- **Not Production Verified:** Live managed Redis ACLs, production X.509 Data Protection/TLS certificates, live OTLP/SIEM ingestion, Brevo sender domain DNS (`SPF/DKIM/DMARC`), load test execution (`scripts/load-tests/retailflow-load-test.js`), GitHub branch protection verification, and Stage 5 ASVS 5.0.0 Level 2 sign-off.
- **Documentation Entry Point:** Start at [doc/README.md](./doc/README.md) and [doc/00-governance/Repository-Baseline.md](./doc/00-governance/Repository-Baseline.md).
