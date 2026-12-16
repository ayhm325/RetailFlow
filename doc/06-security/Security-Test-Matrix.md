# مصفوفة الاختبارات الأمنية والأدلة (Security Test Matrix)


## Current verification update — 2026-12-16 (`feature/merchant-dashboard-completeness`)

- **Domain Unit Tests (`RetailFlow.Domain.UnitTests`):** `72/72` Passed (0 Failed, 0 Skipped).
- **New & Regression Security Suites Executed Locally on SQL Server (`.`, 2026-12-16):**
  - `AnonymousAuthCsrfAndContentTypeTests`: `1/1` Passed (Login-CSRF `403` + non-JSON `415`/`404` + pre-auth MFA `X-CSRF: 1`).
  - `RouteAuthorizationMatrixTests`: `1/1` Passed (nested BOLA/BFLA/BOPLA matrix across Public Tracking, Merchant Customers, PlatformAdmin store isolation, and Platform Invitations).
  - `OpenApiContractInventoryTests`: `1/1` Passed (`/openapi/v1.json` core route inventory).
  - `EndToEndCommerceAuthIntegrationTests`: `4/4` Passed.
  - `CookieSecurityHardeningTests` + `ResponseCachingSecurityTests`: `10/10` Passed (includes `Clear-Site-Data: "cookies", "storage"` on logout).
  - `OwaspApiSecurityIntegrationTests` + `RedisHttpPartitionRateLimit_FailsClosedWhenDisconnected`: `14/14` Passed.
  - `BrevoEmailIntegrationTests` + `F06EmailOutboxTests` + `D03D04EmailConfirmationAndEnumerationTests`: `27/27` Passed (Brevo API v3 payload, Bearer webhook `503`/`401`/`200` idempotent suppression, `dbo.EmailSuppressions`, and `EmailSettingsValidator`).
  - Frontend Auth UI (`web/src/features/auth/components/Login.test.tsx`): `9/9` Passed + `npm run typecheck` + `npm run lint` (resend email confirmation UI and localized non-enumerating auth errors).
  - *Note:* `AuthorizationAndTenantIsolationTests` (`4` tests) and `MerchantMfaEndToEndTests` (`1` test) require a SQL Server TLS certificate (`TrustServerCertificate=False` in `Production`) and were not runnable against local SQL Server without a trusted TLS cert; they run in CI SQL Server 2022.

---

> **تحديث مصدر 2026-12-09:** أضيف اختبار `CartConcurrencyTests.CartIfMatch_UsesStrongComparisonAndVirtualEmptyCartEtag`، وعُدلت اختبارات Health details لإثبات منع المجهول/التاجر والسماح لـ PlatformAdmin بعد MFA. لم تُنفذ هذه الاختبارات في بيئة تجهيز ZIP لغياب .NET SDK؛ لا تُسجل Passed حتى ظهور CI/نتيجة محلية قابلة لإعادة الإنتاج.

**المرجع:** `OWASP ASVS 5.0.0` + `RetailFlow Test Suites` (`tests/`)  
**الفرع / Commit المرجعي:** `feature/wp-b-supply-chain` (`1a20b7a6d95e46837a7afdd270742c3213be1dcd`)  
**تاريخ التحديث:** `2026-12-04`

> **التمييز الإلزامي لحالات الاختبار:**
> - **Test Executed & Passed (Local SQL `.` / Unit):** نُفذت فعلياً على الكود الحالي ونجحت (`27/27` Unit + `54/54` Security/Host Integration).
> - **Test Exists — CI Run `47126900449` Passed:** اختبارات موجودة في المستودع واجتازت في CI Run `47126900449` (`conclusion: success`) على SQL Server 2022.
> - **Missing / Operational Evidence:** اختبارات ناقصة أو تتطلب بيئة خارجية.

---

> [!WARNING]
> **Historical mapping snapshot — not a current-main compliance count.** This matrix was mapped to `feature/wp-b-supply-chain` / the 2026-12-04 evidence set. The current product baseline is `main` @ `7c6ebd4ed24c3358083140a1adc85f615a93e960` and includes the React/TypeScript client in `web/`. Reconcile applicability, evidence, tests, and CI run IDs against the current baseline before reusing any counts or marking requirements Verified. The current findings and remediation order are in [Security-Assessment-and-Remediation-Plan.md](./Security-Assessment-and-Remediation-Plan.md).

## 1. مصفوفة الاختبارات الفعلية المرتبطة بـ ASVS 5.0.0

