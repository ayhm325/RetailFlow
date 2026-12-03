# نموذج التهديدات الأمنية (Threat Model)

**المرجع:** `OWASP ASVS 5.0.0` + `OWASP API Security Top 10:2023` + `STRIDE`  
**الفرع / Commit المرجعي:** `feature/security-asvs5-baseline` (`115841dd45dd6cbed0cf51b3daff60a6d83aacd7`؛ خط الأساس: `77f0e228`، يليه `153d1580`)  
**تاريخ التحديث:** `2026-12-04` *(قرارات المالك في [Stage-2-Owner-Decisions.md](./Stage-2-Owner-Decisions.md))*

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
| حسابات المستخدمين وCPU | Anonymous | `POST /auth/login` | Edge -> API | Credential Stuffing / Brute Force عبر IPs متعددة لاستنزاف PBKDF2 أو تخمين كلمة المرور | `AuthPermitLimit=20/60s` (IP محلي) + Identity/MFA Lockout `5/15m` | `ProductHostExtensions.cs`, `DependencyInjection.cs`, `AuthService.cs` | غياب `KnownProxies` وطبقة Edge/WAF والعدادات الموزعة لحماية CPU وتوزيع حدود IP *(قفل الحساب موجود بالفعل دون تكرار عداد SQL)* | عالٍ | متوسط-عالٍ | تنفيذ معمارية `SEC-CODE-03` (`D-01`: `Owner Approved — Architecture Direction`, التنفيذ `Deferred — Stage 3`) | اختبارات `KnownProxies`، التوزيع عبر Instances، وEdge/WAF | **Open (`SEC-CODE-03`)** |
| خصوصية الحسابات | Anonymous | `/auth/login`, `/auth/forgot-password`, `/auth/register`, `/auth/resend-confirmation` | Edge -> API | Account Enumeration عبر اختلاف رسائل الخطأ أو التوقيت أو `409` عند التسجيل أو `Resend` | `401` موحد + `VerifyDummyPassword` + `100ms` floor (`login`/`forgot-password`) | `AuthEndpoints.cs`, `AuthService.cs` | `409` عند تكرار البريد في `register` العام (`D-04` معتمد كتوجّه: استجابة عامة `200`/`202` دون تعديل الحساب أو جلسة، والتنفيذ `Deferred — Stage 3`) | متوسط | متوسط | تنفيذ سياسة `D-04` (`SEC-CODE-01`) مع قيد تفرد DB واختبارات التوقيت الإحصائي | `AuthAccountEnumerationHardeningTests` + اختبارات `D-04` | **Partially Mitigated** |
| قناة البريد وتوكنات الاستعادة وتأكيد الحساب | Anonymous / Unconfirmed | `/auth/register`, `/auth/forgot-password`, `/auth/reset-password`, `/auth/confirm-email`, `/auth/resend-confirmation` | Edge -> API -> SQL/SMTP | إغراق البريد، تخمين توكن الاستعادة/التأكيد، أو استخدام جلسة كاملة قبل تأكيد ملكية البريد | `SqlEmailCooldownStore` (`60s`) + `EmailOutbox` (`30d/90d`) + `TokenLifespan=30m` | `SqlEmailCooldownStore.cs`, `EmailOutboxProcessor.cs`, `DependencyInjection.cs` | `RequireConfirmedEmail=false` حالياً وغياب العدادات الموزعة (`D-01` و`D-03` معتمدان كتوجّه، والتنفيذ `Deferred — Stage 3`) | متوسط-عالٍ | متوسط | تنفيذ `SEC-CODE-03` (`D-01`) ودورة حياة `D-03` عبر `Customer`/`MerchantOwner`/`PlatformAdmin` | `EmailCooldownProtectionTests` + اختبارات `D-01` و`D-03` | **Partially Mitigated** |
| توفر الخدمة وذاكرة الخادم | Anonymous | جميع Endpoints | Edge -> Kestrel/API | Request Flooding / Payloads ضخمة / Host Header Spoofing | `DefaultMaxRequestBodyBytes=1MiB`, `HostFiltering`, `RateLimiter` | `ProductHostExtensions.cs` | غياب اختبار chunked body وغياب `KnownProxies` | متوسط | متوسط | اختبار chunked (`SEC-CODE-02`) وضبط البروكسي | `SecurityBaselineRemediationTests`, `ProductHostIntegrationTests` | **Partially Mitigated** |

