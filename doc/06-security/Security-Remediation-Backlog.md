# خطة معالجة الأمن المرتبة حسب المخاطر (Security Remediation Backlog)


> **مصالحة مصدر 2026-12-09:** هذه الوثيقة تتضمن لقطة أقدم من `RetailFlow-Audit.zip`، وليست دليلاً على حالة الأرشيف الحالي. المصدر الحالي يضم React/TypeScript في `web/`، ويحمل تحديثات Health وIf-Match وSupply Chain في [Security-Implementation-Update-2026-12-09.md](./Security-Implementation-Update-2026-12-09.md). لا تُعد أرقام ASVS أو حالات CI القديمة إعادة تحقق حالية؛ لا يوجد `.git` داخل ZIP ولا تم تشغيل الاختبارات في بيئة هذه المراجعة.

## Current codebase reconciliation — 2026-12-16 (`feature/merchant-dashboard-completeness`)

- **Closed in Code & Verified Locally:** `SEC-CODE-07` (`Cache-Control: no-store` + `Clear-Site-Data: "cookies", "storage"` on logout, `10/10` tests), `R-05` (Login-CSRF `IsSameOriginIfPresent` + non-JSON rejection), `R-15` (`RouteAuthorizationMatrixTests`), `R-03` (`GlobalLimiter` Redis distribution + HMAC-hashed IP keys), `R-13` (`OpenApiContractInventoryTests`), and `Incident-Response-Runbook.md`. Also previously implemented on `main`: `web/` React SPA (`WP-HOST-01` / `WP-QA-01`), `MerchantOwner` MFA, `If-Match`, `/health/ready/details` auth, and `web/` supply-chain checks.
- **Historical Note:** Section 4 below ("لا توجد ملفات React SPA في المستودع حالياً") is retained only as a superseded `2026-12-04` snapshot note; React SPA exists in `web/` and is built into `wwwroot/` via `WP-HOST-01`.
- **Remaining Open Gates:** Production provisioning (`GAP-004`, `GAP-011`, `R-04`, `R-11`), `D-05` Passkeys, `D-06` managed email provider, live multi-instance Redis, `OTLP/SIEM` exporter wiring (`GAP-015`), load testing (`GAP-018`), CI `frontend-e2e` PR run, and PDPL legal review (`R-12`).

---


**المرجع:** `OWASP ASVS 5.0.0` + `Security-Gap-Register.md`
**الفرع / Commit المرجعي:** `feature/wp-b-supply-chain` @ `1a20b7a6d95e46837a7afdd270742c3213be1dcd`
**تاريخ التحديث التاريخي:** `2026-12-04`

---

> [!WARNING]
> **Historical snapshot — superseded for current-main status (2026-12-09).** This backlog describes the earlier `feature/wp-b-supply-chain` baseline @ `1a20b7a6d95e46837a7afdd270742c3213be1dcd`. In particular, its final section says the React SPA does not exist; that statement is stale because the current repository includes `web/`. Use [Security-Assessment-and-Remediation-Plan.md](./Security-Assessment-and-Remediation-Plan.md) as the current remediation plan. Retain this document only for historical Stage-3 decisions until its rows are revalidated.

## 1. حزم العمل البرمجية والوثائقية (Work Packages)

