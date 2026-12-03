# نموذج التهديدات الأمنية (Threat Model)

**المرجع:** `OWASP ASVS 5.0.0` + `OWASP API Security Top 10:2023` + `STRIDE`  
**الفرع / Commit المرجعي:** `feature/cart-etag-01` (`5bb375b`)  
**تاريخ التحديث:** 2026-12-03

---

## 1. حدود الثقة والأصول الحرجة (Trust Boundaries & Assets)

```mermaid
flowchart LR
    subgraph Untrusted["حدود غير موثوقة (Internet / Browser)"]
        Anon["Anonymous / Attacker"]
        Cust["Customer"]
        Merch["MerchantOwner"]
        Admin["PlatformAdmin"]
    end

    subgraph Edge["حافة HTTP (TLS / Reverse Proxy / HostFiltering)"]
        Proxy["Reverse Proxy / App Service"]
        HostPipe["ASP.NET Core Pipeline: RateLimit -> Scope -> Auth -> CSRF -> AuthZ"]
    end

    subgraph AppHost["RetailFlow Product Host (.NET 10)"]
        StoreEndpoints["Store Endpoints (/api/stores/{slug}/...)"]
        PlatformEndpoints["Platform Endpoints (/api/platform/...)"]
        Workers["Background Workers (Maintenance, EmailOutbox, Bootstrap)"]
    end

    subgraph Data["طبقة البيانات والخدمات الخارجية"]
        SQL["SQL Server 2022 (Stores, Users, SessionTickets, DataProtectionKeys, Orders)"]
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

### الأصول الحساسة (Critical Assets)
1. **هوية وصلاحيات `PlatformAdmin`:** وصول شامل لإنشاء/اعتماد/تعليق المتاجر وإنشاء حسابات `MerchantOwner`.
2. **حدود العزل بين المتاجر (`StoreId`):** بيانات المنتجات، السلات، الطلبات، العملاء، وعناوين الشحن (`FulfillmentAddress`).
3. **مفاتيح التشفير وتذاكر الجلسة:** `DataProtectionKeys` (المشفرة بشهادة X.509)، `SessionTickets.Value`، وأسرار TOTP (`dp:v1:`).
4. **سلامة المخزون والطلبات (`InventoryItem`, `Order`, `CheckoutRequest`):** منع الحجز المزدوج، الشراء فوق المخزون، أو التلاعب بـ Idempotency.
5. **قنوات البريد الإلكتروني (`EmailOutboxMessages`):** توكنات إعادة تعيين كلمة المرور وتأكيد البريد الإلكتروني.

---

## 2. تحليل التهديدات حسب الفاعلين (Actor-Based Threat Matrix)

### أ. المهاجم المجهول / غير المصادق عليه (Anonymous / Unauthenticated)
| التهديد (STRIDE / API Top 10) | المسار المستهدف | الضوابط الحالية في الكود | الفجوة / الخطر المتبقي |
|---|---|---|---|
| **Brute Force / Credential Stuffing** (`API2`) | `POST /api/stores/{slug}/auth/login`, `/api/platform/auth/login` | `AuthPermitLimit=20/60s` لكل `IP`، وقفل Identity `5` محاولات / `15` دقيقة، وتوحيد `401` + `VerifyDummyPassword` | غياب تحديد معدل لكل حساب (`per-account`) أو موزع عبر Instances (`SEC-CODE-03`) |
| **Account Enumeration / Timing** (`API2`, `ASVS V6`) | `/auth/login`, `/auth/forgot-password`, `/auth/resend-confirmation` | استجابة `401` موحدة في `AuthEndpoints.MapFailedSignIn`، و`202 Accepted` موحدة + `100ms` floor في `AuthService.RequestOutboxEmailAsync` | التباين الزمني مقلّص وليس معدوماً رياضياً؛ `RegisterCustomerAsync` يعيد `500` عند تكرار البريد (`SEC-CODE-01`) |
| **Email Flooding / Token Exhaustion** (`API4`) | `/auth/forgot-password`, `/auth/resend-confirmation` | `SqlEmailCooldownStore` المزدوج (`Account` + `Recipient` بـ `60s`) و`EmailOutbox` | غير مغطى لـ `/auth/reset-password` و`/auth/confirm-email` بحد حسابي (`SEC-01`) |
| **Payload / DoS & Host Header Spoofing** (`API4`, `API8`) | جميع المسارات | `HostFilteringAllowedHostsValidator` يرفض `*` خارج Development | غياب حد `MaxRequestBodySize` الصريح (`SEC-CODE-02`)، والاعتماد على ضبط `ForwardedHeaders` في الإنتاج |

### ب. العميل (`Customer`)
| التهديد | المسار المستهدف | الضوابط الحالية في الكود | الفجوة / الخطر المتبقي |
|---|---|---|---|
| **Cross-Tenant BOLA / IDOR** (`API1`, `ASVS V8`) | `/api/stores/{slug-b}/cart`, `/orders/{orderId}` | `RetailFlowIdentityScopeMiddleware` + `TenantClaimMatchEndpointFilter` + تصفية `StoreId` و`CustomerId` في `CartService`/`OrderService` + `FK_CartItems_Products_StoreId_ProductId` | مغطى برمجياً وعلى مستوى قاعدة البيانات؛ يحتاج تقييم SQL RLS فقط إذا تغير نموذج الاتصال |
| **CSRF على عمليات الشراء/السلة** (`ASVS V3`) | `PUT /cart/items`, `POST /checkout`, `POST /orders/{id}/cancel` | `SameSite=Lax` + `X-CSRF: 1` + `IsSameOriginIfPresent` + JSON-only + غياب CORS | يحتاج `IAntiforgery` synchronizer token واختبارات Playwright عند بناء React SPA (`GAP-006`) |
| **Checkout Race / Double Spend / Cart Tampering** (`API6`, `ASVS V2`) | `POST /checkout`, `PUT /cart/items` | `CheckoutRequest` (`Idempotency-Key` + canonical cart fingerprint + Lease `60s`)، `Cart` `RowVersion`/`ETag` (`CART-FIX-01`, `CART-ETAG-01`) | التحقق على SQL Server 2022 عبر CI لـ `CART-ETAG-01` قيد الانتظار؛ اختبارات الحمل غير منفذة (`GAP-018`) |
| **Privilege Escalation عبر Claims** (`API5`, `ASVS V8`) | تعديل `AspNetUserClaims` / `RoleClaimType` | `ScopedUserStore` و`ScopedRoleStore` و`PersistedRoleClaimCollisionGuard` قبل `SecurityStampValidator` | مغطى (`WP-02`) |

### ج. مالك المتجر (`MerchantOwner`)
| التهديد | المسار المستهدف | الضوابط الحالية في الكود | الفجوة / الخطر المتبقي |
|---|---|---|---|
| **Cross-Tenant Merchant Access** (`API1`, `API5`) | `/api/stores/{slug-b}/merchant/*` | سياسة `MerchantOwner` + `TenantClaimMatchEndpointFilter` + تصفية `StoreId` في `MerchantCatalogService`/`MerchantStoreService`/`OrderService` | مغطى |
| **Business Logic & Concurrency Abuse** (`API6`) | تعديل المخزون، تأكيد/رفض/إلغاء الطلب، `inventory-disposition/resolve` | `RowVersion` على المخزون والطلبات، `ETag`/`If-Match`، `RetryIdempotencyKey`، و`InventoryOnHandBelowReservedException` | غياب سجلات تدقيق `Audit:` مخصصة لتعديلات التاجر على الكتالوج/المخزون (`OWASP-Verification-Matrix` / `GAP-015`) |
| **Account Takeover** (`API2`, `ASVS V6`) | حساب `MerchantOwner` | سياسة كلمة مرور 15+ حرفاً + Lockout + TOTP اختياري | MFA غير إلزامي لـ `MerchantOwner` (قرار منتج مفتوح) |

### د. مدير المنصة (`PlatformAdmin`)
| التهديد | المسار المستهدف | الضوابط الحالية في الكود | الفجوة / الخطر المتبقي |
|---|---|---|---|
| **Credential Compromise / Phishing** (`API2`, `ASVS V6`) | `/api/platform/auth/login`, `/api/platform/stores/*` | `RequireAdminMfa=true` إجباري في `Production`، عزل `PlatformAdminEnrollment` عن `PlatformAdmin`، `amr=mfa` لكل جلسة، `1h/8h` session lifetime | **TOTP غير مقاوم للتصيد (Phishing-resistant)** لغياب WebAuthn/Passkeys (`NIST SP 800-63B-4`)؛ كما أن `RequireAdminMfa` غير مفروض في `Staging` (`SEC-CODE-04`) |
| **Session Hijacking / Replay** (`ASVS V7`) | كوكي `__Host-RetailFlow.Session` | `HttpOnly`, `Secure`, `SqlSessionTicketStore` + `IDataProtector` مربوط بـ `sessionKey`، إبطال الجلسات عند تفعيل/استبدال/تعطيل MFA | عدم وجود تنبيهات فورية عند فشل فك التذكرة أو محاولات التلاعب (`GAP-015`) |

### هـ. العمال الخلفيون والبنية التحتية (Background Workers & Infra)
| التهديد | المسار المستهدف | الضوابط الحالية في الكود | الفجوة / الخطر المتبقي |
|---|---|---|---|
| **Data Protection Key Exposure / Loss** (`ASVS V11`, `V14`) | `dbo.DataProtectionKeys` | X.509 `CertificateXmlEncryptor` إلزامي في `Production` + `PreviousCertificates` | شهادة الإنتاج ونسخها الاحتياطي قيد التجهيز (`GAP-004`)؛ `Staging` غير محمي إلزامياً (`SEC-CODE-04`) |
| **Database Privilege Escalation / Unencrypted DB** (`ASVS V12`, `V14`) | SQL Server 2022 | `Encrypt=True` مطلوب في سلسلة اتصال الإنتاج | لا يوجد تعريف لدور SQL بأقل صلاحية للتطبيق مقابل الـ Migration، ولا تفعيل TDE/SQL Audit/Backup Drills في المستودع (`GAP-011`) |