### ب. العميل (`Customer`)

| الأصل | الفاعل | نقطة الدخول | حد الثقة | سيناريو التهديد | الضابط الحالي | الدليل | الخطر المتبقي | الأثر | الاحتمال | المعالجة المطلوبة | متطلبات الاختبار | الحالة |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| بيانات وسلة وطلبات متجر آخر | Customer | `/api/stores/{slug}/cart`, `/orders/{id}` | AuthN -> Tenant Scope -> SQL | BOLA / IDOR / Cross-Tenant Access | `RetailFlowIdentityScopeMiddleware` + `TenantClaimMatchEndpointFilter` + تصفية `StoreId`/`CustomerId` + `FK_CartItems_Products_StoreId_ProductId` | `CartService.cs`, `OrderService.cs`, `AuthorizationAndTenantIsolationTests` | منخفض جداً (اختيارياً SQL RLS مستقبلاً) | حرج | منخفض | لا يلزم تغيير فوري | `AuthorizationAndTenantIsolationTests`, `WP04CartProductIntegrityTests` | **Mitigated (Code + SQL Tests)** |
| المخزون والطلبات | Customer | `PUT /cart/items`, `POST /checkout` | API -> Transaction -> SQL | Cart Tampering / Double Checkout / Replay | `Idempotency-Key` + canonical cart fingerprint + Lease `60s` + `RowVersion` + `ETag`/`If-Match` | `CheckoutService.cs`, `CartService.cs` | غياب قياس الحمل العالي (`GAP-018`) | عالٍ | منخفض | تشغيل اختبارات الحمل (`GAP-018`) | `CheckoutIdempotencyExpirationTests`, `CartEtagCheckoutTests` | **Mitigated (Load Pending)** |
| الجلسة والعمليات الحساسة | Customer | المتصفح (`Cookie`) | Browser -> API | Session Hijacking / CSRF | `__Host-` `HttpOnly` `Secure` `SameSite=Lax` + `X-CSRF: 1` + `Sec-Fetch-Site`/`Origin` | `ProductHostExtensions.cs`, `SqlSessionTicketStore.cs` | غياب `IAntiforgery` وPlaywright للـ React SPA المستقبلية (`GAP-006`) | متوسط | منخفض | تنفيذ `GAP-006` عند بناء الواجهة | `EndToEndCommerceAuthIntegrationTests` | **Partially Mitigated (API Only)** |
| بيانات شخصية (`FulfillmentAddress`) | Customer | `/api/stores/{slug}` | API -> DTO | كشف عنوان مستودع/تجهيز التاجر أو بيانات عميل آخر | استبعاد `FulfillmentAddress` من `PublicStoreIdentityDto` | `PublicCatalogQueryService.cs` | غياب Data Inventory وجدول احتفاظ ومحو نسخ احتياطية (`D-08` معتمد كتوجّه، `Deferred — Stage 3`) | متوسط | منخفض | تنفيذ `GAP-011` وحوكمة `D-08` | `PublicStoreCatalogIntegrationTests` + اختبارات `D-08` | **Partially Mitigated** |

### ج. مالك المتجر (`MerchantOwner`)

