# مصفوفة تحقق أمني مستندة إلى OWASP


> **مصالحة مصدر 2026-12-09:** هذه الوثيقة تتضمن لقطة أقدم من `RetailFlow-Audit.zip`، وليست دليلاً على حالة الأرشيف الحالي. المصدر الحالي يضم React/TypeScript في `web/`، ويحمل تحديثات Health وIf-Match وSupply Chain في [Security-Implementation-Update-2026-12-09.md](./Security-Implementation-Update-2026-12-09.md). لا تُعد أرقام ASVS أو حالات CI القديمة إعادة تحقق حالية؛ لا يوجد `.git` داخل ZIP ولا تم تشغيل الاختبارات في بيئة هذه المراجعة.

## Current codebase reconciliation — 2026-12-16

Since the `2026-12-04` snapshot below, the codebase now includes: `MerchantOwner` mandatory TOTP MFA, MFA-protected `/health/ready/details`, strict RFC 9110 `If-Match`, `web/` CodeQL + CycloneDX SBOM + `npm audit`, Login-CSRF `IsSameOriginIfPresent` on all unsafe routes (`AnonymousAuthCsrfAndContentTypeTests`), nested BOLA/BFLA/BOPLA route matrix (`RouteAuthorizationMatrixTests`), distributed `GlobalLimiter` via `RedisHttpPartitionRateLimiter` + HMAC-hashed IP keys, `Clear-Site-Data: "cookies", "storage"` on logout (`CookieSecurityHardeningTests`), and `OpenApiContractInventoryTests`. See [Security-Assessment-and-Remediation-Plan.md](./Security-Assessment-and-Remediation-Plan.md) and [Security-Test-Matrix.md](./Security-Test-Matrix.md).

---


> هذه ليست شهادة OWASP ASVS. المصفوفة تربط الممارسات بالملاحظات الموجودة، وتوضح ما يحتاج إلى اختبار/دليل. لا تُعلن أي مستوى ASVS قبل اختيار المستوى رسمياً وتشغيل verification مناسب.  
> **حزمة الـ Security Baseline الكاملة (ASVS 5.0.0):** راجع [ASVS-5.0-Security-Requirements-Matrix.md](./ASVS-5.0-Security-Requirements-Matrix.md)، [Threat-Model.md](./Threat-Model.md)، [Security-Gap-Register.md](./Security-Gap-Register.md)، [Security-Test-Matrix.md](./Security-Test-Matrix.md)، [Security-Remediation-Backlog.md](./Security-Remediation-Backlog.md)، و[Security-Sign-Off.md](./Security-Sign-Off.md).

> [!WARNING]
> **Historical mapping snapshot — not a current-main compliance count.** This matrix was mapped to `feature/wp-b-supply-chain` / the 2026-12-04 evidence set. The current product baseline is `main` @ `7c6ebd4ed24c3358083140a1adc85f615a93e960` and includes the React/TypeScript client in `web/`. Reconcile applicability, evidence, tests, and CI run IDs against the current baseline before reusing any counts or marking requirements Verified. The current findings and remediation order are in [Security-Assessment-and-Remediation-Plan.md](./Security-Assessment-and-Remediation-Plan.md).

