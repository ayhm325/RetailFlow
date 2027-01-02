# استراتيجية الاختبار

**آخر تحديث للمراجعة:** `2027-01-02` | **مرجع الشجرة:** `main` @ `2955cbdf550712100c9da11ce44564d204c786b0` (+ إضافة `PortalF05PlatformMerchantAccountAuthzTests.cs` المحلية)

> تم تحديث أعداد الملفات والاختبارات في هذه الوثيقة لتعكس الشجرة الفعلية في `2027-01-02` (`main` @ `2955cbd` + `PortalF05PlatformMerchantAccountAuthzTests.cs` المحلية). لا تعني نجاحات الاختبارات المحلية أو في CI جاهزية الإنتاج التشغيلية.

> أعداد الملفات أعلاه محسوبة من Git tree على baseline المحدد. أرقام نجاح الاختبارات المذكورة في الأقسام أدناه تبقى مرتبطة بتاريخ/commit/Run الأصلي، ولم تُعَد الاختبارات لمجرد تحديث الوثائق؛ لا تنسبها إلى `ce338fb` دون CI evidence على ذلك الـ SHA.

## 1. طبقات الاختبار الموجودة

> **Latest source addition:** `tests/RetailFlow.Api.IntegrationTests/ElectronicsCatalogDefaultsTests.cs` is present on current `main` after PR #109 and is included in the 101-file integration-test count. This documentation synchronization did not run the integration suite; do not treat the new test as passed until a CI run reports a successful conclusion for the current head SHA.

### Domain Unit Tests

المشروع `tests/RetailFlow.Domain.UnitTests` يستخدم xUnit ويضم **`9` ملفات اختبار `.cs`** (`11` ملفات إجمالاً مع `.csproj` و`packages.lock.json`) تغطي Domain invariants، تحولات الطلبات، ودورة حياة التسليم الفاشل، والكتالوج والنظرة العامة والمخزون.

- **آخر تحقق محلي (`2027-01-02`, `Release`):** **`138/138`** ناجح (`0` فشل، `0` تخطي؛ مع `4` تحذيرات `CS0618` مقصودة في `MerchantInvitationTests.cs` لاستدعاء `MerchantInvitation.Create` المصنّف `[Obsolete]`). *(سابقاً في `2026-12-19`: `75/75`.)*

### API Integration Tests

المشروع `tests/RetailFlow.Api.IntegrationTests` يستخدم `Microsoft.AspNetCore.Mvc.Testing` وSQL Server provider وxUnit، ويضم **`139` ملف `.cs`** (`138` متعقباً على `main` @ `2955cbd` + `PortalF05PlatformMerchantAccountAuthzTests.cs` المحلية؛ مقارنة بـ `101` في لقطة `2026-12-22`).

تشمل التغطية الحالية: startup/health، OpenAPI contract inventory، security headers، host filtering، forwarded headers، exception handling، SPA fallback، catalog/variants/brands، saved products، delivery zones، store lifecycle، auth/MFA/CSRF، BOLA/BFLA/BOPLA، rate limiting (بما فيها اختبارات `Category=LiveRedis` و`SEC01_AuthRateLimiting`)، breached password checks، checkout idempotency، Email Outbox & Brevo webhook، returns، stock counts، financial ledger، وtelemetry redaction.

- **آخر تحقق مستهدف محلي (`2026-12-19`, `Release` ضد LocalDB `MSSQLLocalDB`):** نجح **`2/2`** في `SEC01_AuthRateLimiting` (`SEC01_AuthRateLimiting_CoversRegisterResendAndConfirmEndpoints` و`SEC01_AuthRateLimiting_CoversMfaChallengeAndAcceptInvitationEndpoints`). بقية الشرائح تُنفذ في CI عبر **8 شرائح متوازية** (`matrix.shard: [1..8]`) + `redis-integration` (وفي `2027-01-02` يضم المشروع **`139` ملف `.cs`**، منها `PortalF05PlatformMerchantAccountAuthzTests.cs`).

### Frontend Unit, Component & Browser E2E Tests

