# Runbook النشر — Product Host

**آخر تحديث:** `2026-12-04` | **الفرع:** `feature/wp-b-supply-chain` | **HEAD:** `1a20b7a6d95e46837a7afdd270742c3213be1dcd`  
**الحالة:** Deployment design incomplete — لا توجد deployment manifests في baseline.

## 1. ما نعرفه

- تطبيق ASP.NET Core `net10.0`.
- SQL Server عبر EF Core (`RetailFlowDbContext`).
- CI يبني على Ubuntu 24.04 ويستخدم SQL Server 2022 container للاختبارات.
- Production host pipeline يشغل forwarded headers (`ForwardedHeaders`), exception handler, `CorrelationIdMiddleware`, HSTS, HTTPS redirection, security headers, rate limiter, tenant identity scope middleware, authentication/CSRF/authorization.
- Production يفرض fail-closed validation عند `ValidateOnStart()` لكل من: `AllowedHosts`، connection string، `PlatformSecurity:RequireAdminMfa=true`، `DataProtection:RequireCertificateInProduction=true`، `Email:RequireConfiguredInProduction=true`، و`EmailCooldown:FingerprintKeyBase64`.
- **متطلب Redis في Production (`DependencyInjection.cs` & `RedisAccountRateLimiter.cs`):** خارج `Development` يختار التطبيق `RedisAccountRateLimiter` افتراضياً لتطبيق حدود الحساب (`IAccountRateLimiter`) عبر جميع النسخ. إذا غاب الاتصال بـ Redis يفشل بشكل مغلق (`RateLimitServiceUnavailableException`) على المسارات المحمية ما لم يُضبط `RateLimiting:UseRedis=false` (غير موصى به في multi-instance Production).

## 2. ما لا نعرفه من المستودع

لا توجد وثيقة أو manifest يثبت Target hosting platform، domain/TLS termination، reverse proxy، database hosting/HA، managed Redis provisioning، secrets manager، scale-out topology، deployment slots، backup/restore أو rollback process.

## 3. Release checklist أولي

- [ ] تثبيت commit المراد نشره ونتائج CI (`ci.yml` و`security-supply-chain.yml`) عليه.
- [ ] بناء Release artifact من نفس commit (`dotnet restore RetailFlow.slnx --locked-mode` + `dotnet build --configuration Release`).
- [ ] مراجعة EF Core migrations/SQL script (`RetailFlowDbContext`) ومخاطر data migration.
- [ ] أخذ backup صالح واختبار restore قبل تطبيق أي migration.
- [ ] ضبط `RETAILFLOW_CONNECTION` (أو `ConnectionStrings:RetailFlow`) من secret store.
- [ ] توفير Redis حي وضبط `RateLimiting:RedisConnectionString` (أو `ConnectionStrings:Redis`) و`RateLimiting:HmacKeyBase64` الموحد عبر النسخ؛ والتحقق من الاتصال الفعلي.
- [ ] ضبط `AllowedHosts` بقيم hosts دقيقة.
- [ ] ضبط HTTPS/TLS و`ForwardedHeaders` (`KnownProxies`/`KnownNetworks` أو `ASPNETCORE_FORWARDEDHEADERS_ENABLED` وفق proxy موثوق).
- [ ] تأكيد Data Protection key ring persistence (`PersistKeysToDbContext`) وتزويد شهادة `DataProtection:CertificatePath` (مع `CertificatePassword` و`CertificateThumbprint`) لأن `RequireCertificateInProduction` يفرض الفشل المغلق افتراضياً (`true`)، واستخدام `PreviousCertificates` عند تدوير الشهادات.
- [ ] ضبط `Email:*` (SMTP + `EnableSsl=true` + `PublicBaseUrl` HTTPS) و`EmailCooldown:FingerprintKeyBase64` الموحد عبر النسخ.
- [ ] تحديد سياسة database access أقل صلاحية (`scripts/sql/least-privilege-roles.sql`).
- [ ] التحقق من rate limits وtimeouts وrequest body limits (`1 MiB`).
- [ ] التحقق من `/health/live` و`/health/ready` و`/health/ready/details` من deployment environment (التأكد من عدم وجود pending migrations في `database` check ومن صحة `email_outbox`).
- [ ] تنفيذ smoke tests: login, store resolution, catalog, checkout test data, logout.
- [ ] رصد error rate وDB latency وRedis availability وsession behavior.
- [ ] توثيق rollback procedure والـ DB compatibility.

## 4. مبدأ النشر وEF Core Migrations

لا تُطبق migrations تلقائياً في كل instance عند startup. `DatabaseReadinessHealthCheck` يكشف `PendingMigrations` ويعيد `Degraded` في `/health/ready`. الأفضل وجود خطوة release واحدة مضبوطة، review للـ migration، backup، تنفيذ `dotnet-ef database update` (أو idempotent SQL script) من دور migration مخصص، ثم deploy compatible application مع خطة rollback.

## 5. Forwarded Headers

الكود يضع `UseForwardedHeaders()` في أول pipeline ويذكر إعداد App Service Linux (`ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`). لا تفعّل forwarded headers اعتماداً على أي مصدر غير موثوق؛ يجب تقييد `ForwardedHeaders:KnownProxies` / `KnownNetworks` والتأكد أن التطبيق غير مكشوف مباشرة لمسار يسمح بانتحال `X-Forwarded-*`.
