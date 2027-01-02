# خط أساس المستودع

**المرجع الحالي:** `main` @ `2955cbdf550712100c9da11ce44564d204c786b0` (PR `#169` — دمج `feature/portal-f02-concurrency-tests` بتاريخ `2027-01-02`). **حالة CI المرصودة:** على `main` @ `2955cbd` نجح `RetailFlow CI #1447` (`53276792610` — `8/8` SQL shards، `3/3` Playwright shards، Redis/Backup/Container/Publish) و`Security and Supply Chain #892` (`53276792611`)؛ وعلى رأس PR `#169` (`63fc99f`) نجح `RetailFlow CI #1446` (`53211371854`) و`Security #891` (`53211371770` شاملة بوابات PR). **حزمة `PORTAL-F03`/`PORTAL-F05` المحلية (`2027-01-02`):** تحققت محلياً (`dotnet build -c Release` `0` أخطاء مع `4` تحذيرات `CS0618` سابقة في `MerchantInvitationTests.cs` عند إعادة البناء الكامل، `138/138` Domain Unit، و`62/62` SQL Integration عبر 9 مجموعات متسلسلة `-- xUnit.ParallelizeTestCollections=false` بعد رصد فشل `61/62` بالتوازي في `PlatformAdminMfaHardeningTests.TestA` دون حسم سببه الجذري خارج نطاق التوازي)، ويبقى كامل CI وPlaywright وSecurity على التعديلات الجديدة معلقاً حتى فتح PR. **البوابات الحوكمية (دون تغيير):** `Model C Stage 3 = PROHIBITED`، `M0 = HOLD`، `M1 = BLOCKED`، `PRODUCTION_READINESS = BLOCKED`؛ ولا يزال `OD-PORTAL-02` (`ADR-024`) و`OD-5` (`ADR-023`) بانتظار قرار المالك.

## الإحصاء الحالي المتحقق (`main` @ `2955cbd` Git tree + `1` ملف اختبار محلي غير متعقب في `2027-01-02`)