| مجال التحقق | الدليل الحالي | الحالة التوثيقية | العمل المطلوب |
|---|---|---|---|
| Authentication | Cookie auth, PBKDF2-HMAC-SHA512 (`RetailFlowPasswordHasher`), `15..128` Unicode `Rune` + NFC + legacy `SuccessRehashNeeded` + HIBP k-Anonymity (`Add-Padding: true`, 5s default timeout, fail-closed), `RequireConfirmedEmail=true`, non-enumerating `/auth/register` (`200 OK`, no session before confirmation), `PlatformAdmin` mandatory TOTP MFA (`RequireAdminMfa=true`; Passkeys deferred), replay protection, lockout (`5`/`15m`), single-use recovery codes, unified `401` pre-auth failure & dummy hash timing mitigation | Verified in Code + Local SQL Tests (`PasswordPolicyHardeningTests`, `SecCode05RBreachedPasswordTests`, `D03D04EmailConfirmationAndEnumerationTests`, `PlatformAdminMfaHardeningTests`; TOTP only) | إضافة WebAuthn/Passkeys (`D-05`) ومزود بريد مُدار بدلاً من `SmtpEmailSender` (`D-06`) |
| Session management | `__Host-` secure HttpOnly Lax cookie + `RetailFlowCookieAuthenticationHandler` (Application scheme only) + `SqlSessionTicketStore` (`IDataProtector` purpose `RetailFlow.Api.Auth.SqlSessionTicketStore.v1` + `sessionKey` binding, `rf_session_metadata_version = "1"`, whole-second UTC canonicalization, `RowVersion` optimistic concurrency, atomic `BeginTransactionAsync` revocation) + per-session `amr=mfa` + `ValidationInterval=Zero` + `MaintenanceBackgroundService` cleanup | Verified (SQL Tests: `SqlSessionTicketPayloadProtectionTests`, `Sec06SessionIntegrityAndConcurrencyTests`, `SessionLifetimeHardeningTests`) | التحقق من تزويد شهادة Data Protection وإعدادات DB/TDE في بيئة الإنتاج واستكمال تصريف النسخ القديمة عند النشر |
| Authorization | `PlatformAdmin` (`mfa_enrolled=true`, `amr=mfa`) vs `PlatformAdminEnrollment`, role policies, tenant `store_id` claim match filters (including `storeAuth`), BFLA matrix | Verified (`AuthorizationAndTenantIsolationTests`, `PlatformAdminMfaHardeningTests`, `SecurityHardeningVerificationTests`) | مراجعة دورية لأي endpoints جديدة |
| BOLA / API1 & BOPLA / API3 | tenant-scoped & customer-scoped queries, positional command records, SQL Server tests for nested IDs & over-posting | Verified (`AuthorizationAndTenantIsolationTests`, `OwaspApiSecurityIntegrationTests`) | توسيع التغطية عند إضافة أي endpoints أو DTOs جديدة |
| CSRF | `X-CSRF: 1` + `IsSameOriginIfPresent` (`Sec-Fetch-Site`/`Origin`/`Referer`) + No CORS + JSON-only | Partial / Verified in API (`EndToEndCommerceAuthIntegrationTests`) | التحقق من استهلاك `X-CSRF: 1` فعلياً في `web/` وتفعيل Product Host Playwright E2E في CI؛ `IAntiforgery` ليس شرطاً في Same-Origin contract الحالي |
| API resource consumption / API4 | `RedisAccountRateLimiter` (`StackExchange.Redis` `3.5.0`, atomic Lua sliding window + TTL, HMAC-SHA256 keys, `Retry-After`, fail-closed `503` in Production; `InMemoryAccountRateLimiter` fallback) + global fixed-window IP rate limiter + `SqlEmailCooldownStore` (`60s`) + `EmailOutbox` (`100ms` floor) | Partially Verified (`SecCode03RateLimitingTests` verified disconnected `503` + Lua structure; live Redis server not tested locally; `EmailCooldownProtectionTests`, `F06EmailOutboxTests`) | اختبار خادم Redis حي متعدد الـ Instances وضبط `KnownProxies`/Edge WAF (`D-01`) |
| Security misconfiguration / API8 | HSTS, HTTPS redirect, host filtering, `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy`, API `Content-Security-Policy` | Partial / Verified (`OwaspApiSecurityIntegrationTests`, `SecurityHardeningVerificationTests`) | إعداد production `AllowedHosts` وproxy trust، ومراجعة CSP للـ assets المبنية من `web/` مع اختبار المتصفح |
| Error handling | ProblemDetails and exception handler in Production | Partial | تحقق من كل exceptions وعدم تسرب بيانات داخلية |
| Data protection | Cookie settings, `PersistKeysToDbContext` + X.509 `CertificateXmlEncryptor` (`DataProtectionSetup.cs`) | Verified in Code (`DataProtectionHardeningTests`) — Production Cert Pending | تزويد شهادة الإنتاج، DB TDE/backups, PII inventory |
| Input validation | Catalog validation + Domain invariants | Partial | DTO validation contract لكل endpoint وmax request body |
| Logging/audit | Structured `Audit:` logs (`RetailFlow.Audit.Auth`, `RetailFlow.Audit.Platform`, `RetailFlow.Audit.Security`, `RetailFlow.Audit.Merchant` across merchant mutations in `MerchantEndpoints.cs`) | Partial (Code + Local Tests `MerchantAuditLoggingTests` — OTLP/SIEM Pending) | إضافة OpenTelemetry/SIEM المركزي (`GAP-015`) |
| Inventory/Checkout concurrency | `RowVersion` + unique idempotency key + canonical cart fingerprint (`GAP-001`) + reservation release worker (`GAP-002`) + `WP-05` + `CART-FIX-01` + `CART-ETAG-01` | Partial (SQL Integration Tested — Load Pending) | اختبارات الحمل والتزامن تحت الضغط (`GAP-018`) والتحقق من `CART-ETAG-01` على SQL Server 2022 في CI |
| API inventory/versioning | dynamic OpenAPI in Development | Partial | API versioning/deprecation and published spec |

