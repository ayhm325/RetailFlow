# مرجع الإعدادات

**مراجعة provenance:** `2026-12-22` | **اللقطة التفصيلية الأصلية:** `RetailFlow-Audit.zip` (`2026-12-09`, no `.git`) | **مرجع الكود الحالي:** `main` @ `ce338fb0049fae4b23415cc2e7b98248319735b8`

> **تنبيه استخدام:** تفاصيل هذه الوثيقة مستخرجة أصلاً من ZIP لا يحمل branch/SHA، ولا تُعد بحد ذاتها إثباتاً أن كل قيمة إعداد ما زالت مطابقة لأحدث `main`. قبل نشر Production، قارن كل مفتاح مع Options/Validators و`deploy/.env.example` وCompose على commit النشر نفسه. لا تُسجّل أسراراً أو connection strings فعلية هنا.

## 1. إعدادات قاعدة البيانات

| المفتاح | المعنى | المصدر/السلوك |
|---|---|---|
| `RETAILFLOW_CONNECTION` | connection string الأساسي | الأولوية في Runtime عبر `ConnectionStringResolver.ResolveRuntime` |
| `ConnectionStrings:RetailFlow` | بديل connection string | يستخدم إذا لم يُحدد المفتاح السابق |
| Development fallback | local SQL Server | `Server=.;Database=RetailFlowProduct;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True` |

في `Production` (وأي بيئة غير `Development`)، يتحقق `RetailFlowDatabaseOptionsValidator.ValidateOnStart()` عبر `ConnectionStringResolver.ResolveRuntime` باستخدام `SqlConnectionStringBuilder` ويرفض الإقلاع في الحالات التالية (دون كشف أي أسرار):
- غياب كلا المفتاحين أو كونهما فارغين.
- صيغة connection string غير صالحة.
- `Encrypt=False` أو `Encrypt=No` أو `Encrypt=Optional`.
- `TrustServerCertificate=True` عند استخدام `Encrypt=Mandatory`/`True`/`Yes` (أو عند ترك `Encrypt` على القيمة الافتراضية `Mandatory`). يُقبل `Encrypt=Strict` وفق دلالات `Microsoft.Data.SqlClient` (`TDS 8.0`).
- في بيئة CI، يُهيأ حاوي SQL Server 2022 بشهادة TLS موقعة من CA مؤقتة تُضاف إلى مخزن الثقة في النظام (`scripts/ci-start-sqlserver.sh`) مع `Encrypt=True;TrustServerCertificate=False`.

## 2. Host & Forwarded Headers Configuration

| المفتاح | المطلوب / السلوك |
|---|---|
| `AllowedHosts` | مطلوب صراحة خارج `Development`؛ wildcard والقيم المفتوحة (`*`, `.domain`, `0.0.0.0`, `[::]`) مرفوضة عبر `HostFilteringAllowedHostsValidator`. في `appsettings.Development.json` القيمة `localhost;127.0.0.1` |
| `ASPNETCORE_ENVIRONMENT` | يحدد `Development` مقابل `Production` behavior |
| `ForwardedHeaders:Enabled` | تفعيل معالجة `X-Forwarded-For` و`X-Forwarded-Proto` (`ProductHostExtensions.cs`) |
| `ForwardedHeaders:ForwardLimit` | الحد الأقصى لعدد hops (الافتراضي `1`، يجب أن يكون `>= 1`) |
| `ForwardedHeaders:KnownProxies` / `KnownNetworks` | عناوين IP أو شبكات CIDR الموثوقة (يُتحقق من صحتها عند `ValidateOnStart()`) |
| `ASPNETCORE_FORWARDEDHEADERS_ENABLED` | خيار ASP.NET Core في Azure App Service on Linux؛ يجب التحقق من trust boundary قبل استخدامه |

`src/RetailFlow.Api/appsettings.json` الحالي يحتوي `Logging` فقط (`Default: Information`, `Microsoft.AspNetCore: Warning`) ولا يضع `AllowedHosts` أو connection string.

## 3. Rate Limiting (HTTP & Per-Account / Redis)

### أ. HTTP Global & Concurrency Rate Limiting (`ProductHostExtensions.cs`)

