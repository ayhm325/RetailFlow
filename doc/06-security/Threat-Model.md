# نموذج التهديدات الأمنية (Threat Model)

**المرجع:** `OWASP ASVS 5.0.0` + `OWASP API Security Top 10:2023` + `STRIDE`  
**الفرع / Commit المرجعي:** `feature/security-asvs5-baseline` (`03125376ce8d373b59c50891572fbbcb035d71c0`)  
**تاريخ التحديث:** 2026-12-03

---

## 1. حدود الثقة والأصول الحرجة (Trust Boundaries & Assets)

```mermaid
flowchart LR
    subgraph Untrusted["حدود غير موثوقة (Internet / Browser)"]
        Anon["Anonymous Attacker"]
        Cust["Customer"]
        Merch["MerchantOwner"]
        Admin["PlatformAdmin"]
    end

    subgraph Edge["حافة HTTP (TLS / Reverse Proxy / HostFiltering)"]
        Proxy["Reverse Proxy / App Service"]
        HostPipe["Pipeline: ForwardedHeaders -> ExceptionHandler -> BodyLimit (1MiB) -> SecurityHeaders -> RateLimit -> IdentityScope -> Auth -> CSRF -> AuthZ"]
    end

    subgraph AppHost["RetailFlow Product Host (.NET 10)"]
        StoreEndpoints["Store Endpoints (/api/stores/{slug}/...)"]
        PlatformEndpoints["Platform Endpoints (/api/platform/...)"]
        Workers["Background Workers (Maintenance, EmailOutbox, EmailOutboxRetention, PlatformBootstrap)"]
    end

    subgraph Data["طبقة البيانات والخدمات الخارجية"]
        SQL["SQL Server 2022 (Stores, Users, SessionTickets, DataProtectionKeys, Orders, EmailOutboxMessages)"]
        SMTP["External SMTP Server (TLS)"]
    end

    Anon --> Proxy
    Cust --> Proxy
    Merch --> Proxy
    Admin --> Proxy
    Proxy --> HostPipe
    HostPipe --> StoreEndpoints
    HostPipe --> PlatformEndpoints
    StoreEndpoints --> SQL
    PlatformEndpoints --> SQL
    Workers --> SQL
    Workers --> SMTP
```

---

## 2. مصفوفة التهديدات التفصيلية (Comprehensive Threat Matrix)

### أ. المهاجم المجهول (`Anonymous Attacker`)

| الأصل | الفاعل | نقطة الدخول | حد الثقة | سيناريو التهديد | الضابط الحالي | الدليل | الخطر المتبقي | الأثر | الاحتمال | المعالجة المطلوبة | متطلبات الاختبار | الحالة |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| حسابات المستخدمين وCPU | Anonymous | `POST /auth/login` | Edge -> API | Brute Force / Credential Stuffing عبر IPs متعددة لاستنزاف PBKDF2 أو تخمين كلمة المرور | `AuthPermitLimit=20/60s` (IP) + Lockout `5/15m` | `ProductHostExtensions.cs`, `DependencyInjection.cs` | غياب per-account throttling الموزع | عالٍ | متوسط-عالٍ | تنفيذ `SEC-CODE-03` | `429` عبر IPs متعددة | **Open (`SEC-CODE-03`)** |
| خصوصية الحسابات | Anonymous | `/auth/login`, `/auth/forgot-password`, `/auth/register` | Edge -> API | Account Enumeration عبر اختلاف رسائل الخطأ أو التوقيت أو `409` عند التسجيل | `401` موحد + `VerifyDummyPassword` + `100ms` floor | `AuthEndpoints.cs`, `AuthService.cs` | `409` عند تكرار البريد في `register` قد يكشف وجود الحساب | متوسط | متوسط | توثيق قرار المالك لـ `409` (`SEC-CODE-01`) | `AuthAccountEnumerationHardeningTests` | **Partially Mitigated** |
| قناة البريد وتوكنات الاستعادة | Anonymous | `/auth/forgot-password`, `/auth/reset-password`, `/auth/resend-confirmation` | Edge -> API -> SQL/SMTP | إغراق البريد أو تخمين توكن الاستعادة | `SqlEmailCooldownStore` (`60s`) + `EmailOutbox` | `SqlEmailCooldownStore.cs`, `EmailOutboxProcessor.cs` | `/reset-password` و`/confirm-email` بلا per-account throttling | متوسط | متوسط | شمولهما في `SEC-CODE-03` | `EmailCooldownProtectionTests` + `SEC-CODE-03` | **Partially Mitigated** |
| توفر الخدمة وذاكرة الخادم | Anonymous | جميع Endpoints | Edge -> Kestrel/API | Request Flooding / Payloads ضخمة / Host Header Spoofing | `DefaultMaxRequestBodyBytes=1MiB`, `HostFiltering`, `RateLimiter` | `ProductHostExtensions.cs` | غياب اختبار chunked body وغياب `KnownProxies` | متوسط | متوسط | اختبار chunked (`SEC-CODE-02`) وضبط البروكسي | `SecurityBaselineRemediationTests`, `ProductHostIntegrationTests` | **Partially Mitigated** |

