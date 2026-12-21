# Runbook النشر — Product Host

**آخر تحديث:** `2026-12-20` | **المصدر:** `main` @ `99a4c134`؛ SEC-BACKUP-01 feature branch code @ `7e924ef`  
**الحالة:** Deployment remains gated on real production services and operational evidence.

> **Current repository pointer (2026-12-22):** `main` @ `ce338fb0049fae4b23415cc2e7b98248319735b8`. The backup/security evidence below remains tied to the recorded implementation SHA and CI run; this pointer is not a fresh production deployment validation. Keep live certificates, managed Redis, SQL TLS, off-site backup, restore, RPO/RTO, and operator handoff as release gates.

## SEC-BACKUP-01 — Backup Script Controls (Code Verified; Production Pending)

The current backup scripts treat Manifest and schedule-state files as untrusted data. The fixed helper allowlists fields and bounds record size; Manifest-controlled paths must resolve to an existing regular file in the expected backup-type directory. Retention performs an all-record preflight before deletion and takes the same `backup.lock` as backup/off-site retry. Invalid Manifest state is surfaced through `retailflow_backup_manifest_validation_status`; new FULL/DIFF operations fail closed, while LOG mode may continue to preserve the SQL transaction-log chain. `sqlcmd` receives its password via `SQLCMDPASSWORD`, not `-P`.

CI evidence: [RetailFlow CI #815](https://github.com/ayhm325/RetailFlow/actions/runs/50602625905) on code SHA `7e924ef`; Backup Operations `30/30`. This verifies the repository test harness only. It does not prove production backup-certificate provisioning, a real off-site upload, immutable retention, or a live restore.

**Operational caveats:**
- SQL Server and the backup sidecar currently mount the same `sql-backups` volume. A compromised writer with access to that volume could alter metadata; parsing/path validation does not cryptographically authenticate the manifest.
- `BACKUP_LOG_RETENTION_DAYS` is enforced by `scripts/ops/retention-sql.sh` (defaulting to `BACKUP_RETENTION_DAYS` when unset). Do not change retention windows until RPO/RTO and recovery-chain requirements are approved.
- SQL Server 2022 Linux TLS server-certificate configuration and CA trust must be completed for the API and backup sidecar. Do not enable `TrustServerCertificate=True` as a workaround.
- The SQL backup encryption certificate/Database Master Key and secure private-key recovery must be provisioned before relying on `REQUIRE_BACKUP_ENCRYPTION=true`.

See [SEC-BACKUP-01 implementation record](../06-security/SEC-BACKUP-01-Implementation-Record-2026-12-20.md) for detailed evidence and official references.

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
- [ ] توثيق rollback procedure والـ DB compatibility — راجع [`deploy/README.md` §4 Rollback Procedure](../../deploy/README.md#4-rollback-procedure-p3-07).

## 4. مبدأ النشر وEF Core Migrations

لا تُطبق migrations تلقائياً في كل instance عند startup. `DatabaseReadinessHealthCheck` يكشف `PendingMigrations` ويعيد `Degraded` في `/health/ready`. الأفضل وجود خطوة release واحدة مضبوطة، review للـ migration، backup، تنفيذ `dotnet-ef database update` (أو idempotent SQL script) من دور migration مخصص، ثم deploy compatible application مع خطة rollback.

## 5. Forwarded Headers

الكود يضع `UseForwardedHeaders()` في أول pipeline، ويرفض `FORWARDEDHEADERS_ENABLED` و`ASPNETCORE_FORWARDEDHEADERS_ENABLED` خارج `Development`. يجب تفعيل `ForwardedHeaders:Enabled=true` حصرياً مع قائمة صريحة من `ForwardedHeaders:KnownProxies` أو `ForwardedHeaders:KnownNetworks` (مثلاً IP حاوية Nginx الثابت `172.28.0.10` في `deploy/docker-compose.prod.yml`) والتأكد أن التطبيق غير مكشوف مباشرة لمسار يسمح بانتحال `X-Forwarded-*`. راجع [Production-HTTPS-Deployment-Guide.md](./Production-HTTPS-Deployment-Guide.md).
