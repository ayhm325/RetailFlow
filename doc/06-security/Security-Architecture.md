# معمارية الأمن والهوية

**نطاق الوثيقة:** Product Host الأساسي في `src/` وواجهة React/TypeScript تحت `web/` (تحديث المراجعة: `2026-12-16` على فرع `feature/merchant-dashboard-completeness` بعد تنفيذ `WP-SEC-A..E`). يشمل: فرض `IsSameOriginIfPresent` على جميع الطلبات غير الآمنة (بما فيها المجهولة)، `Clear-Site-Data: "cookies", "storage"` عند تسجيل الخروج، `MerchantOwner` MFA، وتوزيع `GlobalLimiter` عبر Redis ببصمات `HMAC-SHA256`. راجع [Incident-Response-Runbook.md](../08-operations/Incident-Response-Runbook.md) للتشغيل والاستجابة للحوادث.

## 0. مخططات المعمارية وتدفقات الحماية (Mermaid Diagrams)

### أ. حدود الثقة والمكونات (`Trust Boundaries`)

```mermaid
flowchart LR
    subgraph Untrusted["Client / Browser (Untrusted)"]
        Client["Customer / MerchantOwner / PlatformAdmin"]
    end

    subgraph Edge["HTTP Edge & Middleware Pipeline"]
        Proxy["Reverse Proxy"]
        Pipe["ForwardedHeaders -> ExceptionHandler -> BodyLimit (1MiB) -> SecurityHeaders -> RateLimiter -> IdentityScope -> Auth -> CSRF -> AuthZ"]
    end

    subgraph Host["RetailFlow Product Host (.NET 10)"]
        Endpoints["Auth, Store, Merchant, Platform Endpoints"]
        Workers["Workers (EmailOutbox, Maintenance, Retention)"]
    end

    subgraph External["Data & External Services"]
        SQL["SQL Server 2022 (Users, SessionTickets, EmailOutbox, DataProtectionKeys)"]
        Redis["Redis (StackExchange.Redis 3.5.0)"]
        HIBP["HIBP Range API v3 (k-Anonymity)"]
        SMTP["SMTP Server (SmtpEmailSender)"]
    end

    Client --> Proxy
    Proxy --> Pipe
    Pipe --> Endpoints
    Endpoints --> SQL
    Endpoints --> Redis
    Endpoints --> HIBP
    Workers --> SQL
    Workers --> SMTP
```

### ب. تدفق المصادقة والجلسات وتحديد المعدل الموزع (`Auth, Session & Redis Rate Limiting`)

```mermaid
sequenceDiagram
    participant C as Client
    participant E as AuthEndpoints
    participant RL as IAccountRateLimiter
    participant R as RedisAccountRateLimiter
    participant A as AuthService
    participant DB as SQL Server

    C->>E: POST /auth/register or /login or /reset-password
    E->>RL: EnforceAsync(operation, scopeKey, email, remoteIp)
    alt Production or UseRedis=true
        RL->>R: Lua Sliding Window + TTL (HMAC-SHA256 keys)
        alt Redis unavailable or disconnected
            R-->>E: RateLimitServiceUnavailableException -> HTTP 503 (Retry-After: 5)
        else Limit exceeded
            R-->>E: RateLimitExceededException -> HTTP 429 (Retry-After)
        else Allowed
            R-->>E: Allowed
        end
    else UseRedis=false or Non-Production without Redis
        RL-->>E: InMemoryAccountRateLimiter
    end
    E->>A: Execute auth operation (RequireConfirmedEmail=true)
    alt /auth/register (new or duplicate email)
        A->>DB: New user -> EmailConfirmation in EmailOutbox (duplicate -> null)
        E-->>C: HTTP 200 OK (non-enumerating message, no session issued)
    else /auth/login (confirmed & valid, TOTP for PlatformAdmin)
        A->>DB: Store encrypted ticket in SqlSessionTicketStore (RowVersion)
        E-->>C: Set-Cookie __Host-RetailFlow.Session
    end
```

### ج. التحقق من كلمة المرور وفحص HIBP (`Password Policy & HIBP k-Anonymity`)

