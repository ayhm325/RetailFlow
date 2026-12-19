# Runbook النشر — Product Host

**آخر تحديث:** `2026-12-19` | **المصدر:** `feature/security-mfa-ratelimit-sync` @ `b8df5c8`  
**الحالة:** Deployment remains gated on real production services and operational evidence.

## 1. ما نعرفه

- تطبيق ASP.NET Core `net10.0` مع React/TypeScript SPA مبنيّ في `wwwroot` عبر `Dockerfile` أو `scripts/publish-product.ps1`.
- SQL Server عبر EF Core (`RetailFlowDbContext`).
- CI يبني على Ubuntu 24.04 (مع فحص نشر Windows PowerShell 5.1) ويستخدم SQL Server 2022 وRedis 8 TLS containers للاختبارات.
- Production host pipeline يشغل forwarded headers (`ForwardedHeaders`), exception handler, `CorrelationIdMiddleware`, HSTS, HTTPS redirection, security headers, rate limiter, tenant identity scope middleware, authentication/CSRF/authorization.
- Production يفرض fail-closed validation عند `ValidateOnStart()` لكل من: `AllowedHosts`، connection string (بما فيها منع `TrustServerCertificate=True` مع `Mandatory` encryption)، `PlatformSecurity:RequireAdminMfa=true`، `PlatformSecurity:RequireMerchantMfa=true`، `DataProtection:RequireCertificateInProduction=true`، `Email:RequireConfiguredInProduction=true`، و`EmailCooldown:FingerprintKeyBase64`.
- **متطلب Redis في Production (`DependencyInjection.cs` & `RedisAccountRateLimiter.cs`):** خارج `Development` يختار التطبيق `RedisAccountRateLimiter` افتراضياً لتطبيق حدود الحساب وحدود `GlobalLimiter` (`RedisHttpPartitionRateLimiter`) عبر جميع النسخ. إذا غاب الاتصال بـ Redis يفشل بشكل مغلق (`RateLimitServiceUnavailableException` -> `503`) على مسارات المصادقة والدفع والتاجر وكافة التعديلات، بينما تستخدم قراءة الكتالوج العام (`GET`/`HEAD`) وضع `Controlled Degraded Mode` عبر Circuit Breaker، وتُحدّ ملفات SPA الثابتة محلياً دون الاعتماد على Redis؛ ولا يُسمح بتعطيل `RateLimiting:UseRedis=false` خارج `Development`.
- **Redis transport policy (2026-12-18):** خارج `Development` يرفض `ValidateOnStart()` أي Redis connection string دون TLS (`ssl=true`) ومستخدم ACL مسمى غير `default` وكلمة مرور. يستخدم Production Compose خدمة Redis مُدارة خارج الشبكة المحلية عبر `REDIS_CONNECTION_STRING`؛ لا تستخدم Redis plaintext أو حساب `default`.

## 2. ما لا نعرفه من المستودع

توجد قوالب حاوية في المستودع (`Dockerfile`، `deploy/docker-compose.prod.yml`، `deploy/otel-collector-config.yaml`، `deploy/README.md`)، ولكن لا توجد وثيقة أو manifest يثبت بيئة الاستضافة الإنتاجية الفعلية (Target hosting platform)، أو domain/TLS termination، أو reverse proxy (`KnownProxies`/`KnownNetworks`)، أو database hosting/HA، أو managed Redis provisioning، أو secrets manager، أو scale-out topology.

## 3. Release checklist أولي