| ASVS IDs | السلوك الأمني المثبت | ملف الاختبار وأسماء الاختبارات الفعلية | SQL Server حقيقي؟ | حتمي؟ | حالة التنفيذ على `8e026c4` |
|---|---|---|---|---|---|
| `V4.2.1`, `V6.3.1`, `V6.3.2`, `V15.3.4` | تجاهل `X-Forwarded-For` غير الموثوق، تقييد لكل حساب مستقلاً عن IP، فشل مغلق `503` لـ `RedisAccountRateLimiter` عند عدم الاتصال، وبنية سكربت Lua للنافذة المنزلقة مع TTL | [SecCode03RateLimitingTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Api.IntegrationTests/SecCode03RateLimitingTests.cs): `UntrustedForwardedForHeader_IsIgnored_ByRateLimiter`, `ResetPassword_SameAccount_ThrottledIndependentlyOfIp`, `RedisAccountRateLimiter_WhenDisconnected_FailsClosedWithServiceUnavailable`, `RedisAccountRateLimiter_LuaScript_EnforcesAtomicSlidingWindowWithTtl`, `AuthEndpoint_WithUseRedisAndUnavailableRedis_FailsClosedWith503` | نعم (باستثناء اختبار Redis حي) | نعم | **Test Executed Locally (Live Redis Server Not Tested)** |
| `V6.2.1`, `V6.2.4`, `V6.2.9`, `V6.2.12` | فحص HIBP k-Anonymity (`Add-Padding: true`, مهلة `5s`, فشل مغلق `ServiceUnavailable`)، عدّ نقاط ترميز Unicode (`Rune`, `15..128`)، تطبيع `NFC`، وإرجاع `SuccessRehashNeeded` للتجزئة القديمة غير المطبّعة | [SecCode05RBreachedPasswordTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Api.IntegrationTests/SecCode05RBreachedPasswordTests.cs): `HibpChecker_KnownBreachedPassword_SendsPrefixAndPadding_ReturnsCompromised`, `HibpChecker_ZeroCountPaddedMatch_ReturnsNotCompromised`, `HibpChecker_UpstreamFailureOrMalformedBody_FailsClosedAsServiceUnavailable`, `HibpChecker_Timeout_FailsClosedAsServiceUnavailable`, `PasswordValidator_CountsUnicodeRunes_AndRejectsCompromisedOrUnavailable`, `PasswordValidator_Enforces128CodePointMaximum_AndNormalizesNfcBeforeHibp`, `PasswordHasher_LegacyUnnormalizedV1Hash_VerifiesAndRequestsRehash` | جزئياً (Unit/Mock HTTP + Validator/Hasher) | نعم | **Test Executed Locally (7/7)** |
| `V6.1.3`, `V6.3.8`, `V6.4.1` | `RequireConfirmedEmail = true`، استجابة `/auth/register` غير كاشفة (`200 OK`)، عدم إصدار جلسة قبل التأكيد، جدولة `EmailConfirmation` في `EmailOutbox`، وعدم تكرار حساب/جلسة/outbox | [D03D04EmailConfirmationAndEnumerationTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Api.IntegrationTests/D03D04EmailConfirmationAndEnumerationTests.cs): `PublicRegistration_IsNonEnumerating_RequiresConfirmationBeforeSession_AndEnqueuesOutbox`, `ExistingUnconfirmedMerchantOwner_MustConfirmEmailBeforeLogin` | نعم | نعم | **Test Executed Locally (2/2)** |
| `V16.1.1`, `V16.2.1`, `V16.3.1` | صدور سجلات `RetailFlow.Audit.Merchant` المهيكلة عبر عمليات التاجر في `MerchantEndpoints.cs` دون تسريب ملاحظات حساسة أو `NotFound` | [MerchantAuditLoggingTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Api.IntegrationTests/MerchantAuditLoggingTests.cs): `MerchantMutations_EmitStructuredAuditLogs_AndOmitNotFoundOrSensitiveNotes` | نعم | نعم | **Test Executed Locally (1/1)** |
| `V6.2.1`–`V6.2.7` | حد أدنى `15` وأقصى `1024`، Unicode NFC، رفض الأنماط، وقفل الحساب | [PasswordPolicyHardeningTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Api.IntegrationTests/PasswordPolicyHardeningTests.cs): `TestA_MinimumLength15_*`, `TestB_NoArbitraryCompositionRules_*`, `TestC_D_UnicodeArabicNfc_*`, `TestE_F_G_Blocklist_*` + [PasswordHasherTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Api.IntegrationTests/PasswordHasherTests.cs) | نعم | نعم | **Test Executed & Passed** (`PasswordPolicyHardeningTests`: 4/4) |
| `V6.5.1`–`V6.6.1` | فرض MFA لـ `PlatformAdmin`، فصل `amr=mfa`، منع replay، وقفل MFA | [PlatformAdminMfaHardeningTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Api.IntegrationTests/PlatformAdminMfaHardeningTests.cs): `TestA_ProductionWithoutRequireAdminMfa_*`, `TestB_ProductionWithExplicitRequireAdminMfaFalse_*`, `TestC_DevelopmentBehavior_*`, `TestH_J_K_AuthorizationBypass_*`, وغيرها | نعم | نعم | **Test Executed & Passed** |
| `V11.3.1`, `V11.3.2`, `V14.2.1` | فرض شهادة X.509 في الإنتاج، تدوير المفاتيح، و`PreviousCertificates` | [DataProtectionHardeningTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Api.IntegrationTests/DataProtectionHardeningTests.cs): `TestA`..`TestI` (7 اختبارات) | نعم | نعم | **Test Executed & Passed (7/7)** |
| `V3.4.1`, `V4.2.1`, `V8.1.1` | BOLA, Security Headers (`CSP`, `Permissions-Policy`), `429 Retry-After`, `AllowedHosts` | [OwaspApiSecurityIntegrationTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Api.IntegrationTests/OwaspApiSecurityIntegrationTests.cs), [ProductHostIntegrationTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Api.IntegrationTests/ProductHostIntegrationTests.cs), [SecurityHardeningVerificationTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Api.IntegrationTests/SecurityHardeningVerificationTests.cs) | نعم | نعم | **Test Executed & Passed** (`Owasp` + `ProductHost`); **Exists (`SecurityHardeningVerificationTests`)** |
| `V2.1.1`, `V15.3.1` | ثوابت Domain للطلبات والمخزون وفشل التوصيل | [DomainInvariantsTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Domain.UnitTests/DomainInvariantsTests.cs), [OrderDomainTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Domain.UnitTests/OrderDomainTests.cs), [FailedDeliveryLifecycleDomainTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Domain.UnitTests/FailedDeliveryLifecycleDomainTests.cs) | لا (Unit) | نعم | **Test Executed & Passed (27/27)** |
| `V8.1.1`–`V8.3.1` | BFLA, BOLA, BOPLA, `RoleClaimType` collision, `ScopedRoleStore` | [AuthorizationAndTenantIsolationTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Api.IntegrationTests/AuthorizationAndTenantIsolationTests.cs), [WP02IdentityClaimsAndRoleStoreTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Api.IntegrationTests/WP02IdentityClaimsAndRoleStoreTests.cs), [IdentitySecurityHardeningTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Api.IntegrationTests/IdentitySecurityHardeningTests.cs), [IdentityAdoptionIntegrationTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Api.IntegrationTests/IdentityAdoptionIntegrationTests.cs) | نعم | نعم | **Test Exists — CI Run `47126900449` Passed** |
| `V7.1.1`–`V7.4.1` | حماية تذكرة الجلسة، تزامن التجديد، `RowVersion`، وحصر النطاق | [SqlSessionTicketPayloadProtectionTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Api.IntegrationTests/SqlSessionTicketPayloadProtectionTests.cs), [Sec06SessionIntegrityAndConcurrencyTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Api.IntegrationTests/Sec06SessionIntegrityAndConcurrencyTests.cs), [SqlSessionTicketStoreIdentityScopeTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Api.IntegrationTests/SqlSessionTicketStoreIdentityScopeTests.cs) | نعم | نعم | **Test Exists — CI Run `47126900449` Passed** |
| `V6.3.1`, `V14.2.1` | Email Cooldown (`sp_getapplock`, HMAC), Durable Outbox & Retention | [EmailCooldownProtectionTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Api.IntegrationTests/EmailCooldownProtectionTests.cs), [F06EmailOutboxTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Api.IntegrationTests/F06EmailOutboxTests.cs), [F06EmailOutboxRetentionTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Api.IntegrationTests/F06EmailOutboxRetentionTests.cs) | نعم | نعم | **Test Exists — CI Run `47126900449` Passed** |
| `V2.3.1`, `V15.3.1` | Checkout Idempotency, Lease recovery, Cart ETag | [CheckoutIdempotencyExpirationTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Api.IntegrationTests/CheckoutIdempotencyExpirationTests.cs), [CheckoutLeaseAndCookieScopeTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Api.IntegrationTests/CheckoutLeaseAndCookieScopeTests.cs), [CartEtagCheckoutTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Api.IntegrationTests/CartEtagCheckoutTests.cs) | نعم | نعم | **Test Exists — CI Run `47126900449` Passed** |