```mermaid
flowchart TD
    In["Password Input"] --> NFC["Normalize Unicode FormC (NFC)"]
    NFC --> Len{"Rune Count 15..128?"}
    Len -- No --> RejLen["Reject (PasswordTooShort / PasswordTooLong)"]
    Len -- Yes --> Local["Check CommonAndProductBlocklist, Account Identifiers, Repeated/Sequential"]
    Local -- Match --> RejLocal["Reject (PasswordTooCommon / MatchesAccountInfo / Predictable)"]
    Local -- Pass --> HIBP["HibpCompromisedPasswordChecker (Enabled?)"]
    HIBP -- Disabled --> Hash["RetailFlowPasswordHasher (Identity V3 PBKDF2-SHA512 220k)"]
    HIBP -- Enabled --> Prefix["SHA-1 5-char prefix + Add-Padding: true (5s default timeout)"]
    Prefix -- Compromised --> RejHibp["Reject (PasswordTooCommon)"]
    Prefix -- Upstream Error / Timeout / Malformed --> FailClosed["Fail-Closed (ServiceUnavailable -> Reject)"]
    Prefix -- Not Compromised --> Hash
```

## 1. Authentication

- Store users ينتمون إلى `StoreId` ويستخدمون Customer أو MerchantOwner.
- PlatformAdmin مستخدم global حيث StoreId null.
- `AuthService` يبحث عن المستخدم باستخدام `StoreId + NormalizedEmail` أو منصة بدون StoreId.
- كلمة المرور تُخزّن عبر `RetailFlowPasswordHasher` بصيغة ASP.NET Core Identity V3 (PBKDF2-HMAC-SHA512 بـ `220,000` تكرار) مع توافق التجزئات القديمة `v1.` والترقية التلقائية عند الدخول، وتطبيع Unicode NFC، وإرجاع `SuccessRehashNeeded` عند مطابقة تجزئة قديمة غير مطبّعة (سواء `v1.` أو `V3`).
- سياسة كلمات المرور المركزية (`DependencyInjection.cs` + `RetailFlowPasswordValidator.cs` + `HibpCompromisedPasswordChecker.cs`) متوافقة مع إرشادات NIST SP 800-63B-4 (`D-02`): حد أدنى `15` نقطة ترميز Unicode (`Rune`) وحد أقصى `128` نقطة ترميز (`MaxPasswordCodePoints = 128`) مع تطبيع `NFC`، دون قيود تركيب أحرف مصطنعة، مع السماح بالمسافات وUnicode، وحظر كلمات المرور الشائعة/المخترقة ومطابقات البريد والاسم والأنماط المتكررة، وفحص `HIBP` عبر `k-Anonymity` (`Add-Padding: true` ومهلة افتراضية `5000ms` وسلوك `fail-closed` عند تعطل الخدمة)، ودون انتهاء صلاحية دوري تعسفي، مع حماية قفل الحساب (`5` محاولات / `15` دقيقة).
- تأكيد البريد الإلكتروني ومنع تعداد الحسابات (`D-03` + `D-04`): `options.SignIn.RequireConfirmedEmail = true` مفروض في `DependencyInjection.cs`؛ مسار `POST /auth/register` يعيد دائماً `200 OK` برسالة عامة غير كاشفة (`"If this address can be registered, further instructions will be sent."`) دون إصدار جلسة قبل تأكيد البريد، ويدرج `EmailConfirmation` في `EmailOutbox`، بينما يعيد البريد المكرر `null` في `AuthService.RegisterCustomerAsync` دون إنشاء حساب مكرر أو جلسة أو إغراق `EmailOutbox`.
- التوثيق متعدد العوامل والبريد (`D-05` + `D-06`): التوثيق الثنائي عبر TOTP مفروض لكل من `PlatformAdmin` (`RequireAdminMfa = true`) و`MerchantOwner` (`RequireMerchantMfa = true` عبر `MfaChallenges` في `AuthService`/`AuthEndpoints`) خارج `Development` (بينما `Passkeys` و`Customer` MFA مؤجلان). تتوفر آلية `EmailOutbox` مع `SmtpEmailSender` و`BrevoEmailSender` + نقطة `POST /api/webhooks/email/brevo` (`EmailSuppressions`)؛ ولا يثبت ذلك تزويد بيانات الاعتماد الإنتاجية أو DNS.
- توحيد استجابات فشل المصادقة (`SEC-03` في `AuthEndpoints.MapFailedSignIn` + `AuthService`): جميع حالات الفشل قبل إثبات كلمة المرور أو عند القفل (`UnknownUser`, `WrongPassword`, `LockedOut`, `Inactive`, `NotAllowed`) تعيد استجابة موحدة `401 Unauthorized` (`Invalid credentials` / `Email or password is invalid.`) دون كشف حالة القفل أو التفعيل للعميل غير المصادق عليه، مع الإبقاء على `AuthSignInOutcome` الدقيق في سجلات التدقيق الداخلية، والحفاظ على تدفق `RequiresTwoFactor` (`401 Two-factor authentication required`) وتدفق `MfaEnrollmentRequired` لـ `PlatformAdmin` بعد صحة كلمة المرور. كما ينفذ `AuthService` تحققاً وهمياً (`VerifyDummyPassword`) عبر `IPasswordHasher` المسجل لتقليل التباين الزمني (`Reduced Timing Discrepancy`؛ لا يُعد ضماناً رياضياً ضد جميع هجمات التوقيت أو حالات التسجيل المكرر).
- Cookie Authentication يصدر principal يحتوي NameIdentifier, Email, Name, Role و`store_id` عند وجوده.
- SQL ticket store يستخدم `ITicketStore`.