- [ ] تثبيت commit المراد نشره ونتائج CI (`ci.yml` و`security-controls.yml`).
- [ ] بناء Release artifact من نفس commit (`dotnet restore RetailFlow.slnx --locked-mode` + `dotnet build --configuration Release`).
- [ ] مراجعة EF Core migrations/SQL script (`RetailFlowDbContext`) ومخاطر data migration.
- [ ] مراجعة وتفعيل جدولة النسخ الاحتياطي الآلي (`sql-backup` sidecar: `FULL`/`DIFF`/`LOG` + `CHECKSUM` + `RESTORE VERIFYONLY`)، وتزويد `BACKUP_OFFSITE_COMMAND` (`REQUIRE_OFFSITE_BACKUP=true`) و`BACKUP_CERT_NAME` (`REQUIRE_BACKUP_ENCRYPTION=true`) واعتماد `RPO`/`RTO`، وتنفيذ `scripts/ops/Invoke-SqlRestoreDrill.ps1` على بيئة معزولة.
- [ ] ضبط `RETAILFLOW_CONNECTION` (أو `ConnectionStrings:RetailFlow`) من secret store.
- [ ] توفير Redis مُدار عبر TLS، مع named ACL user محدود بمفاتيح `rl:*` وأوامر `RedisAccountRateLimiter` المطلوبة، وضبط `REDIS_CONNECTION_STRING` و`RateLimiting:HmacKeyBase64` الموحد عبر النسخ؛ والتحقق من TLS hostname/CA والاتصال الفعلي والـ failover متعدد الـ Instances.
- [ ] ضبط `AllowedHosts` بقيم hosts دقيقة.
- [ ] ضبط HTTPS/TLS و`ForwardedHeaders` (`KnownProxies`/`KnownNetworks` أو `ASPNETCORE_FORWARDEDHEADERS_ENABLED` وفق proxy موثوق).
- [ ] تأكيد Data Protection key ring persistence (`PersistKeysToDbContext`) وتزويد شهادة `DataProtection:CertificatePath` (مع `CertificatePassword` و`CertificateThumbprint`) لأن `RequireCertificateInProduction` يفرض الفشل المغلق افتراضياً (`true`)، واستخدام `PreviousCertificates` عند تدوير الشهادات.
- [ ] ضبط `Email:*` (`Email:Provider=Brevo` مع `BrevoApiKey` و`BrevoWebhookSecret` أو `Smtp` مع `EnableSsl=true`، و`PublicBaseUrl` HTTPS) و`EmailCooldown:FingerprintKeyBase64` الموحد عبر النسخ.
- [ ] تحديد سياسة database access أقل صلاحية (`scripts/sql/least-privilege-roles.sql`).
- [ ] التحقق من rate limits وtimeouts وrequest body limits (`1 MiB`).
- [ ] ضبط `OTEL_SIEM_ENDPOINT` و`OTEL_SIEM_TOKEN` في Secret Manager؛ التحقق من authenticated HTTPS event ingestion وalerts وretention؛ لا يعتبر تشغيل Collector دليلاً على وصول البيانات إلى SIEM.
- [ ] التحقق من `/health/live` و`/health/ready` و`/health/ready/details` من deployment environment (التأكد من عدم وجود pending migrations في `database` check ومن صحة `email_outbox`).
- [ ] تنفيذ smoke tests: login, store resolution, catalog, checkout test data, logout.
- [ ] رصد error rate وDB latency وRedis availability وsession behavior.
- [ ] توثيق rollback procedure والـ DB compatibility.

## 4. مبدأ النشر وEF Core Migrations

لا تُطبق migrations تلقائياً في كل instance عند startup. `DatabaseReadinessHealthCheck` يكشف `PendingMigrations` ويعيد `Degraded` في `/health/ready`. الأفضل وجود خطوة release واحدة مضبوطة، review للـ migration، backup، تنفيذ `dotnet-ef database update` (أو idempotent SQL script) من دور migration مخصص، ثم deploy compatible application مع خطة rollback.

## 5. Forwarded Headers

الكود يضع `UseForwardedHeaders()` في أول pipeline ويذكر إعداد App Service Linux (`ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`). لا تفعّل forwarded headers اعتماداً على أي مصدر غير موثوق؛ يجب تقييد `ForwardedHeaders:KnownProxies` / `KnownNetworks` والتأكد أن التطبيق غير مكشوف مباشرة لمسار يسمح بانتحال `X-Forwarded-*`.
