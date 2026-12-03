# SEC-CODE-03 — مواصفة قرار معمارية تحديد المعدل (Rate Limiting Architecture Decision)

**المعرف:** `SEC-CODE-03` (استكمال `SEC-01`)  
**الطبقة (Tier):** `Tier 3 — Security / Architecture / Data Integrity`  
**الفرع / Commit المرجعي:** `feature/security-asvs5-baseline` (`8e026c4`)  
**تاريخ الإعداد:** 2026-12-03  
**الحالة:** **Proposed — Pending Owner Decision & Separate Implementation Work Package** (لا يتضمن هذا المستند أي تنفيذ برمجي).

---

## 1. التنفيذ الحالي في الكود (Current Implementation)

يعتمد النظام حالياً على أربع آليات منفصلة في `src/`، لكل منها وظيفة محددة ولا تغني إحداها عن الأخرى:

1. **IP-Based Fixed Window Rate Limiter** ([ProductHostExtensions.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Api/Hosting/ProductHostExtensions.cs#L124-L187)):
   - `PartitionedRateLimiter` في الذاكرة لكل App Instance (غير موزع).
   - `PermitLimit = 120`، `AuthPermitLimit = 20`، `WindowSeconds = 60`، `QueueLimit = 0`.
   - يُقسم المسارات `/api/stores/{slug}/...` على `store:{slug}:ip:{ip}` (مع بادئة `auth:` للمسارات الحساسة)، وبقية المسارات على `global:ip:{ip}`، ويستثني `/health*`.
2. **Identity Account Lockout** ([DependencyInjection.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Infrastructure/DependencyInjection.cs#L88-L90)):
   - قفل الحساب بعد `5` محاولات كلمة مرور فاشلة لمدة `15` دقيقة (`MaxFailedAccessAttempts = 5`, `DefaultLockoutTimeSpan = 15m`)، وقفل MFA بعد `5` محاولات TOTP/Recovery فاشلة لمدة `15` دقيقة في [AuthService.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Infrastructure/Identity/AuthService.cs#L25-L26).
   - **تمييز جوهري:** قفل الحساب (Account Lockout) يحمي من تخمين كلمة المرور على حساب معروف، لكنه **لا يمنع** استنزاف الموارد (CPU PBKDF2 `220,000` تكرار) أو هجمات الحرمان المتعمد (Attacker-induced Lockout) أو توزيع الطلبات على رموز `reset-password` / `confirm-email`.
3. **Email Cooldown & Durable Outbox (`WP-SEC01-C` / `F-06`)** ([SqlEmailCooldownStore.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Infrastructure/Identity/SqlEmailCooldownStore.cs)):
   - تحمي فقط `forgot-password` و`resend-confirmation` عبر SQL `dbo.EmailCooldownReservations` (`sp_getapplock` + بصمة HMAC-SHA256 للحساب والمستلم بـ `60s`).
4. **Forwarded Headers** ([ProductHostExtensions.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Api/Hosting/ProductHostExtensions.cs#L214)):
   - يعتمد `UseForwardedHeaders()` على الإعداد الافتراضي (Loopback فقط) ما لم تُضبط `KnownProxies`/`KnownNetworks` أو `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`.

---

## 2. الفجوة المثبتة وتغطية المسارات (Proven Gap & Endpoint Coverage)

| المسار الفعلي | الحماية الحالية | الفجوة المثبتة |
|---|---|---|
| `POST /api/stores/{slug}/auth/login` | `AuthPermitLimit=20/60s` لكل `IP` + Lockout `5/15m` | غياب throttling لكل حساب عبر IPs متعددة (Distributed Brute Force / PBKDF2 CPU exhaustion) |
| `POST /api/platform/auth/login` | `AuthPermitLimit=20/60s` لكل `IP` + Lockout `5/15m` + MFA Lockout | نفس الفجوة عبر IPs متعددة وغياب توزيع بين Instances |
| `POST /api/stores/{slug}/auth/register` | `AuthPermitLimit=20/60s` لكل `IP` | لا يوجد حد موزع؛ عرضة لتسجيل آلي من بوتات متعددة الـ IPs |
| `POST /api/stores/{slug}/auth/forgot-password` و`/api/platform/auth/forgot-password` | `AuthPermitLimit=20/60s` لكل `IP` + SQL `EmailCooldown` (`60s`) | مغطى للحسابات الموجودة؛ الحسابات غير الموجودة تعتمد على `IP` limiter فقط |
| `POST /api/stores/{slug}/auth/reset-password` و`/api/platform/auth/reset-password` | `AuthPermitLimit=20/60s` لكل `IP` فقط | لا يوجد throttling لكل حساب/بريد لمنع تخمين التوكن عبر IPs متعددة |
| `POST /api/stores/{slug}/auth/confirm-email` | `AuthPermitLimit=20/60s` لكل `IP` فقط | لا يوجد throttling لكل `UserId` عبر IPs متعددة |
| `POST /api/stores/{slug}/auth/resend-confirmation` | `AuthPermitLimit=20/60s` لكل `IP` + SQL `EmailCooldown` (`60s`) | مغطى بـ `EmailCooldown` |
| `POST /api/stores/{slug}/auth/2fa/*` و`/api/platform/auth/2fa/*` | `AuthPermitLimit=20/60s` لكل `IP` + MFA Lockout `5/15m` (للمصادق عليه) | لا يوجد throttling موزع؛ إعادة تدوير/تأكيد MFA يعتمد على نافذة الذاكرة المحلية |
| تجديد الجلسة (`SqlSessionTicketStore.RenewAsync`) | `PermitLimit=120/60s` لكل `IP` + `LastSeenAtUtc` | لا يوجد حد مخصص لتجديد الجلسات؛ تبقى محمية بحد الـ IP العام |

---

## 3. المراجع الرسمية (Official Sources)
- **OWASP ASVS 5.0.0:** `V4.2` (API Rate Limiting), `V6.3.1` / `V6.3.2` (Anti-automation & Brute-force protection).
- **OWASP API Security Top 10:2023:** `API4:2023` Unrestricted Resource Consumption.
- **Microsoft Learn (.NET 10):** [ASP.NET Core Rate Limiting Middleware](https://learn.microsoft.com/en-us/aspnet/core/performance/rate-limit?view=aspnetcore-10.0) و[Proxy and Load Balancer Configuration](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0).
- **NIST SP 800-63B-4 (July 2025):** Section 5.2.2 (Rate Limiting / Throttling — حد أقصى من المحاولات الفاشلة دون الاعتماد على IP وحده).

---

## 4. تحليل البدائل والقرار المعماري المقترح

| البديل | الوصف | المزايا | العيوب / المخاطر | القرار |
|---|---|---|---|---|
| **Alt 1: In-Memory Only (الحالي)** | `PartitionedRateLimiter` في ذاكرة كل Instance | صفر اعتماديات | ينهار عند تعدد Instances ولا يحمي من هجمات متعددة الـ IPs | مرفوض للإنتاج متعدد الـ Instances |
| **Alt 2: Redis Distributed Rate Limiter** | إضافة Redis cluster لعدادات Rate Limit | سريع جداً | يضيف بنية تحتية جديدة وتكلفة تشغيلية غير معتمدة في RetailFlow (`ADR-002` يعتمد SQL Server) | مؤجل ما لم يثبت اختبار الحمل (`GAP-018`) عجز SQL |
| **Alt 3: SQL-Backed Keyed-Hash Sliding/Fixed Counter + Gateway Edge** | إبقاء `IP` limiter السريع بالذاكرة كخط أول + عدادات SQL Server ذرية بصيغة `HMAC-SHA256` (`Account + Store`) للمسارات الحساسة فقط (`/login`, `/reset-password`, `/confirm-email`, `/2fa/*`) + ضبط `KnownProxies` | متوافق مع SQL Server 2022، لا يضيف Redis، يحمي الخصوصية، ويعمل عبر Instances متعددة | يضيف استعلام SQL واحد في مسارات المصادقة الحساسة فقط (تخفف بـ `Cleanup` دوري) | **موصى به (Recommended)** |

---

## 5. تفاصيل التصميم المقترح (Privacy, Concurrency, Rollback)

1. **الخصوصية ومنع انفجار المفاتيح (Identifier Privacy & Cardinality):**
   - **يُحظر** تخزين البريد النصي أو اسم المستخدم في جدول العدادات أو في السجلات (`Audit:`).
   - تُستخدم بصمة `HMAC-SHA256` مفتاحية (`RateLimit:FingerprintKeyBase64` أو مفتاح مشتق مخصص بطول 64 بايت) على `StoreId + NormalizedEmail` (أو `UserId`)، تماماً مثل نمط `EmailCooldownFingerprintService`.
2. **معالجة الحسابات غير الموجودة ومنع التعداد (Unknown Accounts & Enumeration):**
   - يجب تطبيق نفس استجابة `429 Too Many Requests` (`Retry-After` + `ProblemDetails`) أو تمرير التحقق الزمني الموحد بحيث لا يكشف العداد ما إذا كان الحساب موجوداً أم لا.
   - **منع القفل المتعمد (Attacker-Induced Lockout):** يُفضّل الجمع بين `Account+IP` (حد أضيق) و`Account` (حد أوسع قليلاً مع `Retry-After`) لتقليل قدرة المهاجم على قفل حساب مستخدم شرعي من IP مختلف.
3. **التزامن والمعاملات والتنظيف:**
   - جدول `dbo.AuthRateLimitBuckets` بمفتاح فريد `(Scope, Purpose, KeyHash, WindowStartUtc)` وتحديث ذري عبر `MERGE` أو `UPDATE ... WHERE Count < Limit` داخل معاملة قصيرة، وتنظيف الصفوف المنتهية عبر `MaintenanceBackgroundService` بسقف دفعات (`500 × 10`).
4. **التراجع (Rollback) والاختبارات:**
   - ترحيل EF Core قابل للتراجع (`Down()` يحذف الجدول)، وإمكانية تعطيل البوابة عبر Feature Flag في غير الإنتاج.
   - **معايير القبول:** اختبار `429` عبر IPs متعددة لنفس الحساب، اختبار عدم تسرب البريد في السجلات/الجدول، اختبار التزامن على SQL Server، واختبار `ForwardedHeaders` مع `KnownProxies`.
5. **قرارات المالك المطلوبة قبل التنفيذ:**
   - اعتماد عتبات المحاولات (مثلاً `10` محاولات / `15` دقيقة لـ `Account+IP` و`20` لـ `Account`).
   - اعتماد نموذج الاستضافة (Azure App Service / Reverse Proxy `KnownProxies`) لتأمين `X-Forwarded-For`.
