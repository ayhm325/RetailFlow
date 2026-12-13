# خط أساس المستودع

> **ملاحظة تحديث 2026-12-09:** النسخة التي تمت مراجعتها وتسليمها مصدرها `RetailFlow-Audit.zip` (639 ملفاً ضمن الأرشيف). الأرشيف لا يحتوي `.git`؛ الفرع وHEAD والملفات المتعقبة غير قابلة للتحقق. الميتاداتا والأرقام التاريخية أدناه تعود إلى baseline مؤرخ 2026-12-04 وليست إحصاءً للنسخة الحالية. تم تصحيح حقيقة أن React/TypeScript غير موجود: التطبيق الأمامي موجود تحت `web/`. راجع `doc/06-security/Security-Implementation-Update-2026-12-09.md` لحالة تغييرات المصدر وحدود التحقق.

**المرجع:** `feature/wp-b-supply-chain` عند `1a20b7a6d95e46837a7afdd270742c3213be1dcd` *(+ uncommitted local changes)*، تاريخ التحديث `2026-12-04`.

## ملخص التكوين

| البند | ما شوهد في الشجرة |
|---|---|
| لغة المستودع الأساسية | C# |
| Target Framework | `net10.0` للمشاريع الأساسية |
| SDK pin | `10.0.404` في `global.json` مع `rollForward: latestPatch` |
| Product Host projects | `RetailFlow.Api`, `RetailFlow.Application`, `RetailFlow.Domain`, `RetailFlow.Infrastructure` |
| Product test projects | `RetailFlow.Api.IntegrationTests`, `RetailFlow.Domain.UnitTests` |
| Persistence | EF Core SQL Server provider (`Microsoft.EntityFrameworkCore.SqlServer` `10.0.15`) |
| Distributed Rate Limiting | `StackExchange.Redis` `3.5.0` (في `RetailFlow.Infrastructure.csproj`) |
| Database في CI | SQL Server 2022 container |
| API style | ASP.NET Core Minimal APIs |
| Frontend source | React/TypeScript source موجود تحت `web/`؛ توجد ملفات `package.json` و`package-lock.json` وواجهات وواجهات اختبار. تفاصيل تغطية الاختبارات مرتبطة بنسخة الأرشيف وتحتاج تنفيذ CI للتحقق. |
| Deployment manifests | لم يُعثر على Dockerfile/docker-compose أو deployment workflow مستقل |
| OpenAPI | `AddOpenApi` و`MapOpenApi` في Development فقط |

## إحصاء شجرة الملفات والاختبارات

هذه أرقام متحققة من شجرة المستودع ونتائج البناء/الاختبار في Release عند baseline المحدد:

- **Tracked files (`git ls-files`):** `423` ملفاً متعقباً (و`56` ملف توثيق ضمن `doc/`).
- **مشاريع Product Host والاختبارات (في `RetailFlow.slnx`):** 6 مشاريع (`4` في `src/` و`2` في `tests/`).
- **ملفات `src/`:**
  - `RetailFlow.Domain`: `27` ملفاً
  - `RetailFlow.Application`: `22` ملفاً
  - `RetailFlow.Infrastructure`: `105` ملفات (بما في ذلك `21` EF Core migrations + `21` designer files + `1` model snapshot ضمن `Persistence/Migrations/`)
  - `RetailFlow.Api`: `32` ملفاً
- **ملفات `tests/`:**
  - `RetailFlow.Domain.UnitTests`: `10` ملفات (`37` اختباراً)
  - `RetailFlow.Api.IntegrationTests`: `61` ملفاً (`490` اختباراً)
- **الحزم الأساسية (`*.csproj`):**
  - `RetailFlow.Api`: `Microsoft.AspNetCore.OpenApi` (`10.0.15`), `Microsoft.EntityFrameworkCore.Design` (`10.0.15`)
  - `RetailFlow.Infrastructure`: `Microsoft.AspNetCore.DataProtection.EntityFrameworkCore` (`10.0.15`), `Microsoft.AspNetCore.Identity.EntityFrameworkCore` (`10.0.15`), `Microsoft.EntityFrameworkCore.SqlServer` (`10.0.15`), `StackExchange.Redis` (`3.5.0`)
  - `RetailFlow.Api.IntegrationTests`: `Microsoft.AspNetCore.Mvc.Testing` (`10.0.15`), `Microsoft.EntityFrameworkCore.SqlServer` (`10.0.15`), `Microsoft.NET.Test.Sdk` (`17.14.1`), `xunit` (`2.9.3`), `xunit.runner.visualstudio` (`3.1.4`)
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
└── RetailFlow.Domain.UnitTests/

experiments/
├── IdentitySpike/             # Separate ASP.NET Core Identity experiment
└── SessionTransportSpike/     # Separate session/CSRF/Data Protection experiment
```

## ملفات التشغيل والبناء والتحقق المؤكدة

- `RetailFlow.slnx`: الحل الأساسي، يضم أربعة مشاريع إنتاجية ومشروعَي اختبار.
- `global.json`: يحدد SDK (`10.0.404`, `rollForward: latestPatch`).
- **CI Workflows:**
  - `.github/workflows/ci.yml`: يبني المنتج والتجارب ويشغّل الاختبارات وSQL migrations وPlaywright.
  - `.github/workflows/security-supply-chain.yml`: فحوصات أمان سلسلة التوريد (Supply Chain Security).
- `src/RetailFlow.Api/appsettings.json`: إعدادات Logging فقط؛ لا يحتوي `AllowedHosts` أو connection string.
- `src/RetailFlow.Api/Properties/launchSettings.json`: Development profile على `https://localhost:56062` و`http://localhost:56063`.
- **نتائج البناء والاختبار المحققة في Release:**
  - `dotnet build RetailFlow.slnx -c Release`: ناجح (`0 warnings, 0 errors`).
  - `RetailFlow.Domain.UnitTests`: `37/37` passed.
  - `RetailFlow.Api.IntegrationTests` (بتشغيل متسلسل `xUnit.ParallelizeTestCollections=false`): `489/490` passed + `1` فشل SQL عابر (`InvalidOperationException`) في `Concurrent_Retry_WithDifferentIdempotencyKeys_ProducesSingleActiveAttempt` والذي نجح `1/1` عند إعادة التشغيل المستهدفة.
  - **ملاحظة Redis:** خادم Redis حي غير متوفر محلياً؛ تم التحقق من سلوك fail-closed (`503`) وسكربت Lua برمجياً واختبارياً.

## حدود الفحص

لا يزال هذا baseline وصفياً مبنياً على الكود ونتائج البناء والاختبارات الموضحة أعلاه؛ ولا يمثّل شهادة جاهزية Production أو مراجعة اختراق حية أو اختباراً مقابل خادم Redis/SMTP حي في بيئة الإنتاج.