### ب. العميل (`Customer`)

| الأصل | الفاعل | نقطة الدخول | حد الثقة | سيناريو التهديد | الضابط الحالي | الدليل | الخطر المتبقي | الأثر | الاحتمال | المعالجة المطلوبة | متطلبات الاختبار | الحالة |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| بيانات وسلة وطلبات متجر آخر | Customer | `/api/stores/{slug}/cart`, `/orders/{id}` | AuthN -> Tenant Scope -> SQL | BOLA / IDOR / Cross-Tenant Access | `RetailFlowIdentityScopeMiddleware` + `TenantClaimMatchEndpointFilter` + تصفية `StoreId`/`CustomerId` + `FK_CartItems_Products_StoreId_ProductId` | `CartService.cs`, `OrderService.cs`, `AuthorizationAndTenantIsolationTests` | منخفض جداً (اختيارياً SQL RLS مستقبلاً) | حرج | منخفض | لا يلزم تغيير فوري | `AuthorizationAndTenantIsolationTests`, `WP04CartProductIntegrityTests` | **Mitigated (Code + SQL Tests)** |
| المخزون والطلبات | Customer | `PUT /cart/items`, `POST /checkout` | API -> Transaction -> SQL | Cart Tampering / Double Checkout / Replay | `Idempotency-Key` + canonical cart fingerprint + Lease `60s` + `RowVersion` + `ETag`/`If-Match` | `CheckoutService.cs`, `CartService.cs` | غياب قياس الحمل العالي (`GAP-018`) | عالٍ | منخفض | تشغيل اختبارات الحمل (`GAP-018`) | `CheckoutIdempotencyExpirationTests`, `CartEtagCheckoutTests` | **Mitigated (Load Pending)** |
| الجلسة والعمليات الحساسة | Customer | المتصفح (`Cookie`) | Browser -> API | Session Hijacking / CSRF | `__Host-` `HttpOnly` `Secure` `SameSite=Lax` + `X-CSRF: 1` + `Sec-Fetch-Site`/`Origin` | `ProductHostExtensions.cs`, `SqlSessionTicketStore.cs` | غياب `IAntiforgery` وPlaywright للـ React SPA المستقبلية (`GAP-006`) | متوسط | منخفض | تنفيذ `GAP-006` عند بناء الواجهة | `EndToEndCommerceAuthIntegrationTests` | **Partially Mitigated (API Only)** |
| بيانات شخصية (`FulfillmentAddress`) | Customer | `/api/stores/{slug}` | API -> DTO | كشف عنوان مستودع/تجهيز التاجر أو بيانات عميل آخر | استبعاد `FulfillmentAddress` من `PublicStoreIdentityDto` | `PublicCatalogQueryService.cs` | غياب سياسة احتفاظ PII/TDE (`GAP-011`) | متوسط | منخفض | تنفيذ `GAP-011` | `PublicStoreCatalogIntegrationTests` | **Partially Mitigated** |

