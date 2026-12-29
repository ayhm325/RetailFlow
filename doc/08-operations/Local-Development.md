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

> **حالة قاعدة التطوير المحلية (`2026-12-29`):** أُعيد إنشاء `localhost/RetailFlowProduct` (خادم `Ayhm`، المثيل الافتراضي `MSSQLSERVER`) بشكل نظيف (`create_date: 2026-12-29 15:58:48.917`) وتطبيق جميع الهجرات الـ **`56`** من الصفر بنجاح (آخر هجرة: `20261229122316_AddMerchantAccountFoundingOwnerGovernance`، `0` تغييرات نموذج معلّقة). تحتوي القاعدة على `56` جدول مستخدم و`10/10` triggers مفعّلة، وصفوف مرجعية مولّدة بالهجرات فقط (`AspNetRoles = 3`، `Currencies = 8`) مع `0` صفوف في جداول المتاجر والمستخدمين والمنتجات والطلبات.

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

---

## Local Development Environment — REDIS-WP-02

> **ملاحظة فصل الاعتماديات:** Docker Desktop وWSL 2 وحاوية `retailflow-redis` المحلية هي **أدوات تطوير وتحقق محلي فقط** وليست اعتماديات تشغيل إنتاجية (`Production Dependencies`).

### 1. معلومات البيئة الخاصة بالجهاز (Machine-Specific Environment Information)

#### أ. Windows وWSL
- **إصدار Windows:** `10.0.29683.1000`
- **Windows PowerShell:** `5.1`
- **إصدار WSL:** `3.0.5.0`
- **WSL Kernel:** `6.18.58.1`
- **إصدار WSLg:** `1.0.79`
- **إصدار WSL الافتراضي:** `2`
- **Virtualization-based security:** `Running`

#### ب. Docker Desktop
- **إصدار Docker Desktop:** `4.102.0`
- **إصدار Docker Engine:** `29.10.1`
- **إصدار Docker API:** `1.57`
- **Backend / Context:** `desktop-linux`
- **وضع التثبيت:** `Per-user`
- **Backend المختار أثناء التثبيت:** `WSL 2`
- **التحقق الناجح:** `docker version` و`docker run hello-world`

#### ج. حاوية Redis المحلية
- **الصورة (Image):** `redis:8`
- **اسم الحاوية:** `retailflow-redis`
- **ربط المضيف (Loopback-only):** `127.0.0.1:6379` (منفذ الحاوية `6379`؛ غير مكشوفة على واجهات خارجية)
- **التحقق الناجح:**
  - `docker pull redis:8`
  - `docker ps`
  - `docker exec -it retailflow-redis redis-cli ping` → `PONG`
  - اختبار `SET` → `OK`
  - اختبار `GET` → `Redis integration works`

### 2. تعليمات إعادة الإنتاج (Reproducible Setup Instructions)

1. **تشغيل Docker Desktop والتحقق منه:**
   ```powershell
   Start-Process "$env:ProgramFiles\Docker\Docker\Docker Desktop.exe"
   # أو لمسار التثبيت الفردي للمستخدم:
   # Start-Process "$env:LOCALAPPDATA\Programs\Docker\Docker\Docker Desktop.exe"
   docker version
   ```
2. **سحب صورة Redis 8 (عند عدم وجودها محلياً):**
   ```powershell
   docker pull redis:8
   ```
3. **إنشاء وتشغيل الحاوية بربط Loopback فقط:**
   ```powershell
   docker run -d --name retailflow-redis -p 127.0.0.1:6379:6379 redis:8
   ```
4. **التحقق من حالة الحاوية واتصال Redis:**
   ```powershell
   docker ps --filter "name=retailflow-redis"
   docker exec -it retailflow-redis redis-cli ping
   ```
5. **الإيقاف وإعادة التشغيل الآمن للحاوية:**
   ```powershell
   docker stop retailflow-redis
   docker start retailflow-redis
   ```
6. **إزالة الحاوية (عند الطلب المتعمد فقط، وليس كخطوة روتينية):**
   ```powershell
   docker rm -f retailflow-redis
   ```

### 3. متطلبات إعداد التطبيق لـ Redis (Verified Application Configuration)

