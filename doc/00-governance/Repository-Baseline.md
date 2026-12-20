# خط أساس المستودع

> **Reconciliation notice — 2026-12-20:** The current repository main head is `99a4c1344fa677273d40edb8790da53b192f6522`. The bounded security work package `SEC-BACKUP-01` was implemented and CI-verified on feature-branch code commit `7e924efedd7be00bf3ea6565fc6ee64828a99abf`; its implementation record is [SEC-BACKUP-01](../06-security/SEC-BACKUP-01-Implementation-Record-2026-12-20.md). The file counts, migration counts, and package inventory below remain the historical `2026-12-19` snapshot and were **not** recomputed as part of this security work package. Do not interpret the newer SHA reference as a full baseline refresh.

> **تحديث 2026-12-19 (Audit Sync):** أُعيد فحص المستودع على فرع `feature/security-mfa-ratelimit-sync` @ `b8df5c8` (المبني على `main` @ `b8157c18579f682ca430f66e76ffbc5b9b8bac51`). تم تحديث جميع إحصاءات الملفات والترحيلات والحزم وملفات التشغيل والنشر لتعكس الشجرة الفعلية.

**المرجع:** `feature/security-mfa-ratelimit-sync` @ `b8df5c8` (`main` @ `b8157c18579f682ca430f66e76ffbc5b9b8bac51`)، تاريخ التحديث `2026-12-19`.

## ملخص التكوين

| البند | ما شوهد في الشجرة |
|---|---|
| لغة المستودع الأساسية | C# وTypeScript/React |
| Target Framework | `net10.0` للمشاريع الأساسية |
| SDK pin | `10.0.404` في `global.json` مع `rollForward: latestPatch` |
| Product Host projects | `RetailFlow.Api`, `RetailFlow.Application`, `RetailFlow.Domain`, `RetailFlow.Infrastructure` |
| Product test projects | `RetailFlow.Api.IntegrationTests`, `RetailFlow.Domain.UnitTests` (إضافة إلى `RetailFlow.E2E.Seeder` خارج `RetailFlow.slnx`) |
| Persistence | EF Core SQL Server provider (`Microsoft.EntityFrameworkCore.SqlServer` `10.0.16`) |
| Distributed Rate Limiting | `StackExchange.Redis` `3.5.0` (في `RetailFlow.Infrastructure.csproj`) |
| Observability | `OpenTelemetry.Extensions.Hosting` `1.22.0`, `OpenTelemetry.Exporter.OpenTelemetryProtocol` `1.22.0`, `OpenTelemetry.Instrumentation.AspNetCore` `1.21.0` |
| Database في CI | SQL Server 2022 container + Redis 8 TLS container (`redis-integration` و`frontend-e2e`) |
| API style | ASP.NET Core Minimal APIs (`164` نقطة نهاية موزعة على 7 ملفات + `/health/*` و`/openapi/v1.json`) |
| Frontend source | React `19.3.1` / TypeScript `5.9.3` / Vite `8.4.0` SPA تحت `web/` (`278` ملفاً في `web/src/` منها `64` ملف اختبار و`214` ملف مصدر، و`7` ملفات في `web/e2e/`) |
| Deployment manifests | `Dockerfile` في الجذر + `deploy/docker-compose.prod.yml`, `deploy/.env.example`, `deploy/otel-collector-config.yaml`, `deploy/sql/init-least-privilege.sql`, `deploy/README.md` (قوالب جاهزة تتطلب التزويد الإنتاجي الحي) |
| OpenAPI | `AddOpenApi` و`MapOpenApi` في Development فقط |

## إحصاء شجرة الملفات والاختبارات

هذه أرقام متحققة من شجرة المستودع الفعلية بتاريخ `2026-12-19`:

- **Tracked files (`git ls-files`):** `1021` ملفاً متعقباً (منها `129` ملفاً متعقباً بصيغة Markdown في `doc/` و`14` ملفاً في `scripts/`).
- **مشاريع Product Host والاختبارات (في `RetailFlow.slnx`):** 6 مشاريع (`4` في `src/` و`2` في `tests/`).
- **ملفات `src/` (باستثناء `bin/` و`obj/`):**
  - `RetailFlow.Domain`: `34` ملفاً
  - `RetailFlow.Application`: `30` ملفاً
  - `RetailFlow.Infrastructure`: `180` ملفاً (`92` ملفاً غير migrations + `88` ملفاً ضمن `Persistence/Migrations/` تشمل `44` ترحيل EF Core + `43` designer + `1` model snapshot)
  - `RetailFlow.Api`: `37` ملفاً
- **ملفات `tests/` (باستثناء `bin/` و`obj/` و`TestResults/`):**
  - `RetailFlow.Domain.UnitTests`: `10` ملفات (`8` ملفات اختبار `.cs`؛ اجتاز **`75/75`** اختباراً محلياً في `Release` بتاريخ `2026-12-19`)
  - `RetailFlow.Api.IntegrationTests`: `94` ملفاً (`91` ملف `.cs`؛ تم التحقق محلياً من `SEC01_AuthRateLimiting` **`2/2`** ضد LocalDB في `Release` بتاريخ `2026-12-19`)
  - `RetailFlow.E2E.Seeder` *(خارج `RetailFlow.slnx`)*: `3` ملفات (`RetailFlow.E2E.Seeder.csproj`, `E2EDatabaseGuard.cs`, `Program.cs`)
  - `web/e2e/`: `7` ملفات (`5` ملفات `.spec.ts` + `e2e-env.ts` + `e2e-env.test.ts`)