### ج. مالك المتجر (`MerchantOwner`)

| الأصل | الفاعل | نقطة الدخول | حد الثقة | سيناريو التهديد | الضابط الحالي | الدليل | الخطر المتبقي | الأثر | الاحتمال | المعالجة المطلوبة | متطلبات الاختبار | الحالة |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| مخزون وطلبات متجر آخر | MerchantOwner | `/api/stores/{slug}/merchant/*` | AuthZ -> Tenant Filter -> Service | Cross-Store Access / BFLA | سياسة `MerchantOwner` + `TenantClaimMatchEndpointFilter` + تصفية `StoreId` | `MerchantEndpoints.cs`, `MerchantCatalogService.cs` | منخفض جداً | حرج | منخفض | مراجعة كل endpoint جديد | `AuthorizationAndTenantIsolationTests` | **Mitigated** |
| سلامة المخزون والطلبات | MerchantOwner | `/inventory`, `/orders/{id}/*` | API -> Domain -> SQL | Unauthorized Inventory Mutation / Concurrency Abuse | `RowVersion`, `ETag`/`If-Match`, `InventoryOnHandBelowReservedException`, `Audit: MerchantInventoryUpdated` | `MerchantCatalogService.cs`, `OrderService.cs` | غياب سجل `Audit:` لبقية تعديلات الكتالوج/الطلبات (`GAP-015`) | متوسط | منخفض | توسيع `Audit:` (`GAP-015`) | `InventoryAdjustmentTests`, `FailedDeliveryApiAndServiceTests` | **Partially Mitigated** |
| صلاحيات الحساب | MerchantOwner | `AspNetUserClaims` / Roles | Identity Store -> Cookie | Privilege Escalation إلى `PlatformAdmin` | `ScopedUserStore` + `ScopedRoleStore` + `PersistedRoleClaimCollisionGuard` | `WP02IdentityClaimsAndRoleStoreTests` | MFA اختياري للتاجر | عالٍ | منخفض | قرار منتج حول MFA للتاجر | `WP02IdentityClaimsAndRoleStoreTests` | **Mitigated (Role Isolation)** |

### د. مدير المنصة (`PlatformAdmin`)

| الأصل | الفاعل | نقطة الدخول | حد الثقة | سيناريو التهديد | الضابط الحالي | الدليل | الخطر المتبقي | الأثر | الاحتمال | المعالجة المطلوبة | متطلبات الاختبار | الحالة |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| صلاحيات المنصة الشاملة | PlatformAdmin | `/api/platform/auth/login`, `/api/platform/stores/*` | Internet -> Auth -> MFA | Account Takeover / Phishing / MFA Bypass | `RequireAdminMfa=true` (`!IsDev`), عزل `PlatformAdminEnrollment`, `amr=mfa` لكل جلسة, `1h/8h` lifetime | `ProductHostExtensions.cs`, `AuthService.cs` | **TOTP غير مقاوم للتصيد** (لا WebAuthn/Passkeys) + تسجيل MFA الإنتاجي معلق (`GAP-009`) | حرج | متوسط | تفعيل MFA الإنتاجي + تقييم Passkeys | `PlatformAdminMfaHardeningTests` | **Partially Mitigated (`GAP-009`)** |
| تذكرة جلسة المدير | PlatformAdmin | Cookie `__Host-` | Browser -> `SqlSessionTicketStore` | Session Theft / Replay | `HttpOnly`, `Secure`, `IDataProtector` مربوط بـ `sessionKey`, إبطال عند تغيير MFA | `SqlSessionTicketStore.cs` | غياب تنبيهات SIEM فورية (`GAP-015`) | حرج | منخفض | تفعيل تنبيهات `GAP-015` | `SqlSessionTicketPayloadProtectionTests` | **Mitigated (Alerts Pending)** |