**CODE:** `AppUser.cs`, `AuthService.cs`, `RetailFlowPasswordHasher.cs`, `AuthEndpoints.cs`, `SqlSessionTicketStore.cs`.

## 2. Cookie configuration

| Property | Value in Product Host |
|---|---|
| Name | `__Host-RetailFlow.Session` |
| HttpOnly | true |
| SecurePolicy | Always |
| SameSite | Lax |
| Path | `/` |
| Domain | غير مضبوط في الكود المعاين، وهو مناسب لشرط `__Host-` |
| SlidingExpiration | true (مقيد بالمهلة المطلقة `AbsoluteExpiresAtUtc`) |
| ExpireTimeSpan | idle/absolute حسب الدور: `PlatformAdmin` (`1h`/`8h`)، `MerchantOwner` (`4h`/`24h`)، `Customer` (`12h`/`7d`) |
| Ticket storage | SQL Server عبر `SqlSessionTicketStore` (`CreatedAtUtc`, `AbsoluteExpiresAtUtc`, `ExpiresAtUtc`, `LastSeenAtUtc`) |

لا تعني هذه القيم أن إدارة الجلسات كاملة؛ راجع فجوات rotation/revocation/cleanup/Data Protection في `10-open-items`.

## 2A. HTTP Preconditions — Cart, Orders and Merchant Catalog (`If-Match`)

- جميع `If-Match` في Cart وCustomer/Merchant Order mutation routes، وكذلك Merchant Category/Product/Inventory/Delivery-Zone mutations، تمر عبر `IfMatchHeaderParser` و`IfMatchPrecondition`؛ لا تستخدم المسارات الحالية parser نصياً يختار أول tag.
- تُقبل Strong ETags فقط للمقارنة. Weak ETag لا يحقق الشرط (`412`)، والرأس غير القابل للتحليل يعيد `400`، وشرط التعديل الإلزامي المفقود يعيد `428`، وعدم تطابق أي Strong ETag يعيد `412`.
- تدعم قوائم Strong ETags ويقبل `*` منفرداً عندما يكون المورد موجوداً. السلة الفارغة مورد منطقي يُمثّل بـ ETag `"empty"` حتى قبل وجود صف SQL.
- تبقى عمليات `Idempotency-Key` المصممة لإعادة نفس النتيجة بعد فقد الاستجابة تُجري replay lookup قبل تقييم ETag؛ لا تغيّر هذا الترتيب دون تعديل عقد idempotency واختبار concurrency.
- الدليل: `IfMatchHeaderParser.cs`, `IfMatchPrecondition.cs`, `CartService.cs`, `OrderService.cs`, `MerchantCatalogService.cs`, `MerchantStoreService.cs`, `CustomerOrderEndpoints.cs`, `MerchantEndpoints.cs`؛ راجع `CartConcurrencyTests`, `MerchantCatalogConcurrencyTests`, و`FailedDeliveryApiAndServiceTests`.