| المفتاح | الافتراضي | الوصف والتحقق |
|---|---|---|
| `RateLimiting:PermitLimit` | `120` | الحد العام لكل نافذة (`>= 1` عبر `RateLimitingOptionsValidator`) |
| `RateLimiting:AuthPermitLimit` | `20` | حد المسارات الحساسة (`/auth/login`, `/auth/register`, `/auth/forgot-password`, `/auth/reset-password`, `/auth/confirm-email`, `/auth/resend-confirmation`, `/auth/2fa/`) |
| `RateLimiting:WindowSeconds` | `60` | طول النافذة بالثواني (`>= 1`) |
| `RateLimiting:HealthPermitLimit` | `30` | حد طلبات `/health/*` باستثناء `/health/live` لكل IP ولكل App Instance (`>= 1`) |
| `RateLimiting:HealthWindowSeconds` | `60` | نافذة محدد Health readiness بالثواني (`>= 1`) |
| `RateLimiting:ExpensiveConcurrencyLimit` | `20` | حد التزامن لسياسة `"expensive-order"` (`>= 1`) |

ملاحظة تشغيلية: `/health/live` لا يخضع للمحدد العام حتى لا تفشل liveness بسبب ازدحام probes. بقية مسارات `/health/*` تستخدم محدداً محلياً لكل instance؛ لا تعتبره حداً موزعاً بين عدة نسخ، واستخدم WAF/API Gateway عند الحاجة إلى حصة مشتركة.

### ب. Account Rate Limiting (`DependencyInjection.cs`, `InMemoryAccountRateLimiter.cs`, `RedisAccountRateLimiter.cs`)

| المفتاح | الافتراضي | الوصف والتحقق |
|---|---|---|
| `RateLimiting:AccountAuthPermitLimit` | `10` | حد محاولات المصادقة لكل حساب+IP (`>= 1`) |
| `RateLimiting:AccountGlobalPermitLimit` | `30` | الحد العام لكل حساب عبر جميع IPs (`>= 1`) |
| `RateLimiting:HmacKeyBase64` | اختياري في `Development`؛ **إلزامي** خارج `Development` (`Staging`/`Production`/غيرها) | مفتاح HMAC-SHA256 بترميز Base64 (`>= 32` بايت) لتسمية مفاتيح الحصص؛ إذا غاب في `Development` يُولّد مفتاح عشوائي عند التشغيل |
| `RateLimiting:UseRedis` | `false` افتراضياً في `Development`؛ **ممنوع تعطيله** خارج `Development` | يتحكم في اختيار `RedisAccountRateLimiter` مقابل `InMemoryAccountRateLimiter`؛ أي قيمة `"false"` خارج `Development` تفشل التحقق عند الإقلاع (`ValidateOnStart()`) |
| `RateLimiting:RedisConnectionString` (أو `ConnectionStrings:Redis`) | اختياري في `Development`؛ **إلزامي** خارج `Development` | سلسلة اتصال Redis؛ تُقرأ من `RateLimiting:RedisConnectionString` ثم `ConnectionStrings:Redis` ويُتحقق من صيغتها عبر `ConfigurationOptions.Parse()` عند الإقلاع دون كشف الأسرار |
| **Redis Production transport** | **إلزامي خارج `Development`** | يجب أن تحتوي سلسلة الاتصال على `ssl=true` و`user=<named-acl-user>` و`password=<secret>`؛ يرفض الإقلاع TLS المعطل أو المستخدم `default` أو غياب كلمة مرور ACL |
| `deploy/docker-compose.prod.yml` | Managed Redis خارجي | يتطلب `REDIS_CONNECTION_STRING`؛ لم يعد Compose يشغل Redis داخلياً بكلمة مرور فقط. استخدم Secret Manager، private networking، TLS، ومستخدم ACL محدوداً بمفاتيح وأوامر rate limiting فقط |

**آلية اختيار المحدّد في `DependencyInjection.cs` (`REDIS-WP-01`):**
- **خارج `Development` (`Staging`, `Production`, وأي بيئة غير `Development`):** `RedisAccountRateLimiter` إلزامي ولا يُسمح إطلاقاً بـ `InMemoryAccountRateLimiter`. يفشل الإقلاع إذا كان `RateLimiting:UseRedis=false` أو غابت/تعطلت صيغة سلسلة اتصال Redis أو غاب `RateLimiting:HmacKeyBase64`. يُستخدم `AbortOnConnectFail=false` لإعادة الاتصال التلقائي، ويفشل التشغيل مغلقاً (`503 rate_limit_unavailable`) عند انقطاع Redis.
- **في `Development`:** يُستخدم `InMemoryAccountRateLimiter` ما لم يكن `RateLimiting:UseRedis=true` أو وُجدت سلسلة اتصال Redis (مع إمكانية التعطيل الصريح عبر `RateLimiting:UseRedis=false`).
- *(ملاحظة معمارية: `GlobalLimiter` HTTP في `ProductHostExtensions.cs` يستخدم `RedisHttpPartitionRateLimiter` عبر Redis عندما يكون متصلاً أو خارج `Development`، ويفشل مغلقاً `503` عند انقطاعه؛ بينما يستخدم محددات الذاكرة المحلية في `Development` دون Redis.)*