| الأصل | الفاعل | نقطة الدخول | حد الثقة | سيناريو التهديد | الضابط الحالي | الدليل | الخطر المتبقي | الأثر | الاحتمال | المعالجة المطلوبة | متطلبات الاختبار | الحالة |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| مخزون وطلبات متجر آخر | MerchantOwner | `/api/stores/{slug}/merchant/*` | AuthZ -> Tenant Filter -> Service | Cross-Store Access / BFLA | سياسة `MerchantOwner` + `TenantClaimMatchEndpointFilter` + تصفية `StoreId` | `MerchantEndpoints.cs`, `MerchantCatalogService.cs` | منخفض جداً | حرج | منخفض | مراجعة كل endpoint جديد | `AuthorizationAndTenantIsolationTests` | **Mitigated** |
| سلامة المخزون والطلبات | MerchantOwner | `/inventory`, `/orders/{id}/*` | API -> Domain -> SQL | Unauthorized Inventory Mutation / Concurrency Abuse | `RowVersion`, `ETag`/`If-Match`, `InventoryOnHandBelowReservedException`, `Audit: MerchantInventoryUpdated` | `MerchantCatalogService.cs`, `OrderService.cs` | غياب سجل `Audit:` لبقية تعديلات الكتالوج/الطلبات وتنقيح/SIEM (`GAP-015` / `D-08` معتمد كتوجّه، `Deferred — Stage 3`) | متوسط | منخفض | توسيع `Audit:` وتنفيذ `D-08` (`GAP-015`) | `InventoryAdjustmentTests`, `FailedDeliveryApiAndServiceTests` | **Partially Mitigated** |
| صلاحيات الحساب | MerchantOwner | `AspNetUserClaims` / Roles | Identity Store -> Cookie | Privilege Escalation إلى `PlatformAdmin` | `ScopedUserStore` + `ScopedRoleStore` + `PersistedRoleClaimCollisionGuard` | `WP02IdentityClaimsAndRoleStoreTests` | MFA اختياري حالياً للتاجر (`D-05` معتمد كتوجّه لإلزام MFA: Passkeys مفضلة وTOTP مبدئياً + Step-up، التنفيذ `Deferred — Stage 3`) | عالٍ | منخفض | تنفيذ سياسة `D-05` للتاجر بعد PoC | `WP02IdentityClaimsAndRoleStoreTests` + اختبارات `D-05` | **Mitigated (Role Isolation)** |

### د. مدير المنصة (`PlatformAdmin`)

| الأصل | الفاعل | نقطة الدخول | حد الثقة | سيناريو التهديد | الضابط الحالي | الدليل | الخطر المتبقي | الأثر | الاحتمال | المعالجة المطلوبة | متطلبات الاختبار | الحالة |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| صلاحيات المنصة الشاملة | PlatformAdmin | `/api/platform/auth/login`, `/api/platform/stores/*` | Internet -> Auth -> MFA | Account Takeover / Phishing / MFA Bypass | `RequireAdminMfa=true` (`!IsDev`), عزل `PlatformAdminEnrollment`, `amr=mfa` لكل جلسة, `1h/8h` lifetime | `ProductHostExtensions.cs`, `AuthService.cs` | **TOTP غير مقاوم للتصيد** (`D-05` معتمد كتوجّه: Passkey + `User Verification` إلزامي في الإنتاج دون TOTP fallback روتيني، التنفيذ `Deferred — Stage 3` بعد PoC) + تسجيل MFA الإنتاجي (`GAP-009`) | حرج | متوسط | تنفيذ `D-05` بعد PoC معزول + إكمال `GAP-009` | `PlatformAdminMfaHardeningTests` + اختبارات WebAuthn (`D-05`) | **Partially Mitigated (`GAP-009`)** |
| تذكرة جلسة المدير | PlatformAdmin | Cookie `__Host-` | Browser -> `SqlSessionTicketStore` | Session Theft / Replay | `HttpOnly`, `Secure`, `IDataProtector` مربوط بـ `sessionKey`, إبطال عند تغيير MFA | `SqlSessionTicketStore.cs` | غياب تنبيهات SIEM فورية (`GAP-015`) | حرج | منخفض | تفعيل تنبيهات `GAP-015` | `SqlSessionTicketPayloadProtectionTests` | **Mitigated (Alerts Pending)** |

### هـ. العمال الخلفيون (`Background Workers`)