- **Vitest (`web/src/`):** **`64` ملف اختبار** (`*.test.*` / `*.spec.*`) ضمن `web/src/`؛ اجتاز `npm --prefix web run typecheck` و`npm --prefix web run lint` محلياً في `2026-12-19`.
- **Playwright E2E & Axe-Core (`web/e2e/`):** **`7` ملفات** (`5` ملفات `.spec.ts` + `e2e-env.ts` + `e2e-env.test.ts`) مع `tests/RetailFlow.E2E.Seeder/`، وتعمل في CI كوظيفة إلزامية على 3 شرائح (`frontend-e2e`).
- **NexaCore homepage request regression:** `StorefrontPage.test.tsx` mounts the storefront under React `StrictMode`, verifies category tiles use `featuredProductImageUrl` rather than issuing a product-list request per category, asserts the page makes only its main-list and deals product reads, and guards against repeat deals/brand reads when the store DTO identity object is refreshed. `store-public.api.test.ts` verifies identical product queries coalesce in-flight, independent abort signals do not cancel another subscriber, immediate StrictMode re-subscription preserves the transport, different query keys remain isolated, and fulfilled responses are fetched fresh on later calls. `PublicStoreCatalogIntegrationTests` verifies representative images for child/root categories. These tests are regression coverage; their passing status must be confirmed by CI for the implementation commit.
- **GAP-018 k6 storefront model:** `retailflow-load-test.js` now models the homepage's concurrent identity/categories/brands/deals/main-list reads with `http.batch`, plus a separately rate-controlled route-coverage scenario for delivery zones and catalog filters. Default workload is 8 homepage loads/minute (40 requests/minute) plus 12 ancillary reads/minute, intentionally below the documented 120 requests/60s default HTTP budget. Increase rates explicitly for controlled capacity/rate-limit exercises; do not interpret a default baseline run as a maximum-capacity test.

### Experiments tests

توجد Unit/SQL Integration/Playwright suites تحت `experiments/IdentitySpike` و`experiments/SessionTransportSpike`. هذه تثبت سلوك التجارب فقط، ولا تنقل إثباتها تلقائياً إلى Product Host.

## 2. بيئة الاختبار في CI

- GitHub Actions على `ubuntu-24.04` (`.github/workflows/ci.yml`).
- SQL Server 2022 container مؤقت (`mcr.microsoft.com/mssql/server:2022-latest`) على port 1433.
- ضبط `RETAILFLOW_CONNECTION`، `ConnectionStrings__RetailFlow`، `RETAILFLOW_TEST_SQLSERVER_CONNECTION`، `RETAILFLOW_TEST_SQLSERVER_EXPECTED_DATA_SOURCE=localhost,1433`، و`RETAILFLOW_IDENTITY_SPIKE_CONNECTION`.
- اختيار SDK من `global.json`.
- تشغيل `RetailFlow.Domain.UnitTests` ثم تقسيم `RetailFlow.Api.IntegrationTests` على **8 shards متوازية** (`matrix.shard: [1..8]`) مع Coverage Guard يتحقق عبر `--list-tests` من عدم وجود تكرار أو نقص مقارنة بالاكتشاف الكامل.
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
- **Browser E2E للمنتج:** في `WP-QA-01` أُعدّت بيئة E2E معزولة بالكامل (`tests/RetailFlow.E2E.Seeder/` مع `E2EDatabaseGuard`، و`web/e2e/e2e-env.ts`، وتشغيل Product Host في وضع `Production` مع SQL Server وRedis 8 TLS). أصبحت وظيفة `frontend-e2e` إلزامية في `ci.yml` عبر 3 شرائح.
  - **Data Protection compatibility:** يستخدم E2E Seeder التسجيل المشترك نفسه الذي يستعمله Product Host لحماية Data Protection Key Ring. قبل إنشاء بيانات الاختبار، ينشئ Seeder مزوداً مستقلاً، يحفظ probe مشفراً في SQL Key Ring، ثم ينشئ Product Host service provider جديداً ويتحقق من فكّه؛ وهذا يمنع اختلاف `IXmlEncryptor` / `IXmlDecryptor` بين عمليات التهيئة والتشغيل. كما تُرفع سجلات Product Host المنقحة من القيم السرية ضمن E2E diagnostics عند الفشل.
  - **Merchant MFA fixture:** يولّد CI قيمة `E2E_MERCHANT_TOTP_SECRET` لكل تشغيل، ويزرعها Seeder عبر `UserManager.SetAuthenticationTokenAsync` حتى يحفظها `ScopedUserStore` مشفرة في `AspNetUserTokens`. يفعّل Seeder `TwoFactorEnabled` و`MfaEnrollmentStatus=Enabled` ويصفّر حالة محاولات/قفل/إعادة استخدام TOTP. اختبارات Merchant Operations تتحقق من MFA verification باستخدام السر نفسه؛ أما تدفق MFA enrollment الكامل فيبقى مغطى بشكل مستقل في `merchant-mfa.spec.ts`. يحفظ Playwright آخر TOTP time-step في ملف مؤقت محلي محمي بقفل ذري حتى لا يعاد استخدام الرمز بعد إعادة تشغيل Worker.
- **Operational Resilience & Live Production Redis:** SQL outage recovery drills، backup/restore drills (`GAP-011`)، واختبار تكامل Redis مُدار في بيئة ممثلة للإنتاج (حيث يغطي `redis-integration` في CI حاوية Redis 8 TLS مؤقتة فقط).

## 5. تفسير نتائج الاختبار

وجود test method لا يثبت أنها نجحت في أحدث run. وجود CI workflow لا يثبت نجاح تشغيل محدد. سجل run ID وcommit SHA والـ artifacts عند اعتماد تقرير جودة.