---

## 2. تحليل الاختبارات الناقصة ومتطلبات الأدلة التشغيلية (Part 12.2)

| البند المطلوب | الحالة | التصنيف |
|---|---|---|
| 1–7 (Cross-tenant, PlatformAdmin MFA, MFA replay, Recovery code reuse, Session revocation, Concurrency, DP cert failure) | مغطاة باختبارات SQL قائمة (`AuthorizationAndTenantIsolationTests`, `PlatformAdminMfaHardeningTests`, `SqlSessionTicket*`, `DataProtectionHardeningTests`) | **Covered in Suite** |
| 8–9 (Missing `Content-Length` oversized requests & Oversized streamed/chunked bodies) | **غير مختبرة** (`SEC_CODE_02` اختبرت حالة `Content-Length` فقط) | **Missing Test (`SEC-CODE-02`)** |
| 10 (Invalid text lengths > 500 chars on Merchant/Customer endpoints) | **غير مختبرة** (تم تنفيذ الحد في الكود دون اختبار تكامل مخصص لـ `>500`) | **Missing Test (`SEC-CODE-02`)** |
| 11–13 (Rate limiting across multiple IPs, Account-based throttling, Multiple app instances) | منفذ ومختبر محلياً لسلوك `503` وبنية Lua وحساب/IP في `SecCode03RateLimitingTests`؛ **خادم Redis حي متعدد الـ Instances غير مختبر محلياً** | **Partial — Live Multi-Instance Redis Verification Pending (`SEC-CODE-03`)** |
| 14–15 (SMTP delivery failure & Email Outbox recovery) | مغطاة في `F06EmailOutboxTests` و`EmailCooldownProtectionTests` (`RED05`) | **Covered in Suite** |
| 16–17 (Secret leakage & Security event logging) | `RetailFlow.Audit.Merchant` مغطاة في `MerchantAuditLoggingTests`؛ ينقص تصدير OTLP/SIEM (`GAP-015`) و`Gitleaks` في CI | **Partial (`GAP-015` OTLP/SIEM Pending)** |
| 18–20 (SQL Least Privilege, SQL TLS cert validation, Restore & recovery) | تتطلب بيئة SQL Server إنتاجية/تشغيلية ولا تُختبر داخل TestServer | **Operational Evidence Requirement (`GAP-011`)** |
| 21 (`V3.3.1`–`V3.3.5` Cookie attributes & size) | الاختبارات الحالية تفحص بادئة `__Host-RetailFlow.Session=` فقط ولا تفحص صراحةً `HttpOnly`, `SameSite=Lax`, `Secure`, `Path=/`, غياب `Domain`, أو طول `<= 4096` بايت | **Missing Test (`SEC-CODE-06-T`)** |
| 22 (`V14.3.1`–`V14.3.2` Anti-caching & Logout headers) | `WithSensitiveNoStoreCacheControl()` + `UseSensitiveResponseNoStore()` + `Clear-Site-Data: "cookies", "storage"` on `/auth/logout`, verified in `CookieSecurityHardeningTests` & `ResponseCachingSecurityTests` (`10/10` Passed on 2026-12-16). | **Implemented & Tested (`10/10`)** |


