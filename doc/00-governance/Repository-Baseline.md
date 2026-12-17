# خط أساس المستودع

> **تحديث 2026-12-18 (Frontend snapshot):** أُعيد فحص `main` @ `b219b3da5294e64010a5dc8ea5e889f9aecef8aa`. يحتوي `web/src/` على `267` ملف مصدر، منها `60` ملف اختبار. نجح Frontend Quality Gates وPlaywright/Axe-Core shards في CI run `50124161484`؛ ونجحت وظائف CodeQL في run `50124161663`. هذا تحديث محدود إلى جرد الواجهة ودليل CI الحالي؛ بقية أعداد المستودع ونتائج CI الأقدم أدناه تبقى لقطة تاريخية من 2026-12-13 ولم يُعَدّ التحقق منها هنا.

**المرجع:** `main` @ `b219b3da5294e64010a5dc8ea5e889f9aecef8aa`، تاريخ التحديث `2026-12-18`.

## ملخص التكوين

| البند | ما شوهد في الشجرة |
|---|---|
| لغة المستودع الأساسية | C# |
| Target Framework | `net10.0` للمشاريع الأساسية |
| SDK pin | `10.0.404` في `global.json` مع `rollForward: latestPatch` |
| Product Host projects | `RetailFlow.Api`, `RetailFlow.Application`, `RetailFlow.Domain`, `RetailFlow.Infrastructure` |
| Product test projects | `RetailFlow.Api.IntegrationTests`, `RetailFlow.Domain.UnitTests` |
| Persistence | EF Core SQL Server provider (`Microsoft.EntityFrameworkCore.SqlServer` `10.0.16`) |
| Distributed Rate Limiting | `StackExchange.Redis` `3.5.0` (في `RetailFlow.Infrastructure.csproj`) |
| Database في CI | SQL Server 2022 container |
| API style | ASP.NET Core Minimal APIs |
| Frontend source | React/TypeScript/Vite SPA تحت `web/` (بنية مبنية على الميزات `web/src/features/`، `267` ملف مصدر متعقباً في `web/src/` منها `60` ملف اختبار، وتجتاز `Frontend Quality Gates`: `typecheck`, `eslint`, `vitest`, `build`) |
| Deployment manifests | لم يُعثر على Dockerfile/docker-compose أو deployment workflow مستقل |
| OpenAPI | `AddOpenApi` و`MapOpenApi` في Development فقط |

## إحصاء شجرة الملفات والاختبارات

هذه أرقام متحققة من شجرة المستودع ونتائج البناء/الاختبار في Release عند baseline المحدد:

- **Tracked files (`git ls-files`):** `763` ملفاً متعقباً (منها `84` ملفاً ضمن `doc/` و`8` ملفات ضمن `scripts/`).
- **مشاريع Product Host والاختبارات (في `RetailFlow.slnx`):** 6 مشاريع (`4` في `src/` و`2` في `tests/`).
- **ملفات `src/`:**
  - `RetailFlow.Domain`: `26` ملفاً
  - `RetailFlow.Application`: `19` ملفاً
  - `RetailFlow.Infrastructure`: `117` ملفاً (بما في ذلك `27` EF Core migrations + `27` designer files + `1` model snapshot ضمن `Persistence/Migrations/`)
  - `RetailFlow.Api`: `31` ملفاً
- **ملفات `tests/`:**
  - `RetailFlow.Domain.UnitTests`: `9` ملفات (`59` اختباراً)
  - `RetailFlow.Api.IntegrationTests`: `64` ملفاً (بما فيها `PublishedArtifactIntegrationTests.cs`؛ `545` اختبار شرائح + `1` اختبار `PublishedArtifactIntegrationTests`)
  - `RetailFlow.E2E.Seeder` *(مضاف محلياً في `WP-QA-01`، خارج `RetailFlow.slnx`)*: `3` ملفات (`RetailFlow.E2E.Seeder.csproj`, `E2EDatabaseGuard.cs` بـ `7/7` اختبارات ذاتية، `Program.cs`) لبذر قواعد بيانات E2E المعزولة فقط (`RetailFlowE2E*` / `RetailFlowTest_<32-hex>` على loopback).
  - `web/e2e/`: أضيف `e2e-env.ts` و`e2e-env.test.ts` (`10/10` اختبارات `node:test`) مع حراس رفض الإنتاج وبيئة معزولة.
- **الحزم الأساسية (`*.csproj`):**
  - `RetailFlow.Api`: `Microsoft.AspNetCore.OpenApi` (`10.0.16`), `Microsoft.EntityFrameworkCore.Design` (`10.0.16`)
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