| البند | القيمة المتحققة | الملاحظة |
|---|---|---|
| إجمالي الملفات المتعقبة (`git ls-files` على `2955cbd`) | **1597** | شاملاً `doc/` و`src/` و`tests/` و`web/` (Git tree فقط، قبل إضافة `PortalF05PlatformMerchantAccountAuthzTests.cs` غير المتعقب) |
| وثائق Markdown تحت `doc/` | **271** | `git ls-files "doc/*.md" "doc/**/*.md"` |
| *دلتا فرع Stage 1 (`feature/model-c-stage-1-merchant-foundation` @ `9305daa` — مدمج ضمن فرع Stage 2 عند `59a0526`)* | **`43` `DbSet<T>` / `50` `ToTable` / `54` EF migrations / `31` `Configurations/*.cs`** | يضيف `MerchantAccounts` و`MerchantAccountConfiguration.cs` و`Stores.MerchantAccountId` و`AK_Stores_MerchantAccountId_Id` و`FK_Stores_MerchantAccounts_MerchantAccountId` والترحيل `20261228123539_AddMerchantAccountsAndStoreOwnership` (ملء 1:1 متميز). تحقق محلي: `118/118` unit و`17/17` LocalDB. تحقق CI على `9305daa`: `RetailFlow CI #52297109349` (`15/15` ناجح) و`Security #52297109414` (`3/3` runnable ناجح؛ `Dependency Review (PR)` و`RetailFlow Security Gate` بحالة `skipped` لحدث push). |
| *دلتا فرع Stage 2 (`feature/model-c-stage-2-identity-tenant-isolation` — `WP-02-01..09`)* | **`48` `DbSet<T>` / `55` `ToTable` / `55` EF migrations / `36` `Configurations/*.cs`** | يشمل `WP-02-01..04` (`d4cb7e8`) + `WP-02-05..08` + `WP-02-09` (منفذة ومخضعة حالياً للتدقيق الهندسي الشامل بعد دمج المصالحة `59a0526`): `MerchantAccountInvitationService` (H12/H19 + إعادة إبطال الدعوات المعلقة عند فقدان صلاحية المُرسِل + أقفال `L2`/`L2b`/`L3`/`L6`)، سياسة `MerchantPortal`، `StoreOperationAuthHandler` و`MerchantAccountAuthHandler` (memoization)، مسارات `A-001`–`A-008` (`/api/merchant-accounts/{merchantAccountId}` مع `MerchantAccountEndpointMetadata`)، انتقال `/api/stores/{slug}/merchant` إلى `MerchantPortal` وتشديد `M-011..015`/`M-050`/`M-067`/`M-078` إلى `StoreManager`، توافق الكوكيز متعدد المتاجر وإزالة حذف `SessionTickets` الجزئي، وتصفية الإشعارات/التعليق بـ `StoreMemberships` النشطة مع شروط `StoreId` في `MfaChallenges`/`CheckoutRequests`. *(أُعيدت معالجة إخفاقات SQL Integration الـ 8 في CI #1363 على `59a0526` بانتظار تشغيل CI كامل على SHA جديد قبل أي قرار إغلاق.)* |
| `src/RetailFlow.Domain` (`.cs`) | **44** | بدون `bin/`/`obj/` |
| `src/RetailFlow.Application` (`.cs`) | **40** | بدون `bin/`/`obj/` |
| `src/RetailFlow.Infrastructure` (`.cs`) | **271** | بدون `bin/`/`obj/` |
| `src/RetailFlow.Api` (`.cs`) | **64** | بدون `bin/`/`obj/` |
| `tests/RetailFlow.Api.IntegrationTests` (`.cs`) | **139** | `138` متعقبة في Git tree (`2955cbd`) + `1` ملف محلي غير متعقب (`PortalF05PlatformMerchantAccountAuthzTests.cs`) |
| `web/src/` (جميع الملفات المتعقبة) | **410** | — |
| `web/e2e/` (`.ts`) | **14** | شاملة `merchant-owners.spec.ts` و`merchant-owners-live.spec.ts` |
| خصائص `DbSet<T>` في `RetailFlowDbContext.cs` | **48** | `46` `public` و`2` `internal` (`55` `ToTable(` في `ModelSnapshot`) |
| ملفات إعداد Fluent (`Persistence/Configurations/*.cs`) | **36** | — |
| فئات ترحيلات EF Core (باستثناء Designer/Snapshot) | **59** | يشمل ترحيلات PR #164 (`AddCompanyProfileAndPortalIsolation`, `UpdateUserEmailIndexForScopedIdentities`, `BackfillUserIdentityCategories`). *(ملاحظة قاعدة التطوير المحلية `localhost/RetailFlowProduct`: أُعيد إنشاؤها نظيفاً بتاريخ `2026-12-29 15:58:48.917` عند الترحيل `56`، `0` صفوف متاجر/تجريبية، بيانات مرجعية فقط `AspNetRoles=3`, `Currencies=8`.)* |

> **ملاحظة تاريخية:** الأقسام أدناه تحت `ce338fb` (`2026-12-22`) محفوظة كمرجع تاريخي (Historical Snapshot) ولم تُعَد كتابة نتائج اختبارات أو CI القديمة. المرجع الحي للأعداد الحالية هو الجدول أعلاه.

---

## لقطة تاريخية (`2026-12-22` — `main` @ `ce338fb0049fae4b23415cc2e7b98248319735b8`)

> **تحديث 2026-12-22 (Canonical Docs Sync):** أُعيد احتساب إحصاءات شجرة المستودع والترحيلات و`DbSet`s مباشرة من `main` @ `ce338fb0049fae4b23415cc2e7b98248319735b8`. السجلات التاريخية المؤرخة في `doc/06-security/` و`doc/05-data/Phase-*` تبقى لقطات تاريخية ولم يُعَد كتابتها.

> **Current-main delta check (2026-12-24; revalidated 2026-12-26):** The detailed inventory below remains the verified `2026-12-22` snapshot at `ce338fb`; it is not a complete re-baselining of current `main`. Revalidation at `main` @ `3701477e25f9d0f505e8caa7f61c7acc06350fb1` (`2026-12-26`) confirmed: **1415 tracked files** (**242** `doc/**/*.md`), **42 `DbSet<T>` declarations** (40 `public`, 2 `internal`), **49 unique model-snapshot `ToTable` mappings**, **52 EF Core migration classes**, **76 `HasForeignKey` calls (45 composite)**, **2 `ProductSkuRegistry` triggers**, and **0 `HasQueryFilter` usages**; `RetailFlow CI #1240` (`51829279965`) **15/15 jobs passed**, `RetailFlow Security and Supply Chain #685` (`51829279958`) passed (2 PR-only checks skipped), and `CodeQL #526` (`51829279538`) passed. Live database schema remains **NOT VERIFIED**. The accepted ADR-019 target is not implemented in the Product Host schema.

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
| Frontend source | React `19.3.1` / TypeScript `5.9.3` / Vite `8.4.0` SPA تحت `web/` (`297` ملفاً في `web/src/` منها `72` ملف اختبار، و`8` ملفات في `web/e2e/`) |
| Deployment manifests | `Dockerfile` في الجذر + `deploy/docker-compose.prod.yml`, `deploy/.env.example`, `deploy/otel-collector-config.yaml`, `deploy/sql/init-least-privilege.sql`, `deploy/README.md` (قوالب جاهزة تتطلب التزويد الإنتاجي الحي) |
| OpenAPI | `AddOpenApi` و`MapOpenApi` في Development فقط |

## إحصاء شجرة الملفات والاختبارات

هذه أرقام متحققة من شجرة المستودع الفعلية بتاريخ `2026-12-22` (`main` @ `ce338fb`):

- **Tracked files (`git ls-files`):** `1091` ملفاً متعقباً (منها `131` ملفاً بصيغة Markdown في `doc/`).
- **مشاريع Product Host والاختبارات (في `RetailFlow.slnx`):** 6 مشاريع (`4` في `src/` و`2` في `tests/`).
- **ملفات `src/` (باستثناء `bin/` و`obj/`):**
  - `RetailFlow.Domain`: `35` ملفاً
  - `RetailFlow.Application`: `30` ملفاً
  - `RetailFlow.Infrastructure`: `192` ملفاً (تضم `49` ترحيل EF Core + designer + snapshot في `Persistence/Migrations/`، و`41` خاصية `DbSet<T>` في `RetailFlowDbContext`)
  - `RetailFlow.Api`: `37` ملفاً
- **ملفات `tests/` (باستثناء `bin/` و`obj/` و`TestResults/`):**
  - `RetailFlow.Domain.UnitTests`: `11` ملفاً (اجتاز `89/89` اختباراً في `Release` على فرع التثبيت)
  - `RetailFlow.Api.IntegrationTests`: `104` ملفات
  - `RetailFlow.E2E.Seeder` *(خارج `RetailFlow.slnx`)*: `3` ملفات (`RetailFlow.E2E.Seeder.csproj`, `E2EDatabaseGuard.cs`, `Program.cs`)
  - `web/e2e/`: `8` ملفات
- **الحزم الأساسية (`*.csproj`):**
  - `RetailFlow.Api`: `Microsoft.AspNetCore.OpenApi` (`10.0.16`), `Microsoft.EntityFrameworkCore.Design` (`10.0.16`), `OpenTelemetry.Exporter.OpenTelemetryProtocol` (`1.22.0`), `OpenTelemetry.Extensions.Hosting` (`1.22.0`), `OpenTelemetry.Instrumentation.AspNetCore` (`1.21.0`)
  - `RetailFlow.Infrastructure`: `Microsoft.AspNetCore.DataProtection.EntityFrameworkCore` (`10.0.16`), `Microsoft.AspNetCore.Identity.EntityFrameworkCore` (`10.0.16`), `Microsoft.EntityFrameworkCore.SqlServer` (`10.0.16`), `StackExchange.Redis` (`3.5.0`)
  - `RetailFlow.Api.IntegrationTests`: `Microsoft.AspNetCore.Mvc.Testing` (`10.0.16`), `Microsoft.EntityFrameworkCore.SqlServer` (`10.0.16`), `Microsoft.NET.Test.Sdk` (`17.14.1`), `xunit` (`2.9.3`), `xunit.runner.visualstudio` (`3.1.4`)
  - `RetailFlow.Domain.UnitTests`: `Microsoft.NET.Test.Sdk` (`17.14.1`), `xunit` (`2.9.3`), `xunit.runner.visualstudio` (`3.1.4`)
- **التجارب (`experiments/`):** مجلدان (`IdentitySpike` و`SessionTransportSpike`) منفصلان عن Product Host.

## حالة اتجاه Multi-Vertical

قرار المنتج بوضع RetailFlow كمنصة متعددة القطاعات قائم، لكن هذا لا يعني أن محرك Vertical/Attributes المقترح أصبح جزءاً من schema الحالي. عند هذا baseline لا توجد جداول `CommerceVertical` أو `StoreVerticalProfile` أو `StoreAttributeDefinition` أو `ProductOptionValue` أو `MediaAsset` في Product Host. ما زال `StoreType` يعبّر عن `Physical/OnlineOnly`، و`Product.CategoryId` تصنيفاً واحداً مطلوباً، و`ProductSpecification` قيماً نصية. النموذج المستهدف في PR #110 مقترح فقط.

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