وفقاً للتنفيذ الفعلي في `src/RetailFlow.Infrastructure/DependencyInjection.cs`:
- **`Development`:** يظل Redis اختيارياً؛ يُفعَّل عند ضبط `RateLimiting:UseRedis=true` أو توفير `RateLimiting:RedisConnectionString` / `ConnectionStrings:Redis` (مع `RateLimiting:UseRedis` غير مضبوط على `false`).
- **خارج `Development` (`Staging` / `Production`):** Redis إلزامي، ويفشل الإقلاع (`ValidateOnStart()`) إذا ضُبط `RateLimiting:UseRedis=false` أو غابت/تعطلت صيغة سلسلة الاتصال أو غاب `RateLimiting:HmacKeyBase64` (`>= 32` بايت Base64).
- **تشغيل اختبارات Redis 8 الحقيقية محلياً (لا تُخزَّن أسرار في الملفات):**
  ```powershell
  $env:RETAILFLOW_TEST_SQLSERVER_CONNECTION = "Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=True;TrustServerCertificate=True;"
  $env:RETAILFLOW_TEST_SQLSERVER_EXPECTED_DATA_SOURCE = "(localdb)\MSSQLLocalDB"
  $env:RETAILFLOW_TEST_REDIS_CONNECTION = "127.0.0.1:6379"
  dotnet test tests\RetailFlow.Api.IntegrationTests\RetailFlow.Api.IntegrationTests.csproj -c Release --no-restore --filter "Category=LiveRedis"
  ```

### 4. أدلة اختبارات التكامل الموثقة (Verified Integration Evidence — Phase 2.1, Phase 2.2 & Phase 2.3)

- **`LiveRedisRateLimitingTests` + `LiveRedisOutageAndRecoveryTests` (`Category=LiveRedis`) مقابل `retailflow-redis` (`127.0.0.1:6379`):** **`7/7` passed**:
  1. `LiveRedis_Connection_EstablishesAndExecutesPingAndLuaScript`: اتصال حقيقي بـ `StackExchange.Redis`، و`PING`، وتنفيذ `SlidingWindowLuaScript`، والتحقق من إنشاء مفاتيح `rl:acct_ip:*` و`rl:acct:*`، و`ZCARD == 1`، و`PEXPIRE` TTL.
  2. `LiveRedis_EnforceAsync_ExhaustsQuota_ThrowsRateLimitExceeded_WithRetryAfter_AndExpires`: استنفاد الحصة (`AccountAuthPermitLimit=2`, `WindowSeconds=2`)، و`RateLimitExceededException` مع `RetryAfterSeconds >= 1`، وانتهاء صلاحية المفتاح عبر `PEXPIRE` ثم السماح مجدداً.
  3. `LiveRedis_EnforceAsync_GlobalAccountLimit_AppliesAcrossDistinctIps`: تحقق من حد الحساب العام `rl:acct:*` (`AccountGlobalPermitLimit=3`) عبر عنواني IP مختلفين.
  4. `LiveRedis_AuthLoginEndpoint_WithRealRedis_Returns429AndRetryAfter_WhenQuotaExhausted`: طلبات HTTP حقيقية على `POST /api/stores/{slug}/auth/login` في بيئة `Production` (`401`، ثم `401`، ثم `429 Too Many Requests` مع ترويسة `Retry-After` و`code=rate_limit_exceeded` والتحقق من المفاتيح وTTL في Redis).
  5. `LiveRedis_TwoInstances_ShareAccountQuota_AndEnforceCrossInstance_BothDirections` (**Phase 2.2**): ينشئ نسختين مستقلتين من `WebApplicationFactory<Program>` (`factoryA` و`factoryB`) لكلٍ منهما `IServiceProvider` مستقل و`RedisAccountRateLimiter` مستقل واتصال `ConnectionMultiplexer` مستقل بـ `127.0.0.1:6379` (لإثبات مشاركة الحالة عبر Redis لا عبر نفس الـ host/DI). يثبت استنفاد الحصة المشتركة (`3`) في الاتجاهين (`A -> B` و`B -> A`) مع رفض الطلب الرابع بـ `429` وترويسة `Retry-After` و`code=rate_limit_exceeded` و`ZCARD == 3` على `rl:acct:*`.
  6. `LiveRedis_TwoInstances_ShareGlobalAccountQuota_AcrossDistinctIps` (**Phase 2.2**): يثبت مشاركة حد الحساب العام `rl:acct:*` (`AccountGlobalPermitLimit=3`) بين `limiterA` و`limiterB` عبر ثلاثة عناوين IP مختلفة (`198.51.100.20`، `.21`، `.22`) والرفض من كلا النسختين بعد استنفاد الحصة.
  7. `LiveRedis_Outage_FailsClosedAndUnhealthyReady_KeepsLivenessHealthy_AndRecoversOriginalHost` (**Phase 2.3** — `Category=LiveRedisOutage`): يبقي نفس `WebApplicationFactory<Program>` (`Production`) حياً أثناء إيقاف حاوية `retailflow-redis` عبر `docker stop retailflow-redis` وإعادة تشغيلها عبر `docker start retailflow-redis` (دون إعادة إنشاء الـ host أو حذف الحاوية):
     - **Baseline سليم:** `/health/live` (`200 Healthy`) و`/health/ready` (`200 Healthy`) و`POST /auth/login` (`401`).
     - **أثناء الانقطاع:** `/health/ready` يرجع `503 Unhealthy`، و`/health/live` يبقى `200 Healthy` مستقلاً عن Redis، و`POST /auth/login` يفشل مغلقاً بـ `503 Service Unavailable` مع `Retry-After: 5` و`code=rate_limit_unavailable` دون أي fallback إلى InMemory.
     - **بعد إعادة تشغيل نفس الحاوية:** يعيد المضيف الأصلي الاتصال تلقائياً (`AbortOnConnectFail=false`)، ويعود `/health/ready` إلى `200 Healthy`، ويستأنف `POST /auth/login` العمل عبر Redis (`401`) مع استعادة الحاوية في `finally`.