| Work Package | الأولوية | الطبقة | النطاق والهدف | الاعتماديات | حالة الاعتماد |
|---|---|---|---|---|---|
| **DOC-SEC-01 & DOC-SEC-02** | **P0** | Tier 3 (Docs-only) | مزامنة وثائق الأمن وبناء مصفوفة `ASVS 5.0.0` (`345` متطلباً) ومواصفات `SEC-CODE-03` و`SEC-SUPPLY-01`. | لا يوجد | **Executed in `SEC-BASELINE-REVIEW-02`** |
| **SEC-CODE-03** | **P0** | Tier 3 | تنفيذ `D-01`: `RedisAccountRateLimiter` (`StackExchange.Redis` `3.5.0`, نافذة منزلقة ذرية بـ Lua + TTL, مفاتيح `HMAC-SHA256`, `Retry-After`, فشل مغلق `503` في Production) + `InMemoryAccountRateLimiter` كبديل مشروط. المواصفة: [SEC-CODE-03-Rate-Limiting-Architecture-Decision.md](./SEC-CODE-03-Rate-Limiting-Architecture-Decision.md). | اختبار خادم Redis حي متعدد الـ Instances وضبط `KnownProxies` وEdge/WAF | **Implemented in Code & Locally Tested (`503` + Lua); Live Multi-Instance Redis Pending** |
| **SEC-CODE-02-T** | **P1** | Tier 2/3 | فرض `BoundedRequestBodyStream` لطلبات `Content-Length == null` (`chunked`) في `ProductHostExtensions.cs` + اختبارات `RequestLimitsAndValidationTests` و`SecurityBaselineRemediationTests` + إغلاق **WP-A**. | لا يوجد | **Verified (Wave 1 Merged)** |
| **SEC-CODE-05-R** | **P1** | Tier 3 | تنفيذ `D-02`: `15..128` نقطة ترميز Unicode (`Rune`)، تطبيع `NFC`، إرجاع `SuccessRehashNeeded` للتجزئات القديمة غير المطبّعة، وفحص HIBP Online k-Anonymity (`Add-Padding: true`, مهلة `5s`, فشل مغلق) في `RetailFlowPasswordValidator` و`HibpCompromisedPasswordChecker` و`RetailFlowPasswordHasher`. | لا يوجد | **Implemented in Code & Locally Tested (`SecCode05RBreachedPasswordTests`)** |
| **SEC-CODE-06-T** | **P1** | Tier 2 | إضافة اختبارات `Set-Cookie` (`Secure`, `SameSite=Lax`, `HttpOnly`, `Path=/`, غياب `Domain`, طول `<= 4096`, خلو القيمة من PII) وتصلب كوكيز `ExternalScheme` و`TwoFactorRememberMeScheme` صراحةً دون إزالتها (`__Host-`, `SecurePolicy.Always`, `HttpOnly`, `SameSite=Strict`, `Path=/`) مع `CookieSecurityHardeningTests` (`3/3` Release) و`Sec06SessionIntegrityAndConcurrencyTests` + `SqlSessionTicketPayloadProtectionTests` (`29/29` Release). | لا يوجد | **Partially Verified (Wave 1)** *(Merged into `main`; CI Run `47290250469` passed.)* |
| **SEC-CODE-07** | **P0/P1** | Tier 3 | `Cache-Control: no-store` مطبق على استجابات API الحساسة عبر `WithSensitiveNoStoreCacheControl()` + `UseSensitiveResponseNoStore()` مع تغطية `ResponseCachingSecurityTests` في المصدر الحالي. `Clear-Site-Data` مطلب منفصل (`V14.3.1`) ويحتاج قراراً وتكاملاً مع سلوك React SPA قبل تنفيذه. | لا يوجد | **Implemented in source; test execution pending for this archive. Historical CI result does not verify this archive.** |
| **SEC-SUPPLY-02** | **P1** | Tier 2/3 | ترقية فحص NuGet في `ci.yml` إلى JSON حتمي، تفعيل `Directory.Build.props` + `packages.lock.json` (`--locked-mode`)، تثبيت Actions بـ Full Commit SHA، وإضافة `security-supply-chain.yml` (`Gitleaks`, `CycloneDX SBOM`, `CodeQL C#`, `Dependency Review`). *(المواصفة: [SEC-SUPPLY-01-Supply-Chain-Security-Assessment.md](./SEC-SUPPLY-01-Supply-Chain-Security-Assessment.md))*. | موافقة المالك | **Partially Verified (Wave 1)** *(Merged into `main`; CI Run `47292166454` & Supply Chain Run `47292166527` passed.)* |

---

## 2. بوابات البنية التحتية والتشغيل (Infrastructure & Operational Gates — P0/P1)

1. **`GAP-004` (P0 — Data Protection):** تنفيذ ضوابط `D-07` المعتمدة (`Deferred — Stage 3`): تزويد شهادة X.509 الفعلية المستقلة عن شهادات/مفاتيح SQL، تدويرها، نسخها الاحتياطي المستقل، وإثبات استعادة Key Ring عبر Instances متعددة.
2. **`GAP-009` (P0 — Email Lifecycle, Delivery & MFA/Passkeys):** تم تنفيذ `D-03` (`RequireConfirmedEmail = true` + عدم إصدار جلسة قبل التأكيد + إرجاع `200 OK` غير كاشف في `/auth/register`) وفرض TOTP لـ `PlatformAdmin` مع الإبقاء على `EmailOutbox` + `SmtpEmailSender`. ويبقى معلقاً: Passkeys (`D-05`)، استبدال `SmtpEmailSender` بمزود معاملاتي مُدار مع Webhooks ومراجعة PDPL (`D-06`)، ومفتاح `EmailCooldown:FingerprintKeyBase64` الإنتاجي.
3. **`GAP-011` (P0 — SQL Server 2022 & Production Infrastructure):** تنفيذ سياسة `D-07` المعتمدة (`Owner Approved — Security Policy & Architecture Direction`, `Deferred — Stage 3`): فصل هويات `Runtime`/`Migration`/`Backup`/`DBA` بأقل صلاحية، عزل الشبكة وفرض TLS (`TrustServerCertificate=False` وتقييم Strict Encryption/TDS 8.0)، `TDE` وحماية النسخ الاحتياطية، `SQL Server Audit`، تقييم `CIS SQL Server 2022 Benchmark`، و**Restore Drill فعلي معزول** *(الاستضافة والطبعة وآلية المصادقة و`RPO`/`RTO` بعد BIA مؤجلة؛ ومدد الاحتفاظ خاضعة لـ `D-08`)*.
4. **`GAP-015` (P1 — Privacy, Logging & Monitoring):** تنفيذ حوكمة `D-08` المعتمدة (`Owner Approved — Privacy Policy & Governance Direction`, `Deferred — Stage 3`): Data Inventory، سجل المعالجين، سير عمل حقوق أصحاب البيانات (`15` يوم عمل / `10` أيام للشكاوى)، جدول الاحتفاظ ومحو النسخ الاحتياطية (مع حفظ `EmailOutbox` `30d`/`90d`)، تنقيح السجلات و`HMAC` (`pseudonymization`)، OpenTelemetry/SIEM، توسيع `Audit:`، وتقييم `DPO`/`DPIA`/النقل عبر الحدود والخرق (`24h`/`72h`) بعد المراجعة القانونية المؤهلة.
5. **`GAP-018` (P1 — Performance & Concurrency):** اختبارات الحمل (`k6`/`NBomber`) لقياس `P95`, `P99`, Throughput, Deadlocks.