## 3. Authorization and tenant boundary

- Policies مسجلة: `Customer` (Role-only)، `MerchantOwner` (يتطلب دور `MerchantOwner` + `mfa_enrolled=true` + `amr=mfa` عند تفعيل `PlatformSecurity:RequireMerchantMfa` المفروض خارج `Development`)، `PlatformAdminEnrollment` (يتطلب دور `PlatformAdmin` فقط لإتمام التسجيل الأولي لـ MFA)، و`PlatformAdmin` (يتطلب دور `PlatformAdmin` + `mfa_enrolled=true` + `amr=mfa` عند تفعيل `PlatformSecurity:RequireAdminMfa` المفروض خارج `Development`). أما `Customer` MFA وPasskeys فمؤجلان وفق `D-05`.
- فصل **حالة الحساب** عن **مستوى توثيق الجلسة**: `RetailFlowClaimsPrincipalFactory` يصدر `mfa_enrolled` فقط من حالة قاعدة البيانات (`TwoFactorEnabled` وحالة `Enabled` أو `ReplacementPending`) ولا يصدر `amr=mfa` تلقائياً؛ يُصدر `amr=mfa` فقط عبر `AuthService.SignInSessionAsync` بعد نجاح TOTP أو Recovery Code أو تفعيل MFA، ويحافظ `SecurityStampValidatorOptions.OnRefreshingPrincipal` (`ValidationInterval = TimeSpan.Zero`) على `amr=mfa` فقط إذا كانت الجلسة الأصلية تحمله بالفعل وبقي الحساب مسجلاً بـ MFA.
- تفعيل MFA أو استبدال أداة المصادقة أو تعطيلها أو إعادة توليد Recovery Codes يحدّث `SecurityStamp` ويبطل بقية الجلسات على الخادم في `SessionTickets` (`SqlSessionTicketStore`).
- **حماية `RoleClaimType` والتحقق من `SecurityStamp` (`WP-02`):** يحجز `ScopedUserStore` (`AddClaimsAsync`, `RemoveClaimsAsync`, `ReplaceClaimAsync`) و`ScopedRoleStore` (`AddClaimAsync`, `RemoveClaimAsync` المسجل عبر `.AddRoleStore<ScopedRoleStore>()`) نوع الـ Claim المحدد في `IdentityOptions.ClaimsIdentity.RoleClaimType` لعضوية الأدوار فقط. يتحقق `RetailFlowCookieEvents.ValidatePrincipal` **قبل** `SecurityStampValidator` وAuthorization (عبر `PersistedRoleClaimCollisionGuard`) و`SqlSessionTicketStore` عند الإصدار والتجديد المقيد بنطاق (`SessionRenewalRejectedException`) من خلو `AspNetUserClaims` و`AspNetRoleClaims` من تصادمات `RoleClaimType` ومن تطابق `SecurityStampClaimType` مع القيمة المخزنة (Fail-Closed)، مع إبقاء تعدد أدوار المتجر (`Customer` أو `MerchantOwner` أو كليهما بأولوية `MerchantOwner` وعزل `PlatformAdmin`) وفق `A2-D1 Alternative 2` وتجديد المسارات العامة غير المقيدة بنطاق مقيداً بـ `AbsoluteExpiresAtUtc` وفق `A2-D2 Option 1`.
- Customer endpoints تتطلب Customer ثم resolve store ثم match `store_id` claim.
- Merchant endpoints تتطلب MerchantOwner ثم resolve store ثم match `store_id` claim.
- Store auth authenticated endpoints (`/auth/logout`, `/auth/me`, `/auth/2fa/*`) تفرض `TenantClaimMatchEndpointFilter` لرفض أي Cookie عابر للمتاجر بـ `403 Forbidden`.
- Platform admin endpoints (`/api/platform/stores/*` وعمليات إدارة MFA بعد التسجيل) تتطلب `PlatformAdmin`.
- Services نفسها تقيد البيانات باستخدام StoreId (+ `CustomerId` في السلة وطلبات العميل).
- تم التحقق من مصفوفة BFLA (Customer/MerchantOwner/PlatformAdmin) وBOLA عبر المتاجر وداخل نفس المتجر والمعرّفات المتداخلة (`zoneId`, `categoryId`, `productId`, `imageId`, `orderId`) وBOPLA (`AuthorizationAndTenantIsolationTests` على SQL Server).

