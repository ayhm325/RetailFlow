# مصفوفة تحقق أمني مستندة إلى OWASP

> هذه ليست شهادة OWASP ASVS. المصفوفة تربط الممارسات بالملاحظات الموجودة، وتوضح ما يحتاج إلى اختبار/دليل. لا تُعلن أي مستوى ASVS قبل اختيار المستوى رسمياً وتشغيل verification مناسب.  
> **حزمة الـ Security Baseline الكاملة (ASVS 5.0.0):** راجع [ASVS-5.0-Security-Requirements-Matrix.md](./ASVS-5.0-Security-Requirements-Matrix.md)، [Threat-Model.md](./Threat-Model.md)، [Security-Gap-Register.md](./Security-Gap-Register.md)، [Security-Test-Matrix.md](./Security-Test-Matrix.md)، [Security-Remediation-Backlog.md](./Security-Remediation-Backlog.md)، و[Security-Sign-Off.md](./Security-Sign-Off.md).

| مجال التحقق | الدليل الحالي | الحالة التوثيقية | العمل المطلوب |
|---|---|---|---|
| Authentication | Cookie auth, PBKDF2-HMAC-SHA512 (`RetailFlowPasswordHasher`), `PlatformAdmin` mandatory TOTP MFA (`RequireAdminMfa=true`), replay protection, lockout (`5`/`15m`), single-use recovery codes, unified `401` pre-auth failure & dummy hash timing mitigation (`SEC-03`) | Verified (Code + SQL Tests; TOTP only; timing discrepancy reduced, not eliminated) | تقييم إضافة WebAuthn/Passkeys لمقاومة Phishing (NIST AAL2) وتفعيل SMTP الإنتاجي |
| Session management | `__Host-` secure HttpOnly Lax cookie + `RetailFlowCookieAuthenticationHandler` (Application scheme only) + `SqlSessionTicketStore` (`IDataProtector` purpose `RetailFlow.Api.Auth.SqlSessionTicketStore.v1` + `sessionKey` binding, `rf_session_metadata_version = "1"`, whole-second UTC canonicalization, `RowVersion` optimistic concurrency, atomic `BeginTransactionAsync` revocation) + per-session `amr=mfa` + `ValidationInterval=Zero` + `MaintenanceBackgroundService` cleanup | Verified (SQL Tests: `SqlSessionTicketPayloadProtectionTests`, `Sec06SessionIntegrityAndConcurrencyTests`, `SessionLifetimeHardeningTests`) | التحقق من تزويد شهادة Data Protection وإعدادات DB/TDE في بيئة الإنتاج واستكمال تصريف النسخ القديمة عند النشر |
| Authorization | `PlatformAdmin` (`mfa_enrolled=true`, `amr=mfa`) vs `PlatformAdminEnrollment`, role policies, tenant `store_id` claim match filters (including `storeAuth`), BFLA matrix | Verified (`AuthorizationAndTenantIsolationTests`, `PlatformAdminMfaHardeningTests`, `SecurityHardeningVerificationTests`) | مراجعة دورية لأي endpoints جديدة |
| BOLA / API1 & BOPLA / API3 | tenant-scoped & customer-scoped queries, positional command records, SQL Server tests for nested IDs & over-posting | Verified (`AuthorizationAndTenantIsolationTests`, `OwaspApiSecurityIntegrationTests`) | توسيع التغطية عند إضافة أي endpoints أو DTOs جديدة |
| CSRF | `X-CSRF: 1` + `IsSameOriginIfPresent` (`Sec-Fetch-Site`/`Origin`/`Referer`) + No CORS + JSON-only | Partial / Verified in API (`EndToEndCommerceAuthIntegrationTests`) | إضافة `IAntiforgery` synchronizer token واختبارات متصفح عند بناء React SPA |
| API resource consumption / API4 | global fixed-window rate limiter + `AuthPermitLimit=20` for `/auth/login`, `register`, `forgot-password`, `reset-password`, `confirm-email`, `resend-confirmation`, `2fa/*` + `WP-SEC01-C` (`ADR-008`) SQL-backed per-account & per-recipient email cooldown + `F-06` (`ADR-009`) durable SQL outbox & `100ms` async response floor | Partial / Verified for `WP-SEC01-C` & `F-06` (`EmailCooldownProtectionTests`, `F06EmailOutboxTests`, `F06EmailOutboxRetentionTests`) | استكمال بقية بنود `SEC-01` (تحديد معدل تسجيل الدخول/التجديد/MFA) وتقييم distributed rate limiting عند تعدد Instances |
| Security misconfiguration / API8 | HSTS, HTTPS redirect, host filtering, `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy`, API `Content-Security-Policy` | Partial / Verified (`OwaspApiSecurityIntegrationTests`, `SecurityHardeningVerificationTests`) | إعداد production `AllowedHosts`, proxy trust, وCSP للـ React SPA |
| Error handling | ProblemDetails and exception handler in Production | Partial | تحقق من كل exceptions وعدم تسرب بيانات داخلية |
| Data protection | Cookie settings, `PersistKeysToDbContext` + X.509 `CertificateXmlEncryptor` (`DataProtectionSetup.cs`) | Verified in Code (`DataProtectionHardeningTests`) — Production Cert Pending | تزويد شهادة الإنتاج، DB TDE/backups, PII inventory |
| Input validation | Catalog validation + Domain invariants | Partial | DTO validation contract لكل endpoint وmax request body |
| Logging/audit | Structured `Audit:` logs (`RetailFlow.Audit.Auth`, `RetailFlow.Audit.Platform`, `RetailFlow.Audit.Security`) for auth, MFA, platform, CSRF, rate-limit, and tenant violations | Partial (Code Implemented — OTLP/SIEM Pending) | إضافة OpenTelemetry/SIEM المركزي وسجلات تعديلات التاجر (`GAP-015`) |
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