---

## 3. قرارات مالك المشروع المطلوبة (`Stage-2-Owner-Decisions.md`)

تم توثيق وتفصيل جميع قرارات المالك (`D-01` إلى `D-08`) وتوصياتها الافتراضية وبدائلها المرفوضة في السجل المرجعي الموحد: [Stage-2-Owner-Decisions.md](./Stage-2-Owner-Decisions.md).
- **المعتمد مسبقاً:** `OWASP ASVS 5.0.0 — Level 2` ([SECURITY-ASSURANCE-PROGRAM.md](./SECURITY-ASSURANCE-PROGRAM.md))، وجميع قرارات المالك الثمانية (`D-01` و`D-06`: `Owner Approved — Architecture Direction`؛ `D-02`–`D-05` و`D-07`: `Owner Approved — Security Policy & Architecture Direction`؛ `D-08`: `Owner Approved — Privacy Policy & Governance Direction`) — جميعها بتحفظ **`Deferred — Stage 3`** دون شهادة امتثال قانوني أو اختيار نهائي للمزودين/الاستضافة/مدد الاحتفاظ الفردية.
- **حالة Stage 2 & Stage 3:** **Stage 2 — Formally Closed (`2026-12-04`, Product Owner Authorized)**؛ حزمة **Wave 1** مدمجة في `main` (`69df5f31`)، وضوابط **Wave 2** (`D-01`–`D-04` + `RetailFlow.Audit.Merchant`) منفذة ومختبرة محلياً على `feature/wp-b-supply-chain` (`1a20b7a6d95e46837a7afdd270742c3213be1dcd`) باستثناء التحقق الحي لـ Redis متعدد الـ Instances؛ ويليها **Wave 3** (`GAP-015` OTLP/SIEM → `GAP-018` → `GAP-004` → `GAP-009` Passkeys/SMTP المُدار → `GAP-011` → `GAP-006`). تبقى حالة الإنتاج **`Not Ready for Production`**.

---

## 4. بوابة أمان React SPA المستقبلية (`GAP-006` — Conditional Gate)

> لا توجد ملفات React SPA في المستودع حالياً. عند بناء الواجهة في `wwwroot/` بنمط Same-Origin (`ADR-007`)، تُلزم القائمة التالية:

- **Authentication & Sessions:** الاعتماد الكامل على `__Host-RetailFlow.Session` (`HttpOnly`) دون تخزين أي توكنات في `localStorage`/`sessionStorage`؛ معالجة `401`/`403` بإعادة توجيه آمنة ومسح حالة العميل عند انتهاء الجلسة أو تبديل المتجر (`Tenant switching`).
- **CSRF:** استهلاك عقد الخادم الحالي (`X-CSRF: 1` + `Sec-Fetch-Site` + `Origin`/`Referer` + `SameSite=Lax` + `credentials: 'same-origin'`) دون اشتراط endpoint جديد لـ `IAntiforgery` synchronizer token في نموذج Same-Origin (`ADR-010` `Proposed` و[Frontend-Session-and-CSRF-Integration.md](./Frontend-Session-and-CSRF-Integration.md))؛ ويظل `IAntiforgery` تحسيناً اختيارياً فقط إذا تغير نموذج النشر إلى Cross-Origin أو أُضيف CORS بمصادقة.
- **XSS & CSP:** منع `dangerouslySetInnerHTML` (أو تعقيم صارم عبر DOMPurify عند الضرورة)، فرض `Content-Security-Policy` لـ HTML (`script-src 'self'` دون `'unsafe-inline'`)، وترميز المخرجات في React.
- **API & Concurrency Hygiene:** استخدام `AbortController`، منع الإرسال المزدوج (`Double submission`)، إرسال `Idempotency-Key` في `Checkout` و`RetryDelivery`، ومزامنة عقود TypeScript مع OpenAPI (`GAP-013`).
- **Verification:** تشغيل اختبارات Playwright E2E على `Product Host` الفعلي (وليس فقط `SessionTransportSpike`).