- **محدودية Phase 2.2 & Phase 2.3:** تُشغَّل اختبارات `Category=LiveRedis` مع `-- xUnit.ParallelizeTestCollections=false` لأن اختبار `LiveRedisOutage` يوقف/يعيد تشغيل حاوية `retailflow-redis` المشتركة؛ كما أن التحقق يجري محلياً عبر `WebApplicationFactory<Program>` ولا يغني عن التحقق التشغيلي متعدد العقد/الحاويات في بيئة الإنتاج.
- **اختبارات التراجع ذات الصلة (`SecCode03RateLimitingTests` + `SecurityBaselineRemediationTests`):** **`31/31` passed**.
- **بناء Release (`src/RetailFlow.Api/RetailFlow.Api.csproj`):** `0 Warning(s), 0 Error(s)`.

---

## Phase 2.3 — Formal Closure Review

### 1. سجل المصادر الرسمية ومطابقة الإصدارات (Official Source Register & Package Version)
- **الحزمة المثبتة فعلياً:** `StackExchange.Redis` **`3.5.0`** (`requested: [3.5.0, )`, `resolved: 3.5.0` في `src/RetailFlow.Infrastructure/packages.lock.json`) على إطار العمل `net10.0`.
- **ASP.NET Core 10 Health Checks:** https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/health-checks?view=aspnetcore-10.0
- **StackExchange.Redis Repository & Events:** https://github.com/StackExchange/StackExchange.Redis و https://github.com/StackExchange/StackExchange.Redis/blob/main/docs/Events.md
- **Docker Container Stop / Restart:** https://docs.docker.com/reference/cli/docker/container/stop/ و https://docs.docker.com/reference/cli/docker/container/restart/

### 2. المتطلب الرسمي مقابل تنفيذ RetailFlow
- **فصل Liveness عن Readiness:**
  - *المتطلب الرسمي (ASP.NET Core 10):* عزل فحوصات الحيوية عن الاعتماديات الخارجية عبر `Predicate` و`Tags`، وإرجاع `503 Service Unavailable` افتراضياً عند حالة `Unhealthy`، مع تنفيذ الفحوصات عند كل طلب لنقطة الصحة.
  - *تنفيذ RetailFlow:* `/health/live` يستخدم `Predicate = _ => false` في `ProductHostExtensions.cs`؛ بينما `/health/ready` و`/health/ready/details` يصفّيان وسم `"ready"` لتشغيل `RedisRateLimiterHealthCheck` (`Unhealthy` -> `503` عند الانقطاع أو انتهاء المهلة `3s`/`5s`).