## Source archive test delta — 2026-12-09

| المصدر | التغطية المضافة | الحالة |
|---|---|---|
| `ProductHostIntegrationTests.DevelopmentHost_StartsAndServesLiveReadyAndOpenApi` | Anonymous access to `/health/ready/details` is denied in Development. | Added; not executed here. |
| `BackendGapCompletionTests.MerchantCatalog_ReadDraftZoneFulfillment_AndIfMatchPreconditions_AndProblemDetailsWork` | Merchant role is denied access to privileged health diagnostics; coarse readiness remains available. | Added; not executed here. |
| `PlatformAdminMfaHardeningTests.TestD_E_F_G_PlatformAdminMfa_Login_Totp_Recovery_Replay_And_ConcurrentRecovery` | Verified PlatformAdmin MFA session can access the detailed endpoint. | Added; not executed here. |
| `CartConcurrencyTests.CartIfMatch_UsesStrongComparisonAndVirtualEmptyCartEtag` | Cart virtual empty ETag, weak/malformed/list/wildcard semantics. | Added; not executed here. |
| `MerchantCatalogConcurrencyTests.Category_IfMatch_Missing_Weak_Invalid_Stale_Multiple_And_Valid_Semantics` | Merchant Category missing/weak/invalid/stale/multiple/valid precondition behavior. | Existing coverage; not executed here. |
| `MerchantCatalogConcurrencyTests.Category_IfMatch_Missing_Weak_Invalid_Stale_Multiple_And_Valid_Semantics` | Merchant Category `If-Match` strong comparison and multiple-tag contract. | Existing coverage; not executed here. |
| `FailedDeliveryApiAndServiceTests.EndToEndGate_Fail_CancelPostDispatch_MixedDisposition_NoDoubleWriteOff_AndRetryIdempotency` | Merchant order weak/malformed/stale/list/wildcard If-Match; missing required precondition; idempotent replay. | Updated; not executed here. |

لا توجد نتيجة `dotnet test` أو CI run لهذه التغييرات في حزمة ZIP. راجع `Security-Implementation-Update-2026-12-09.md` لتفاصيل toolchain blocker.