## 4. Breached Password Check (`BreachedPassword` / HIBP)

> **ملاحظة:** اسم القسم الفعلي في الكود (`DependencyInjection.cs` و`HibpCompromisedPasswordChecker.cs`) هو `BreachedPassword`.

| المفتاح | الافتراضي | الوصف والتحقق |
|---|---|---|
| `BreachedPassword:Enabled` | `false` في `Development`؛ **`true` افتراضياً خارج `Development`** ما لم يُضبط صراحة | تفعيل فحص كلمات المرور عبر HIBP Pwned Passwords Range API v3 (k-Anonymity 5-char SHA-1 prefix + `Add-Padding: true`)؛ يفشل مغلقاً (`503 password_screening_unavailable`) عند التفعيل وفشل المصدر |
| `BreachedPassword:BaseAddress` | `https://api.pwnedpasswords.com/` | يجب أن يكون URI مطلقاً بصيغة `https://` (`BreachedPasswordOptionsValidator`) |
| `BreachedPassword:TimeoutMilliseconds` | `5000` | مهلة الطلب بالمللي ثانية (تُقيّد برمجياً بين `250` و`15000`) |

## 5. Email, EmailOutbox, Platform MFA & Data Protection

### أ. Email Provider & Delivery (`EmailDelivery.cs`, `BrevoEmailSender.cs`)

| المفتاح | الافتراضي / القيد | المعنى |
|---|---|---|
| `Email:Provider` | `Smtp` للحفاظ على التوافق؛ القيم المدعومة: `Smtp` أو `Brevo` | يختار محول الإرسال خلف `IRetailFlowEmailSender` دون تغيير `EmailOutbox` |
| `Email:PublicBaseUrl` | إلزامي في `Production` (`https://`) | الأصل الموثوق لبناء روابط استعادة كلمة المرور وتأكيد البريد ودعوات التاجر (بدون بيانات اعتماد أو query/fragment) |
| `Email:FromAddress` | عنوان مرسل صالح ومسجل/متحقق لدى Brevo عند استخدامه | عنوان `From` للرسائل |
| `Email:FromName` | `RetailFlow` | الاسم الظاهر للمرسل |
| `Email:BrevoApiKey` | اختياري في `Development`؛ إلزامي في `Production` عند `Provider=Brevo` | مفتاح Brevo API؛ سرّ يجب تمريره عبر User Secrets أو متغيرات البيئة/Secret Manager، ويحظر حفظه في Git أو تسجيله في Logs |
| `Email:BrevoWebhookSecret` | اختياري في `Development`؛ مطلوب لتفعيل `POST /api/webhooks/email/brevo` | سر مصادقة Bearer token لـ Webhook حظر البريد (يفشل مغلقاً بـ `503` عند غيابه و`401` عند عدم تطابقه عبر `FixedTimeEquals`) |
| `Email:TimeoutSeconds` | `15` (النطاق `1..120`) | مهلة طلب HTTPS إلى Brevo أو مهلة إرسال SMTP |
| `Email:SmtpHost` / `SmtpPort` / `EnableSsl` / `Username` / `Password` | `SmtpPort`: `587` (`1..65535`)، `EnableSsl`: `true` | تستخدم فقط عند `Provider=Smtp`؛ يجب توفير `Username` و`Password` معاً عند استخدام مصادقة SMTP، ويفرض `EnableSsl=true` في `Production` |
| `Email:RequireConfiguredInProduction` | `true` | يفشل startup (fail-closed) عند غياب إعدادات المزود المختار أو `PublicBaseUrl` أو عنوان المرسل الصالح |

**Brevo transport:** يستخدم `POST https://api.brevo.com/v3/smtp/email` عبر HTTPS، مع مفتاح `api-key` في Header ومحتوى `textContent`. لا يتطلب إضافة SDK أو PackageReference. يرسل النظام مع كل طلب Outbox قيمة `EmailOutboxMessages.Id` نفسها كـ `headers.idempotencyKey` عبر جميع المحاولات؛ ويُعامل رد `duplicate_parameter` على أنه قبول سابق للطلب. توثّق Brevo مهلة idempotency مقدارها 30 دقيقة، لذلك هذا يقلل التكرار ولا يحقق ضمان `exactly-once` شاملاً. استجابات `408` و`429` و`5xx` تعامل كأخطاء قابلة لإعادة المحاولة؛ أخطاء `4xx` الأخرى دائمة وتذهب إلى `DeadLetter` بعد تصنيفها. قبول Brevo للطلب لا يثبت وصول الرسالة إلى Inbox؛ Webhooks وBounce/Complaint Suppression تبقى عملاً منفصلاً.