## 4. CSRF behavior الملحوظ

يوجد middleware عام بعد Authentication وقبل Authorization. لكل method غير GET/HEAD/OPTIONS، إذا كان المستخدم authenticated، يتحقق من وجود Header `X-CSRF: 1` ومن `IsSameOriginIfPresent` (فحص `Sec-Fetch-Site` ثم مقارنة `Origin`/`Referer` عند وجودهما مع `Scheme/Host/Port`)، وإلا يُرفض الطلب بـ 403 مع تسجيل `Audit: CsrfValidationFailed`.

هذه ليست قيمة synchronizer token متغيرة، لكنها مقترنة بغياب CORS (نموذج Same-Origin حسب `ADR-007`) و`SameSite=Lax` وقبول JSON فقط. التحقق في [`Frontend-Session-and-CSRF-Integration.md`](./Frontend-Session-and-CSRF-Integration.md) يثبت أن غياب `IAntiforgery`/bootstrap endpoint ليس عيباً أو حاجزاً بذاته لهذا النموذج؛ يبقى Synchronizer Token تحسيناً اختيارياً فقط إذا تغيّرت بنية النشر أو نموذج التهديد وبقرار مراجَع.

## 5. Rate limiting

- **محدد المعدل الموزع لكل حساب (`D-01` — `RedisAccountRateLimiter`):**
  - يستخدم `StackExchange.Redis` `3.5.0` لتنفيذ سكربت Lua ذري لنافذة منزلقة (`SlidingWindowLuaScript`) مع مهلة انتهاء صريحة (`PEXPIRE`) ومفاتيح مستعارة بـ `HMAC-SHA256`: `rl:acct_ip:{op}:{scope}:{hmacAccount}:{hmacIp}` (مع HMAC منفصل وموسوم بـ `client-ip:` لعنوان IP) و`rl:acct:{op}:{scope}:{hmacAccount}`؛ لا تُخزّن عناوين IP الخام ضمن أسماء المفاتيح. يعيد `Retry-After` عند التجاوز (`429 Too Many Requests`).
  - يفشل مغلقاً (`RateLimitServiceUnavailableException` -> `503 Service Unavailable` مع `Retry-After: 5` عبر `RetailFlowExceptionHandler`) في `Production` عند تعذر الاتصال بـ Redis أو عند أخطاء Redis/Timeout.
  - يقتصر `InMemoryAccountRateLimiter` على حالة `RateLimiting:UseRedis=false` أو البيئات غير الإنتاجية التي لم يُضبط فيها Redis (`DependencyInjection.cs`).
  - *ملاحظة تحقق:* لم يُختبر خادم Redis حي محلياً (تم التحقق محلياً من سلوك `503` عند عدم الاتصال وبنية سكربت Lua في `SecCode03RateLimitingTests`).