| الأصل | الفاعل | نقطة الدخول | حد الثقة | سيناريو التهديد | الضابط الحالي | الدليل | الخطر المتبقي | الأثر | الاحتمال | المعالجة المطلوبة | متطلبات الاختبار | الحالة |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| رسائل البريد والتوكنات | `EmailOutboxBackgroundService` | `dbo.EmailOutboxMessages` | Worker -> SQL -> Provider/SMTP | Incorrect Tenant Scope / Duplicate Send / Token Misuse / Bounce Blindness | عزل `IdentityLookupScope` لكل رسالة + `SecurityStampHash` + `ClaimToken` + Lease | `EmailOutboxProcessor.cs`, `EmailDelivery.cs` | لا يزال `System.Net.Mail.SmtpClient` قيد الاستخدام دون مزود مُدار أو Webhooks (`D-06` معتمد كتوجّه معماري، `Deferred — Stage 3`، واختيار المزود مؤجل لـ PoC وPDPL) | عالٍ | منخفض | تنفيذ معمارية `D-06` بعد PoC والمراجعة القانونية (`GAP-009`) | `F06EmailOutboxTests`, `F06EmailOutboxRetentionTests` + اختبارات `D-06` | **Mitigated in Code (`GAP-009`)** |
| الطلبات والجلسات المنتهية | `MaintenanceBackgroundService` | `PeriodicTimer` | Worker -> SQL | Duplicate Execution / Stale Workers / Scope Corruption | Scope معزول لكل مهمة + `RowVersion` + bounded batches (`500 × 10`) | `MaintenanceBackgroundService.cs` | التحقق تحت حمل إنتاجي (`GAP-018`) | متوسط | منخفض | اختبارات الحمل (`GAP-018`) | `MaintenanceBatchConcurrencyTests` | **Mitigated** |

### و. البنية التحتية وقاعدة البيانات (`Infrastructure & Database`)

| الأصل | الفاعل | نقطة الدخول | حد الثقة | سيناريو التهديد | الضابط الحالي | الدليل | الخطر المتبقي | الأثر | الاحتمال | المعالجة المطلوبة | متطلبات الاختبار | الحالة |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| مفاتيح التشفير (`DataProtectionKeys`) | Host / DB | `dbo.DataProtectionKeys` | App -> SQL | Key Loss / Unencrypted Keys / Key Conflation | X.509 `CertificateXmlEncryptor` إلزامي في `Production` + `PreviousCertificates` | `DataProtectionSetup.cs` | الشهادة الفعلية والنسخ/الاستعادة المستقلة غير مزودة بعد (`D-07` معتمد كتوجّه، `Deferred — Stage 3` — `GAP-004`)؛ `Staging` غير ملزم | حرج | متوسط | إكمال `GAP-004` وفق `D-07` | `DataProtectionHardeningTests` + Restore Drill | **Open (`GAP-004`)** |
| قاعدة البيانات والنسخ الاحتياطية | SQL Server 2022 | SQL Port / Disk / Backups | Network / Storage | Excessive DB Permissions / Untrusted TLS / No TDE / Backup Theft / Audit Tampering | `ConnectionStringResolver` يرفض الغياب خارج Dev | `ConnectionStringResolver.cs` | `D-07` معتمد كتوجّه (`Deferred — Stage 3`): غياب هويات `Runtime`/`Migration`/`Backup`/`DBA`، TLS (`TrustServerCertificate=False`)، TDE، `SQL Audit`، `CIS Benchmark`، وRestore Drill (`GAP-011`) | حرج | متوسط | تنفيذ `GAP-011` وفق `D-07` بعد حسم الاستضافة والطبعة و`RPO`/`RTO` | فحص صلاحيات SQL + CIS + Restore Drill | **Open (`GAP-011`)** |
| سلسلة التوريد وCI | GitHub Actions | `.github/workflows/ci.yml` | PR / Dependencies | Vulnerable NuGet / Secret Leak / Tag Hijacking | `contents: read` + `dotnet list --vulnerable` | `ci.yml` | غياب Secret Scanning، SBOM، SAST، Action SHA pinning (`SEC-SUPPLY-02`) | عالٍ | متوسط | تنفيذ `SEC-SUPPLY-02` | فحوصات CI | **Partially Mitigated** |
