# خطة معالجة الأمن المرتبة حسب المخاطر (Security Remediation Backlog)

**المرجع:** `OWASP ASVS 5.0.0` + `Security-Gap-Register.md`  
**الفرع / Commit المرجعي:** `feature/security-asvs5-baseline` (`03125376ce8d373b59c50891572fbbcb035d71c0`)  
**تاريخ التحديث:** 2026-12-03

---

## 1. حزم العمل البرمجية والوثائقية (Work Packages)

| Work Package | الأولوية | الطبقة | النطاق والهدف | الاعتماديات | حالة الاعتماد |
|---|---|---|---|---|---|
| **DOC-SEC-01 & DOC-SEC-02** | **P0** | Tier 3 (Docs-only) | مزامنة وثائق الأمن وبناء مصفوفة `ASVS 5.0.0` (`345` متطلباً) ومواصفات `SEC-CODE-03` و`SEC-SUPPLY-01`. | لا يوجد | **Executed in `SEC-BASELINE-REVIEW-02`** |
| **SEC-CODE-03** | **P0** | Tier 3 | تنفيذ Rate Limiting موزع/حسابي مدعوم بـ SQL Server (`HMAC-SHA256`) لـ `login`, `reset-password`, `confirm-email`, `2fa/*` وضبط `KnownProxies` (المواصفة: [SEC-CODE-03-Rate-Limiting-Architecture-Decision.md](./SEC-CODE-03-Rate-Limiting-Architecture-Decision.md)). | قرار المالك حول العتبات والبروكسي | **Pending Owner Approval** |
| **SEC-CODE-02-T** | **P1** | Tier 2/3 | إضافة اختبارات chunked/missing `Content-Length` (`413`) وحدود `500` حرف وعقد تحقق موحد لبقية DTOs. | لا يوجد | **Pending Work Package** |
| **SEC-CODE-05-R** | **P1** | Tier 3 | تقييم وترقية آلية حظر كلمات المرور المخترقة (Offline dataset أو k-Anonymity) ومعالجة Unicode code points مقابل UTF-16 (`NIST SP 800-63B-4`). | قرار المالك حول الآلية | **Pending Owner Decision** |
| **SEC-CODE-06-T** | **P1** | Tier 2 | إضافة اختبارات `Set-Cookie` (`Secure`, `SameSite=Lax`, `HttpOnly`, `Path=/`, غياب `Domain`, طول `<= 4096`, خلو القيمة من PII) ومراجعة/إزالة `ExternalScheme` و`TwoFactorRememberMeScheme` غير المستخدمة. | لا يوجد | **Pending Work Package** |
| **SEC-CODE-07** | **P0/P1** | Tier 3 | إضافة `Cache-Control: no-store` على استجابات API المصادق عليها والحساسة (`V14.3.2`) + تقييم `Clear-Site-Data` على `/logout` (`V14.3.1`) مع اختبارات التكامل. | لا يوجد | **Pending Work Package** |
| **SEC-SUPPLY-02** | **P1** | Tier 2/3 | ترقية فحص NuGet في `ci.yml` إلى JSON حتمي، إضافة `packages.lock.json`، Secret Scanning، SBOM، SAST (CodeQL)، وAction SHA pinning (المواصفة: [SEC-SUPPLY-01-Supply-Chain-Security-Assessment.md](./SEC-SUPPLY-01-Supply-Chain-Security-Assessment.md)). | موافقة المالك | **Pending Work Package** |

---

## 2. بوابات البنية التحتية والتشغيل (Infrastructure & Operational Gates — P0/P1)

1. **`GAP-004` (P0 — Data Protection):** تزويد شهادة X.509 الفعلية، النسخ الاحتياطي، التدوير، وإثبات استعادة المفاتيح عبر Instances متعددة.
2. **`GAP-009` (P0 — Email & PlatformAdmin MFA):** تهيئة SMTP (`EnableSsl=true`, `PublicBaseUrl` HTTPS)، مفتاح `EmailCooldown:FingerprintKeyBase64` (64 بايت)، تسجيل MFA لحساب `PlatformAdmin` الإنتاجي، وتوثيق إجراء الاسترداد.
3. **`GAP-011` (P0 — SQL Server & Deployment):** فصل حساب DB للتطبيق (`Least Privilege` دون `sysadmin`) عن حساب Migration، فرض TLS دون `TrustServerCertificate=True`، تفعيل TDE وSQL Server Audit، وتنفيذ Restore Drill (`RPO`/`RTO`).
4. **`GAP-015` (P1 — Monitoring):** ربط OpenTelemetry / SIEM المركزي، تنبيهات فشل الجلسات/المصادقة، وتوسيع `Audit:` لتشمل بقية تعديلات التاجر.
5. **`GAP-018` (P1 — Performance & Concurrency):** اختبارات الحمل (`k6`/`NBomber`) لقياس `P95`, `P99`, Throughput, Deadlocks.

---

## 3. قرارات مالك المشروع المطلوبة (Owner Decisions)

1. تم اعتماد مستوى **`OWASP ASVS 5.0.0 — Level 2`** رسمياً في [SECURITY-ASSURANCE-PROGRAM.md](./SECURITY-ASSURANCE-PROGRAM.md) *(مع تقييم انتقائي لمتطلبات L3 ذات الصلة بمخاطر `PlatformAdmin` والتزامن)*.
2. حسم سياسة **`RequireConfirmedEmail`** وحسم مقبولية `409 Conflict` في `/auth/register` مقابل account enumeration.
3. قرار **`Passkeys / WebAuthn`** لحساب `PlatformAdmin` (مقاومة التصيد) وMFA لـ `MerchantOwner`.
4. اعتماد عتبات `SEC-CODE-03` وسياسة احتفاظ PII وسجلات التدقيق.

---

## 4. بوابة أمان React SPA المستقبلية (`GAP-006` — Conditional Gate)

> لا توجد ملفات React SPA في المستودع حالياً. عند بناء الواجهة في `wwwroot/` بنمط Same-Origin (`ADR-007`)، تُلزم القائمة التالية:

- **Authentication & Sessions:** الاعتماد الكامل على `__Host-RetailFlow.Session` (`HttpOnly`) دون تخزين أي توكنات في `localStorage`/`sessionStorage`؛ معالجة `401`/`403` بإعادة توجيه آمنة ومسح حالة العميل عند انتهاء الجلسة أو تبديل المتجر (`Tenant switching`).
- **CSRF:** إضافة `IAntiforgery` synchronizer token من الخادم مع `X-CSRF: 1` و`SameSite=Lax`.
- **XSS & CSP:** منع `dangerouslySetInnerHTML` (أو تعقيم صارم عبر DOMPurify عند الضرورة)، فرض `Content-Security-Policy` لـ HTML (`script-src 'self'` دون `'unsafe-inline'`)، وترميز المخرجات في React.
- **API & Concurrency Hygiene:** استخدام `AbortController`، منع الإرسال المزدوج (`Double submission`)، إرسال `Idempotency-Key` في `Checkout` و`RetryDelivery`، ومزامنة عقود TypeScript مع OpenAPI (`GAP-013`).
- **Verification:** تشغيل اختبارات Playwright E2E على `Product Host` الفعلي (وليس فقط `SessionTransportSpike`).
