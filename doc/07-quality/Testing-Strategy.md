# استراتيجية الاختبار

**آخر تحديث:** `2026-12-04` | **الفرع:** `feature/wp-b-supply-chain` | **HEAD:** `1a20b7a6d95e46837a7afdd270742c3213be1dcd`

## 1. طبقات الاختبار الموجودة

### Domain Unit Tests

المشروع `tests/RetailFlow.Domain.UnitTests` يستخدم xUnit ويضم 4 ملفات اختبار (`BackendGapDomainTests.cs`، `DomainInvariantsTests.cs`، `FailedDeliveryLifecycleDomainTests.cs`، `OrderDomainTests.cs`) بإجمالي **29 اختباراً** تغطي Domain invariants، تحولات الطلبات، ودورة حياة التسليم الفاشل.

- **آخر تحقق محلي (Release):** `29/29` ناجح.

### API Integration Tests

المشروع `tests/RetailFlow.Api.IntegrationTests` يستخدم `Microsoft.AspNetCore.Mvc.Testing` وSQL Server provider وxUnit، ويضم **55 ملف `.cs`** (ملفات الاختبارات التكاملية ومساعداتها مثل `DisposableSqlTestDatabase.cs` و`TestDataProtectionCertHelper.cs`) بإجمالي **490 اختباراً**.

تشمل التغطية الحالية: startup/health (`/health/live`, `/health/ready`, `/health/ready/details`) وOpenAPI، security headers، host filtering، forwarded headers، exception handling، SPA fallback semantics، catalog وpagination وtenancy، delivery zones، store lifecycle، auth/CSRF، BOLA، rate limiting (بما في ذلك اختبارات `SecCode03RateLimitingTests`)، breached password checks (`SecCode05RBreachedPasswordTests`)، commerce flow، idempotency، reservation timeout، Email Outbox وretention (`F06EmailOutboxTests`, `F06EmailOutboxRetentionTests`)، وtelemetry redaction (`Gap015TelemetryRedactionTests`).

- **آخر تحقق محلي متسلسل (Release):** عند التشغيل التسلسلي (`-- xUnit.ParallelizeTestCollections=false`) مقابل SQL Server `localhost`، نجح **489/490** مع فشل عابر واحد (`InvalidOperationException` في SQL) في الاختبار `Concurrent_Retry_WithDifferentIdempotencyKeys_ProducesSingleActiveAttempt`، والذي نجح **1/1** عند إعادة التشغيل المستهدفة.
- **ملاحظة الاستقرار والبيئة المحلية:**
  - تشغيل التجميعات بالتوازي (parallel collection run) تسبب سابقاً في انهيار `testhost`.
  - خادم Redis الحي غير متاح محلياً (`live Redis server is unavailable locally`)؛ في بيئة `Development` يعتمد `DependencyInjection.cs` على `InMemoryAccountRateLimiter` ما لم يُفعّل Redis صراحةً عبر `RateLimiting:UseRedis=true` أو سلسلة اتصال Redis.

### Experiments tests

توجد Unit/SQL Integration/Playwright suites تحت `experiments/IdentitySpike` و`experiments/SessionTransportSpike`. هذه تثبت سلوك التجارب فقط، ولا تنقل إثباتها تلقائياً إلى Product Host.

## 2. بيئة الاختبار في CI

- GitHub Actions على `ubuntu-24.04` (`.github/workflows/ci.yml`).
- SQL Server 2022 container مؤقت (`mcr.microsoft.com/mssql/server:2022-latest`) على port 1433.
- ضبط `RETAILFLOW_CONNECTION`، `ConnectionStrings__RetailFlow`، `RETAILFLOW_TEST_SQLSERVER_CONNECTION`، `RETAILFLOW_TEST_SQLSERVER_EXPECTED_DATA_SOURCE=localhost,1433`، و`RETAILFLOW_IDENTITY_SPIKE_CONNECTION`.
- اختيار SDK من `global.json`.
- تشغيل `RetailFlow.Domain.UnitTests` ثم تقسيم `RetailFlow.Api.IntegrationTests` على **3 shards متوازية** مع Coverage Guard يتحقق عبر `--list-tests` من عدم وجود تكرار أو نقص مقارنة بالاكتشاف الكامل.
- تطبيق EF migrations، تثبيت Chromium وتشغيل Playwright tests الخاصة بـ `SessionTransportSpike`، ورفع TRX وdiagnostics كـ artifacts.

التفاصيل في [CI-Pipeline.md](file:///c:/Users/ayhm3/source/RetailFlow/doc/07-quality/CI-Pipeline.md).

## 3. أوامر تشغيل Product Host tests محلياً

```powershell
$env:RETAILFLOW_TEST_SQLSERVER_CONNECTION = "Server=localhost;Database=master;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True"
$env:RETAILFLOW_TEST_SQLSERVER_EXPECTED_DATA_SOURCE = "localhost"

dotnet restore RetailFlow.slnx --locked-mode
dotnet build RetailFlow.slnx --configuration Release --no-restore
dotnet test tests/RetailFlow.Domain.UnitTests/RetailFlow.Domain.UnitTests.csproj --configuration Release --no-build --logger "console;verbosity=normal"
dotnet test tests/RetailFlow.Api.IntegrationTests/RetailFlow.Api.IntegrationTests.csproj --configuration Release --no-build --logger "console;verbosity=normal" -- xUnit.ParallelizeTestCollections=false
```

الاختبارات التكاملية تحتاج SQL Server محلياً (أو container) وضبط متغيرات البيئة أعلاه كما يتحقق منها `DisposableSqlTestDatabase.cs`.

## 4. فجوات التحقق المتبقية

- **Performance & Load:** query plans/index usage، pagination limits، N+1 profiling، load tests (`GAP-018`).
- **API:** contract tests شاملة لكل malformed/oversized body وunexpected content types.
- **Browser E2E للمنتج:** لا يوجد React SPA أو Playwright tests للـ Product Host بعد (موجود فقط لـ `SessionTransportSpike`).
- **Operational Resilience & Live Redis:** SQL outage recovery drills، backup/restore drills (`GAP-011`)، واختبار تكامل Redis حي في بيئة ممثلة للإنتاج.

## 5. تفسير نتائج الاختبار

وجود test method لا يثبت أنها نجحت في أحدث run. وجود CI workflow لا يثبت نجاح تشغيل محدد. سجل run ID وcommit SHA والـ artifacts عند اعتماد تقرير جودة.