## OWASP references

- **ASVS 5.0.0**: إطار متطلبات تحقق أمني لتطبيقات الويب والخدمات، منشور 30 May 2025.
- **OWASP API Security Top 10 2023**: أهم ما يرتبط بهذا النظام API1 BOLA وAPI2 Broken Authentication وAPI3 property authorization وAPI4 resource consumption وAPI5 function-level authorization وAPI6 sensitive business flows وAPI8 misconfiguration وAPI9 inventory.
- **Password Storage Cheat Sheet** و**Session Management Cheat Sheet** و**CSRF Prevention Cheat Sheet**.

## Gate before production security sign-off

1. تحديد ASVS target level ونطاق المكونات.
2. threat model للمتجر/المنصة/session/checkout.
3. مراجعة code لكل endpoint وليس عينة فقط.
4. تشغيل SAST, dependency scan, secret scan, DAST/API tests.
5. اختبار cross-tenant BOLA and function-level authorization.
6. اختبار session fixation/logout/revocation/CSRF على browser.
7. اختبار concurrency وrate limit تحت الضغط.
8. معالجة findings ثم حفظ أدلة قابلة لإعادة التشغيل.


## Source implementation delta — 2026-12-09 (not yet independently verified)

| OWASP area | Current archive delta | Evidence status |
|---|---|---|
| API4 Resource Consumption / API8 Misconfiguration | Detailed `/health/ready/details` diagnostics are protected by `PlatformAdmin` and Platform identity scope; `/health/ready` is coarse; health readiness routes have a per-IP in-process limiter. | Source change + tests added/updated; tests not executed; multi-instance limiter remains open. |
| API concurrency / conditional request integrity | Cart, Customer/Merchant Orders, Category, Product, Inventory and Delivery-Zone mutation paths use the shared `If-Match` parser/precondition with strong comparison, list and wildcard handling, `400` malformed, `412` mismatch, and existing required-precondition `428` behavior. | Source change + regression tests; no execution evidence for this archive. See `Security-Implementation-Update-2026-12-09.md`. |
| Security Misconfiguration / Supply Chain | Added npm audit, Web CycloneDX SBOM, and CodeQL JavaScript/TypeScript in addition to existing .NET controls. | Workflow source only; latest GitHub Actions run and generated artifacts must be reviewed. |
| Browser CSRF/XSS/session | `web/` source exists; current browser consumption of the cookie/CSRF contract and Product Host delivery path have not been verified. | E2E/Axe and ASVS remapping still required. |

This delta does not recalculate the historical ASVS counters in the table above and does not constitute ASVS Level 2 conformance.