- **محدد المعدل العام حسب IP (`PartitionedRateLimiter`):**
  - يستخدم `RedisHttpPartitionRateLimiter` (موزع عبر Redis Lua + مفاتيح HMAC) عندما يكون `RedisAccountRateLimiter` متصلاً أو خارج `Development`، ويفشل مغلقاً (`FailClosedRateLimiter` -> `503`) خارج `Development` عند غيابه؛ بينما يستخدم محددات الذاكرة المحلية (`SlidingWindow` / `TokenBucket`) في `Development` دون Redis.
  - Defaults: `PermitLimit=120`, `AuthPermitLimit=20` للمسارات الحساسة (`/auth/login`, `/auth/register`, `/auth/accept-invitation`, `/auth/forgot-password`, `/auth/reset-password`, `/auth/confirm-email`, `/auth/resend-confirmation`, `/auth/2fa/`, `/auth/mfa/`), `WindowSeconds=60`, `QueueLimit=0`.
  - `/health/live` فقط معفى من Global Rate Limiter لأنه probe process-only. بقية `/health/*` عليها Fixed Window limiter افتراضياً (`30` طلباً / `60s` / IP). `/health/ready` يعيد status مختصراً، و`/health/ready/details` يتطلب `PlatformAdmin` مع MFA خارج Development.
  - تقسيم المفاتيح: `auth:ip:{ip}` للمسارات الحساسة و`global:ip:{ip}` لبقية المسارات (دون استخدام slug غير الموثوق في مفتاح التقسيم منعاً لاستنزاف مفاتيح Redis).
  - Status 429 مع `Retry-After` وProblemDetails وتسجيل `Audit: RateLimitExceeded`.

- **حماية رسائل المصادقة (`WP-SEC01-C` — `ADR-008` و`F-06` — `ADR-009`):** لعمليات `RequestPasswordResetAsync` و`RequestEmailConfirmationAsync`، يُفرض cooldown مزدوج مدعوم بـ SQL Server (`dbo.EmailCooldownReservations`) عبر `SqlEmailCooldownStore.TryReserveAndEnqueueOutboxAsync` مع إدراج رسالة في `dbo.EmailOutboxMessages` **ضمن نفس معاملة `ReadCommitted` واحدة**، بمهلة افتراضية `60` ثانية، وفق ساعة SQL Server (`SYSUTCDATETIME()`) وبأقفال `sys.sp_getapplock` (`1000` مللي ثانية) وبصمات HMAC-SHA256 (`EmailCooldown:FingerprintKeyBase64` بطول `64` بايت)، دون تخزين بريد نصي أو توكنات في الجدول أو السجلات، مع حد أدنى زمني `100ms` عبر `TimeProvider` في `AuthService` وعامل خلفي (`EmailOutboxBackgroundService` / `EmailOutboxProcessor`) يولّد التوكن عند الإرسال بعد التحقق من عزل المستأجر و`SecurityStampHash`.

## 6. HTTP hardening

- **Health diagnostics (`SRC-SEC-01/02`, 2026-12-09):** `/health/live` عام وبلا فحوص dependencies؛ `/health/ready` عام وبنص `Healthy`/`Degraded`/`Unhealthy` فقط؛ `/health/ready/details` يحمل `IdentityScopeMetadata(Platform)` حتى يستطيع `RetailFlowCookieEvents` التحقق من هوية PlatformAdmin عبر `ScopedUserStore`، ثم يتطلب `RequireAuthorization("PlatformAdmin")` (بما فيه MFA خارج Development). جميع Health probes ما عدا liveness محدودة حسب IP على كل instance، لذلك لا يغني هذا عن Edge/WAF limits الموزعة.

- Forwarded Headers قبل HTTPS/HSTS.
- في Production: ExceptionHandler وHSTS.
- HTTPS Redirection.
- Headers: `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: strict-origin-when-cross-origin`, `Permissions-Policy: camera=(), microphone=(), geolocation=(), payment=()`، و`Content-Security-Policy: default-src 'none'; frame-ancestors 'none'` على مسارات `/api/*` و`/health/*`.
- Host filtering يتطلب `AllowedHosts` صريحاً خارج Development ويرفض wildcard/قيم مفتوحة.
- OpenAPI mapped في Development فقط.

## 7. Cart concurrency preconditions (RFC 9110)