- **دورة حياة اتصال Redis وإعادة الاتصال:**
  - *المتطلب الرسمي (StackExchange.Redis):* `AbortOnConnectFail = false` يمنع فشل التهيئة الفوري ويعيد الاتصال تلقائياً في الخلفية عبر نفس `ConnectionMultiplexer` المشترك؛ والأحداث `ConnectionFailed`/`ConnectionRestored` ترصد انتقالات الاتصال.
  - *تنفيذ RetailFlow:* `DependencyInjection.cs` يضبط `AbortOnConnectFail = false` على `ConnectionMultiplexer` مشترك (`Singleton`)؛ و`RedisAccountRateLimiter` يفشل مغلقاً (`503 rate_limit_unavailable`, `Retry-After: 5`) عبر فحص `IsConnected` والتقاط `RedisException`/`TimeoutException`، دون الاشتراك في أحداث `ConnectionFailed`/`ConnectionRestored` لأن `IsConnected` و`PingAsync()` يحددان السلوك وقت الطلب.
- **إيقاف وإعادة تشغيل الحاوية (Docker):**
  - *المتطلب الرسمي (Docker):* `docker stop` يرسل `SIGTERM` متبوعاً بمهلة (10 ثوانٍ افتراضياً للينكس) قبل `SIGKILL`، بينما `docker start` يعيد تشغيل نفس الحاوية القائمة (مثل `docker restart` الذي يجمع `stop` ثم `start`) بخلاف إنشاء حاوية جديدة.
  - *إجراء Phase 2.3:* استخدم `docker stop retailflow-redis` ثم `docker start retailflow-redis` على نفس الحاوية القائمة دون حذفها أو إعادة إنشائها.

### 3. ملخص الأدلة والقرار الهندسي (Evidence & Engineering Decision)
- **الأدلة المسجلة:** `LiveRedisOutage` (`1/1`)، كافة `Category=LiveRedis` (`7/7`)، `SecCode03RateLimitingTests` + `SecurityBaselineRemediationTests` (`31/31`)، بناء Release (`0 warnings, 0 errors`)، و`git diff --check` (`Passed`).
- **السلوك المثبت:** Baseline سليم (`200 Healthy` على `/health/live` و`/health/ready`) -> أثناء الانقطاع (`/health/ready` `503 Unhealthy`، `/health/live` `200 Healthy`، `/auth/login` `503` مع `Retry-After: 5` و`code=rate_limit_unavailable`) -> بعد `docker start` (`PING` -> `PONG`، بقاء نفس `WebApplicationFactory`/الخدمات/`RedisAccountRateLimiter` دون إعادة إنشاء، عودة `/health/ready` إلى `200 Healthy`، واستئناف تسجيل المفاتيح في Redis).
- **القرار الهندسي الموثق:** الإبقاء على التصميم الحالي في `REDIS-WP-01` دون تعديل كود الإنتاج، مع اعتماد `LiveRedisOutageAndRecoveryTests` كأداة تحقق اختيارية معزولة بـ `[Trait("Category", "LiveRedisOutage")]`.

### 4. القيود البيئية والتشغيلية المتبقية (Remaining Limitations)
- **أ. حاوية Redis المشتركة:** إيقاف `retailflow-redis` يؤثر على أي عميل يستخدم نفس الحاوية محلياً؛ يثبت التقرير استعادة الحاوية وعودة `PONG`، لكنه **لا يثبت مستقلاً غياب أي عبء عمل آخر** قبل الإيقاف.
- **ب. نطاق إعادة الاتصال:** يثبت الاختبار تعافي المضيف الأصلي في البيئة المحلية أمام حاوية Docker واحدة أُوقفت وأُعيد تشغيلها؛ ولا يثبت التعافي تحت كل حالات انقسام الشبكة، أو failover في Redis Cluster / Managed Redis، أو التوافر الإنتاجي متعدد العقد، أو كل حالات Timeout.
- **ج. فحوصات الصحة:** يثبت الاختبار سلوك `/health/ready` و`/health/live` في هذا الانقطاع المحلي المختبر فقط ولا يُعمَّم على بنية نشر غير مختبرة.
- **د. `GlobalLimiter`:** يظل `GlobalLimiter` محلياً لكل نسخة (`process-local / per-instance`).