- **الحزم الأساسية (`*.csproj`):**
  - `RetailFlow.Api`: `Microsoft.AspNetCore.OpenApi` (`10.0.16`), `Microsoft.EntityFrameworkCore.Design` (`10.0.16`), `OpenTelemetry.Exporter.OpenTelemetryProtocol` (`1.22.0`), `OpenTelemetry.Extensions.Hosting` (`1.22.0`), `OpenTelemetry.Instrumentation.AspNetCore` (`1.21.0`)
  - `RetailFlow.Infrastructure`: `Microsoft.AspNetCore.DataProtection.EntityFrameworkCore` (`10.0.16`), `Microsoft.AspNetCore.Identity.EntityFrameworkCore` (`10.0.16`), `Microsoft.EntityFrameworkCore.SqlServer` (`10.0.16`), `StackExchange.Redis` (`3.5.0`)
  - `RetailFlow.Api.IntegrationTests`: `Microsoft.AspNetCore.Mvc.Testing` (`10.0.16`), `Microsoft.EntityFrameworkCore.SqlServer` (`10.0.16`), `Microsoft.NET.Test.Sdk` (`17.14.1`), `xunit` (`2.9.3`), `xunit.runner.visualstudio` (`3.1.4`)
  - `RetailFlow.Domain.UnitTests`: `Microsoft.NET.Test.Sdk` (`17.14.1`), `xunit` (`2.9.3`), `xunit.runner.visualstudio` (`3.1.4`)
- **التجارب (`experiments/`):** مجلدان (`IdentitySpike` و`SessionTransportSpike`) منفصلان عن Product Host.

## بنية Product Host

```text
src/
├── RetailFlow.Api/             # HTTP host, route groups, middleware, auth/session adapter, health checks
├── RetailFlow.Application/    # Contracts and service interfaces
├── RetailFlow.Domain/         # Entities, enums, domain behavior and invariants
└── RetailFlow.Infrastructure/ # EF Core, SQL Server, Identity, Redis rate limiter, EmailOutbox, DI

tests/
├── RetailFlow.Api.IntegrationTests/
├── RetailFlow.Domain.UnitTests/
└── RetailFlow.E2E.Seeder/     # Isolated E2E seed CLI & E2EDatabaseGuard (WP-QA-01)

experiments/
├── IdentitySpike/             # Separate ASP.NET Core Identity experiment
└── SessionTransportSpike/     # Separate session/CSRF/Data Protection experiment
```

## ملفات التشغيل والبناء والتحقق المؤكدة

- `RetailFlow.slnx`: الحل الأساسي، يضم أربعة مشاريع إنتاجية ومشروعَي اختبار.
- `global.json`: يحدد SDK (`10.0.404`, `rollForward: latestPatch`).
- **CI Workflows:**
  - `.github/workflows/ci.yml`: يبني المنتج والتجارب، يفحص NuGet (`0` ثغرات)، يطبّق الترحيلات، يتحقق من Coverage Guard عبر `scripts/ci-shard-filters.sh` (مع استثناء `PublishedArtifactIntegrationTests` من الشرائح الثلاث)، ويشغّل اختبارات الوحدة، والتجارب، و**3 Matrix Shards** متوازية لاختبارات التكامل، و`Frontend Quality Gates`، ثم وظيفتي `windows-powershell-51-publish` و`publish-product-artifact` عبر `scripts/publish-product.ps1`.
  - `.github/workflows/security-supply-chain.yml`: فحوصات أمان سلسلة التوريد (Gitleaks, CycloneDX SBOM للـ Backend وWeb, `npm audit`, CodeQL C# وJS/TS).
- `src/RetailFlow.Api/appsettings.json`: إعدادات Logging فقط؛ لا يحتوي `AllowedHosts` أو connection string.
- `src/RetailFlow.Api/Properties/launchSettings.json`: Development profile على `https://localhost:56062` و`http://localhost:56063`.
- **نتائج البناء والاختبار المحققة في `RetailFlow CI` (Run `49094358173`، `7m 27s`):**
  - `Build, SQL Integration & Playwright E2E`: ناجح (`2m 52s`، `0` ثغرات NuGet، `59/59` Domain Unit Tests، واختبارات `IdentitySpike` و`SessionTransportSpike`).
  - `SQL Integration Shard 1` / `Shard 2` / `Shard 3`: جميعها ناجحة (`5m 7s`, `4m 27s`, `7m 27s`) تغطي `545/545` اختبار تكامل على SQL Server 2022.
  - `Frontend Quality Gates`: ناجح (`49s` — `typecheck`, `eslint`, `vitest`, `vite build`).
  - **تحقق `WP-QA-01` المحلي (`2026-12-14` على `main` @ `addf6f6` + تعديلات محلية غير ملتزمة):** `typecheck`، `eslint`، `e2e-env.test.ts` (`10/10`)، Vitest (`47/47` ملفات، `182/182` اختباراً)، `E2EDatabaseGuard --self-test` (`7/7`)، والاختبار الكامل المعزول Playwright E2E + Axe-Core على Product Host في وضع `Production` مع LocalDB مؤقت وRedis 8 (`20/20` ناجح، `0` فاشل، `0` متخطى). التحقق في GitHub Actions للـ `frontend-e2e` المحدث معلق حتى فتح PR/Push.
  - **ملاحظة Redis:** خادم Redis حي غير متوفر في runner الـ CI الافتراضي؛ تم التحقق من سلوك fail-closed (`503`) وسكربت Lua برمجياً واختبارياً في `SecCode03RateLimitingTests`.

## حدود الفحص

لا يزال هذا baseline وصفياً مبنياً على الكود ونتائج البناء والاختبارات الموضحة أعلاه؛ ولا يمثّل شهادة جاهزية Production أو مراجعة اختراق حية أو اختباراً مقابل خادم Redis/SMTP حي في بيئة الإنتاج.
