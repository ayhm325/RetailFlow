# تشغيل محلي للمطور

**آخر تحديث:** `2026-12-04` | **الفرع:** `feature/wp-b-supply-chain` | **HEAD:** `1a20b7a6d95e46837a7afdd270742c3213be1dcd`

## المتطلبات

- .NET SDK 10.0.404 feature band أو SDK متوافق مع `global.json` (`rollForward: latestPatch`).
- SQL Server متاح محلياً أو container؛ التكامل يستخدم SQL Server features (`sys.sp_getapplock`, `SYSUTCDATETIME`, migrations) وليس EF InMemory.
- Git.
- `dotnet-ef` tool متوافق مع EF Core 10 عند تشغيل migrations (موجود في `experiments/IdentitySpike/dotnet-tools.json`).
- **Redis (اختياري محلياً):** خادم Redis الحي غير متاح محلياً؛ في بيئة `Development` يختار `DependencyInjection.cs` المحدّد الداخلي `InMemoryAccountRateLimiter` تلقائياً ما لم يُفعّل `RateLimiting:UseRedis=true` أو تُضبط سلسلة اتصال Redis.

## إعداد الاتصال

### تشغيل التطبيق محلياً

```powershell
$env:RETAILFLOW_CONNECTION = "Server=localhost;Database=RetailFlowProduct;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True;MultipleActiveResultSets=True"
```

أو استخدم `ConnectionStrings__RetailFlow`. في `Development` يوجد fallback إلى `Server=.;Database=RetailFlowProduct;...` عند غياب المفتاحين. لا تستخدم بيانات اتصال حقيقية في scripts committed.

### تشغيل الاختبارات التكاملية (`RetailFlow.Api.IntegrationTests`)

تستخدم الاختبارات التكاملية `DisposableSqlTestDatabase.cs` الذي يتحقق من متغيري البيئة التاليين لإنشاء قواعد بيانات مؤقتة معزولة على الخادم المحلي:

```powershell
$env:RETAILFLOW_TEST_SQLSERVER_CONNECTION = "Server=localhost;Database=master;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True"
$env:RETAILFLOW_TEST_SQLSERVER_EXPECTED_DATA_SOURCE = "localhost"
```

## Restore / Build / Run

```powershell
dotnet restore RetailFlow.slnx --locked-mode
dotnet build RetailFlow.slnx --configuration Release --no-restore
dotnet run --project src/RetailFlow.Api/RetailFlow.Api.csproj
```

Launch profile يحدد `https://localhost:56062` و`http://localhost:56063` و`Development` environment.

## OpenAPI وHealth

في `Development`:

- OpenAPI: `/openapi/v1.json`.
- Liveness: `/health/live`.
- Readiness: `/health/ready` و`/health/ready/details` (يعيد JSON مفصلاً لحالة `database` و`email_outbox`).

## الاختبارات

```powershell
dotnet test tests/RetailFlow.Domain.UnitTests/RetailFlow.Domain.UnitTests.csproj --configuration Release --no-build
dotnet test tests/RetailFlow.Api.IntegrationTests/RetailFlow.Api.IntegrationTests.csproj --configuration Release --no-build -- xUnit.ParallelizeTestCollections=false
```

> **ملاحظة مهمة:** استخدم `-- xUnit.ParallelizeTestCollections=false` عند تشغيل `RetailFlow.Api.IntegrationTests` محلياً؛ التشغيل المتوازي للتجميعات تسبب سابقاً في انهيار `testhost` على البيئة المحلية.

## Identity/Session experiments

هذه ليست ضرورية لتشغيل Product Host. لها solutions مستقلة تحت `experiments/`. CI يبنيها ويشغل اختباراتها منفصلة. لا تخلط connection string الخاصة بالتجربة مع Product Host.

## ملاحظات

- يحتوي أرشيف المصدر بتاريخ 2026-12-09 على React/TypeScript client تحت `web/`. هذه الوثيقة تحتفظ بوصف checkout أقدم؛ لا تعتمد عبارة غياب الواجهة كحقيقة حالية.
- قد يعمل SPA fallback عند نشر `wwwroot/index.html`. تحقق من build/publish workflow؛ وجود source في `web/` لا يثبت أن الأصول تُنشر تلقائياً داخل Product Host.
- لا تبدأ `Production` mode محلياً دون ضبط `AllowedHosts` صريح، connection string، `Email:*`، `EmailCooldown:FingerprintKeyBase64`، `DataProtection` certificate، وإما توفير Redis أو ضبط `RateLimiting:UseRedis=false` للاختبار المحلي فقط.