### 5. حكم الإغلاق الرسمي (Formal Closure Verdict)
**`APPROVED — FORMALLY CLOSED`** *(لنطاق `REDIS-WP-02 — Phase 2.3` فقط؛ تبقى المرحلة 2.4 معلقَة على تفويض صريح).*

---

## Phase 2.4 — CI Redis Integration

### 1. سياسة صورة Redis 8 والتثبيت بالبصمة (Image Policy & Digest Pinning)
- **الإصدار المعتمد في CI:** الصورة الرسمية `redis:8` (`Redis server v=8.12.2`).
- **البصمة المثبتة (`Immutable Digest`):**
  - Multi-platform OCI Index: `redis@sha256:e490f9a6ba3361161b216cfd6f2fc4126c6e41d63b4c3611fb36dd3f14757030`
  - `linux/amd64` manifest digest (داخل الفهرس): `sha256:4c66dca3c1a2ef28c0f5967e7a12302740a331785af5d39450e02d024b234177`
- **سبب التثبيت بالبصمة:** يضمن `image@sha256:...` عدم تغير الصورة بين تشغيلات CI حتى لو تم تحديث الوسم القابل للتغيير `redis:8`.

### 2. سلوك مهمة CI المخصصة (`redis-integration`)
في [.github/workflows/ci.yml](file:///c:/Users/ayhm3/source/RetailFlow/.github/workflows/ci.yml):
- **المهمة:** `redis-integration` على `ubuntu-24.04` مع `permissions: contents: read`.
- **الحاويات:** تشغّل حاوية SQL Server 2022 (`retailflow-sql`) وحاوية Redis 8 (`retailflow-redis`, مربوطة على `127.0.0.1:6379:6379` فقط) عبر `docker run`، وتتحقق من جاهزية Redis عبر `redis-cli ping` == `PONG`.
- **حارس تغطية الشرائح (`Coverage Guard`):** يستثني `Category!=LiveRedis` من شرائح SQL الثلاث (`integration-shards`) لأن اختبارات `Category=LiveRedis` (`7/7`) تُنفّذ بالكامل في `redis-integration`.
- **دورة حياة اختبار الانقطاع والتنظيف:** يتحكم `LiveRedisOutageAndRecoveryTests` في حاوية `retailflow-redis` عبر `RETAILFLOW_TEST_REDIS_CONTAINER` و`RETAILFLOW_TEST_DOCKER_PATH=/usr/bin/docker` ويعيد تشغيلها في `finally`؛ كما تنظف خطوة `if: always()` الحاويتين `retailflow-redis` و`retailflow-sql` عند انتهاء المهمة.

### 3. متغيرات البيئة والأمر القياسي لتشغيل اختبارات Redis الحية
- `RETAILFLOW_TEST_REDIS_CONNECTION=127.0.0.1:6379`
- `RETAILFLOW_TEST_REDIS_CONTAINER=retailflow-redis`
- `RETAILFLOW_TEST_DOCKER_PATH` (على Linux: `/usr/bin/docker`؛ وعلى Windows يكتشف مسار Docker Desktop تلقائياً أو يُمرر صراحةً)
- `RETAILFLOW_TEST_SQLSERVER_CONNECTION` و`RETAILFLOW_TEST_SQLSERVER_EXPECTED_DATA_SOURCE`
- **أمر التشغيل:**
  ```powershell
  dotnet test tests/RetailFlow.Api.IntegrationTests/RetailFlow.Api.IntegrationTests.csproj --configuration Release --no-build --filter "Category=LiveRedis" --logger "trx" --logger "console;verbosity=normal" -- xUnit.ParallelizeTestCollections=false
  ```

### 4. استكشاف الأخطاء والتنظيف الآمن (Troubleshooting & Cleanup)
- إذا فشل `LiveRedisTestFixture` بسبب غياب `RETAILFLOW_TEST_REDIS_CONNECTION` أو تعذر `PING`: تأكد أن `retailflow-redis` تعمل (`docker ps --filter "name=retailflow-redis"`) وأن `docker exec retailflow-redis redis-cli ping` يعيد `PONG`.
- بعد أي انقطاع غير مكتمل، أعد تشغيل الحاوية القائمة دون حذفها عبر `docker start retailflow-redis`؛ ولا تستخدم `FLUSHDB` أو `FLUSHALL` (الاختبارات تحذف مفاتيحها المسجلة فقط).