### هـ. العمال الخلفيون (`Background Workers`)

| الأصل | الفاعل | نقطة الدخول | حد الثقة | سيناريو التهديد | الضابط الحالي | الدليل | الخطر المتبقي | الأثر | الاحتمال | المعالجة المطلوبة | متطلبات الاختبار | الحالة |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| رسائل البريد والتوكنات | `EmailOutboxBackgroundService` | `dbo.EmailOutboxMessages` | Worker -> SQL -> SMTP | Incorrect Tenant Scope / Duplicate Send / Token Misuse | عزل `IdentityLookupScope` لكل رسالة + `SecurityStampHash` + `ClaimToken` + Lease | `EmailOutboxProcessor.cs` | فشل SMTP في الإنتاج إذا لم يُهيأ (`GAP-009`) | عالٍ | منخفض | تهيئة SMTP الإنتاجي (`GAP-009`) | `F06EmailOutboxTests`, `F06EmailOutboxRetentionTests` | **Mitigated in Code (`GAP-009`)** |
| الطلبات والجلسات المنتهية | `MaintenanceBackgroundService` | `PeriodicTimer` | Worker -> SQL | Duplicate Execution / Stale Workers / Scope Corruption | Scope معزول لكل مهمة + `RowVersion` + bounded batches (`500 × 10`) | `MaintenanceBackgroundService.cs` | التحقق تحت حمل إنتاجي (`GAP-018`) | متوسط | منخفض | اختبارات الحمل (`GAP-018`) | `MaintenanceBatchConcurrencyTests` | **Mitigated** |

### و. البنية التحتية وقاعدة البيانات (`Infrastructure & Database`)

| الأصل | الفاعل | نقطة الدخول | حد الثقة | سيناريو التهديد | الضابط الحالي | الدليل | الخطر المتبقي | الأثر | الاحتمال | المعالجة المطلوبة | متطلبات الاختبار | الحالة |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| مفاتيح التشفير (`DataProtectionKeys`) | Host / DB | `dbo.DataProtectionKeys` | App -> SQL | Key Loss / Unencrypted Keys | X.509 `CertificateXmlEncryptor` إلزامي في `Production` + `PreviousCertificates` | `DataProtectionSetup.cs` | الشهادة الفعلية والنسخ الاحتياطي غير مزودة بعد (`GAP-004`)؛ `Staging` غير ملزم | حرج | متوسط | إكمال `GAP-004` | `DataProtectionHardeningTests` | **Open (`GAP-004`)** |
| قاعدة البيانات والنسخ الاحتياطية | SQL Server 2022 | SQL Port / Disk / Backups | Network / Storage | Excessive DB Permissions / Untrusted TLS / No TDE / Backup Theft / Audit Tampering | `ConnectionStringResolver` يرفض الغياب خارج Dev | `ConnectionStringResolver.cs` | غياب Least Privilege، TLS cert validation، TDE، SQL Audit، Restore Drill (`GAP-011`) | حرج | متوسط | تنفيذ `GAP-011` بالكامل | فحص تشغيلي + Restore Drill | **Open (`GAP-011`)** |
| سلسلة التوريد وCI | GitHub Actions | `.github/workflows/ci.yml` | PR / Dependencies | Vulnerable NuGet / Secret Leak / Tag Hijacking | `contents: read` + `dotnet list --vulnerable` | `ci.yml` | غياب Secret Scanning، SBOM، SAST، Action SHA pinning (`SEC-SUPPLY-02`) | عالٍ | متوسط | تنفيذ `SEC-SUPPLY-02` | فحوصات CI | **Partially Mitigated** |