### ب. Email Outbox (`EmailOutboxOptions.cs`, `EmailOutboxProcessor.cs`)

| المفتاح | الافتراضي | النطاق المسموح (`ValidateOnStart`) |
|---|---|---|
| `EmailOutbox:PollIntervalMilliseconds` | `2000` | `10..60000` |
| `EmailOutbox:MaxConcurrentDeliveries` | `4` | `1..32` |
| `EmailOutbox:MaxAttempts` | `5` | `1..20` |
| `EmailOutbox:LeaseSeconds` | `150` | بين `Email:TimeoutSeconds + 15` و`3600` |
| `EmailOutbox:MinimumResponseMilliseconds` | `100` | `0..5000` في `Development`، و`100..5000` خارجها |
| `EmailOutbox:RetryDelaySeconds` | `[30, 120, 600, 1800]` | مصفوفة غير فارغة، كل عنصر `1..86400` ثانية |

### ج. Email Cooldown, Platform MFA & Data Protection

| المفتاح | المعنى |
|---|---|
| `EmailCooldown:FingerprintKeyBase64` | مفتاح HMAC-SHA256 (`64` بايت Base64) لبصمات `EmailCooldownReservations`؛ **إلزامي** وموحد عبر جميع النسخ خارج `Development` عبر `ValidateOnStart()`، وفي `Development` فقط يستخدم بديلاً حتمياً مع تحذير بدء التشغيل (`ADR-008`) |
| `EmailCooldown:CleanupBatchSize` / `MaxCleanupBatchesPerSweep` | الافتراضي `500` صف/دفعة (`1..500`) و`10` دفعات/جولة (`1..10`) |
| `EmailCooldown:PasswordReset` / `EmailCooldown:EmailConfirmation` (`PerAccountSeconds`, `PerRecipientSeconds`) | الافتراضي `60` ثانية ضمن النطاق `1..1800` |
| `PlatformSecurity:RequireAdminMfa` / `PlatformSecurity:RequireMerchantMfa` | الافتراضي `true` لكليهما؛ يفرض MFA على `PlatformAdmin` و`MerchantOwner`، ويرفض بدء التشغيل خارج `Development` إذا عُيّن أي منهما إلى `false` عبر `PlatformSecurityOptionsValidator` |
| `DataProtection:CertificatePath` / `CertificatePassword` / `CertificateThumbprint` | شهادة X.509 لتشفير مفاتيح Data Protection في SQL Server (`DataProtectionSetup.cs`) |
| `DataProtection:PreviousCertificates` | قائمة شهادات سابقة لفك تشفير المفاتيح التاريخية أثناء تدوير الشهادة |
| `DataProtection:DefaultKeyLifetimeDays` | الافتراضي `90` (مقيد بين `7` و`365`) |
| `DataProtection:RequireCertificateInProduction` | الافتراضي `true`؛ شهادة X.509 إلزامية في `Production` |
| سياسة كلمات المرور (`DependencyInjection.cs` / `RetailFlowPasswordValidator.cs` / `RetailFlowPasswordHasher.cs`) | الحد الأدنى `15` Unicode Code Points والأقصى `128` Unicode Code Points في `RetailFlowPasswordValidator` (وحد داخلي `1024` UTF-16 في `RetailFlowPasswordHasher`)، تطبيع Unicode NFC، قفل الحساب بعد `5` محاولات لمدة `15` دقيقة، صلاحية رمز البريد `30` دقيقة |

## 6. Cookie / Session

اسم الكوكي `__Host-RetailFlow.Session` و`SlidingExpiration = true` محددان برمجياً في `ProductHostExtensions.cs`، بينما تُضبط مدد الجلسات (Idle / Absolute) حسب الدور في `SqlSessionTicketStore.cs`: `PlatformAdmin` (`1h` / `8h`)، `MerchantOwner` (`4h` / `24h`)، `Customer` (`12h` / `7d`)، وليست مفاتيح مقروءة من config الحالي.

## 7. Secrets

- لا تضع connection strings أو passwords أو Redis credentials أو Data Protection key material في Git.
- استخدم Secret Manager محلياً وmanaged secret store للبيئات الحية.
- امنع طباعة ticket values وpassword hashes وPII في logs.
- دوّر credentials وفق سياسة موثقة.

## 8. Configuration example (placeholders only)

```json
{
  "ConnectionStrings": {
    "RetailFlow": "<SECRET_STORE_OR_LOCAL_SQL_CONNECTION>",
    "Redis": "<SECRET_STORE_REDIS_CONNECTION>"
  },
  "AllowedHosts": "<EXPLICIT_HOSTNAME>"
}
```

المثال توضيحي؛ لا تنسخه حرفياً إلى Production.