- Cart, Customer/Merchant Orders, Merchant Catalog (Category/Product/Inventory) وDelivery-Zone endpoints تستخدم `IfMatchHeaderParser` المشترك، مع Strong Comparison فقط؛ Weak ETag لا يطابق. يمكن تقديم أكثر من Strong ETag ويكفي تطابق أحدها، و`*` قيمة wildcard مستقلة. الرأس غير الصالح يعيد `400`; عدم تطابق التمثيل الحالي يعيد `412`.
- السلة الافتراضية الفارغة تمثل مورداً منطقياً وتعيد ETag `"empty"` حتى قبل وجود صف SQL؛ لذلك يطابق هذا الوسم تمثيل السلة الفارغة، كما ينجح wildcard طالما التمثيل المنطقي موجود.
- `CartService` يستعمل `IfMatchPrecondition` بدلاً من فك النص الخام، بينما تظل عمليات التزامن داخل معاملة SQL. انظر اختبار `CartIfMatch_UsesStrongComparisonAndVirtualEmptyCartEtag`.

## 8. مراجعة تجزئة كلمات المرور وفحص الاختراق (`D-02`)

التنفيذ الحالي في `RetailFlowPasswordHasher` يستخدم ASP.NET Core Identity V3 (`PBKDF2-HMAC-SHA512` بـ `220,000` تكرار) مع توافق التجزئات القديمة `v1.{Iterations}.{Salt}.{Hash}` (`PBKDF2-HMAC-SHA256` بـ `310,000..1,000,000` تكرار) وتطبيع `NFC`، وإرجاع `SuccessRehashNeeded` عند التحقق من تجزئة قديمة غير مطبّعة (`v1.` أو `V3`) لترقيتها تلقائياً عند أول دخول ناجح. ويفرض `RetailFlowPasswordValidator` نطاق `15..128` نقطة ترميز Unicode (`Rune`)، كما يتحقق `HibpCompromisedPasswordChecker` من كلمات المرور عبر HIBP Online k-Anonymity (`Add-Padding: true`، مهلة افتراضية `5s`، فشل مغلق `ServiceUnavailable`).

## 7.1 سجلات تدقيق التاجر (`Merchant Audit Logging`)

تصدر جميع عمليات التعديل في `MerchantEndpoints.cs` (إعدادات المتجر، مناطق التوصيل، الفئات، المنتجات، الصور، المخزون، والطلبات) سجلات مهيكلة عبر فئة `RetailFlow.Audit.Merchant` (`Audit: Merchant*` مع `StoreId`, `ActorId`, ومعرفات الموارد، دون تسريب ملاحظات حساسة أو حالات `NotFound`).

## 8. البيانات والجلسات

`SessionTickets.Value` تخزن مخرجات `TicketSerializer.Default.Serialize` محميةً عبر ASP.NET Core `IDataProtector` بـ Purpose هرمي مخصص وإصداري ومربوط بمفتاح الجلسة (`CreateProtector("RetailFlow.Api.Auth.SqlSessionTicketStore.v1", sessionKey)`) لمنع استبدال الحمولة بين الجلسات قبل الحفظ في SQL Server (`StoreAsync` و`RenewAsync`)، وتفك حمايتها قبل `Deserialize` في `RetrieveAsync` (`SEC-06`). عند فشل `Unprotect` (`CryptographicException` بسبب تلاعب أو استبدال بين جلسات أو Purpose خاطئ أو مفتاح مفقود أو تذكرة نصية قديمة)، يفشل التحقق مغلقاً (`return null`) دون أي Fallback إلى Plaintext، مع تسجيل `Audit: SessionTicketUnprotectFailed` دون تسريب الحمولة أو المفتاح. تعتمد الجلسات على استمرارية `DataProtectionKeys` في SQL Server وتشفيرها بشهادة X.509 (`DataProtectionSetup.cs`) وتطابق `SetApplicationName("RetailFlow")` عبر الـ Instances. استراتيجية الترحيل المعتمدة للتذاكر النصية القديمة هي إبطالها المتعمد عند القطع (`Deliberate Session Invalidation`).

**توحيد التوقيت، سلامة البيانات الوصفية، والتزامن (`SEC-06`):**
- **توحيد التوقيت (`NormalizeUtcToWholeSeconds`):** تُطبع جميع طوابع الجلسات الجديدة والمجددة (`IssuedUtc`, `ExpiresUtc`, `rf_abs_exp`, `ExpiresAtUtc`, `AbsoluteExpiresAtUtc`, `CreatedAtUtc`, `LastSeenAtUtc`) إلى الثواني الكاملة بتوقيت UTC (تقريب للأسفل/Floor فقط دون أي تمديد) قبل الحماية والحفظ في أعمدة `datetimeoffset(3)`.
- **إصدار البيانات الوصفية المحمية (`rf_session_metadata_version = "1"`):** تحفظ الجلسات الجديدة وسم الإصدار `"1"` داخل التذكرة المحمية؛ وتُرفض أي إصدارات غير معروفة أو مشوهة (`fail-closed`). تتحقق `RetrieveAsync` و`RenewTicketCoreAsync` من تطابق `UserId` و`StoreId` و`ExpiresUtc` و`rf_abs_exp` المحمية مع أعمدة SQL دون استبدال القيم المحمية بقيم SQL.
- **توافق الجلسات القديمة (Legacy Compatibility):** الجلسات السابقة لإصدار `"1"` (بدون وسم الإصدار) تُقبل فقط ضمن حدود الدقة المثبتة تجريبياً (`SQL ExpiresAtUtc - protected ExpiresUtc < 1s` و`protected rf_abs_exp - SQL AbsoluteExpiresAtUtc < 1ms`)، وتتحول إلى الإصدار `"1"` عند أول تجديد ناجح (`RenewAsync`) دون أن تقرأ `RetrieveAsync` بتعديل الحمولة.
- **التزامن التفاؤلي والمعاملات الذرية:** يعتمد `SessionTickets` على Shadow Property `RowVersion` (`rowversion` في SQL Server، عبر الترحيل `20261128230626_SEC06_AddSessionTicketRowVersion`). تُنفذ عمليات `StoreAsync` و`RenewTicketCoreAsync` داخل معاملة صريحة (`BeginTransactionAsync(IsolationLevel.ReadCommitted)`) بحيث تتراجع `ExecuteDeleteAsync` (عند طلب `RevokeOtherSessions`) إذا فشل حفظ الجلسة الحالية. عند `DbUpdateConcurrencyException`، تعيد `HandleRenewConcurrencyConflictAsync` القراءة في Scope جديد: ترفض الجلسة المحذوفة/المنتهية (`SessionRenewalRejectedException`)، وترفض تضارب الحالة الأمنية أو `RevokeOtherSessions` (`SessionRenewalConflictException`)، وتتعامل مع التجديد المتكافئ المتزامن كـ Idempotent No-op دون مسح التحديث الأحدث.
- **حدود `RetailFlowCookieAuthenticationHandler`:** يستبدل هذا المعالج `CookieAuthenticationHandler` حصرياً لـ `IdentityConstants.ApplicationScheme` (مع بقاء `ExternalScheme` و`TwoFactorRememberMeScheme` على المعالج القياسي): في `FinishResponseAsync` (`Response.OnStarting`) يلتقط استثناءي `SessionRenewalRejectedException` و`SessionRenewalConflictException` فقط ويسجل `Audit: LateSessionRenewalAborted` ويمسح كوكي الجلسة دون إسقاط استجابة الـ Endpoint أو إصدار كوكي قديم؛ وفي `HandleSignInAsync` يمسح الكوكي ويعيد رمي الاستثناء لتقوم `RetailFlowExceptionHandler` بإعادة `401`/`409` `ProblemDetails` مع الحفاظ على ترويسة انتهاء الكوكي.

يقوم `MaintenanceBackgroundService` بتنظيف سجلات `SessionTickets` المنتهية دورياً كل دقيقة في Scope معزول (`GAP-005`).

## 9. قيود ونطاق غير مثبت

- التوثيق الثنائي الحالي يعتمد على RFC 6238 TOTP وRecovery Codes أحادية الاستخدام؛ **TOTP ليس مقاوماً للتصيد (Phishing-resistant)** لعدم توفر WebAuthn/FIDO2 Passkeys حالياً (راجع NIST SP 800-63B-4 عند اعتماد مستوى AAL2 الكامل).
- لم يظهر في Product Host: Passkeys/FIDO2، واجهة عرض/إدارة الأجهزة النشطة للمستخدم، payment gateway security (COD فقط)، أو CSP/Permissions-Policy/CORS صريحة لـ SPA منفصل.
