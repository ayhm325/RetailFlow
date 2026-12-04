# خطة معالجة الأمن المرتبة حسب المخاطر (Security Remediation Backlog)

**المرجع:** `OWASP ASVS 5.0.0` + `Security-Gap-Register.md`
**الفرع / Commit المرجعي:** `main` @ `69df5f3105bb957f0731b5aac595e38394767931` (بعد دمج PR #33؛ WP-A في PR #34 @ `c495e9d`؛ WP-B محلياً)
**تاريخ التحديث:** 2026-12-04

---

## 1. حزم العمل البرمجية والوثائقية (Work Packages)

| Work Package | الأولوية | الطبقة | النطاق والهدف | الاعتماديات | حالة الاعتماد |
|---|---|---|---|---|---|
| **DOC-SEC-01 & DOC-SEC-02** | **P0** | Tier 3 (Docs-only) | مزامنة وثائق الأمن وبناء مصفوفة `ASVS 5.0.0` (`345` متطلباً) ومواصفات `SEC-CODE-03` و`SEC-SUPPLY-01`. | لا يوجد | **Executed in `SEC-BASELINE-REVIEW-02`** |
| **SEC-CODE-03** | **P0** | Tier 3 | تنفيذ معمارية `D-01` متعددة الطبقات (Edge/WAF + سياسات ASP.NET Core لكل endpoint + عدادات موزعة بـ Redis كتوجه مفضل أو API Gateway مُدار كبديل مقبول + إبقاء Identity/MFA Lockout دون تكرار عدادات SQL + أبعاد `Per-IP`/`Per-Account`/`Per-Store`/`Per-Endpoint` بمفاتيح `HMAC` + `KnownProxies`). المواصفة: [SEC-CODE-03-Rate-Limiting-Architecture-Decision.md](./SEC-CODE-03-Rate-Limiting-Architecture-Decision.md) و[Stage-2-Owner-Decisions.md](./Stage-2-Owner-Decisions.md). | حسم الاستضافة و`KnownProxies` واختيار Redis/Gateway عبر PoC والعتبات الرقمية | **Owner Approved — Architecture Direction (`Deferred — Stage 3`)** |
| **SEC-CODE-02-T** | **P1** | Tier 2/3 | فرض `BoundedRequestBodyStream` لطلبات `Content-Length == null` (`chunked`) في `ProductHostExtensions.cs` + اختبارات `RequestLimitsAndValidationTests` و`SecurityBaselineRemediationTests` + إغلاق **WP-A** (`CustomerOrderEndpoints` chunked/415/trimmed `Reason`, `OrderItemDisposition.Note` + Domain atomicity, `RetryDeliveryRequest.Note` Option A). | لا يوجد | **Partially Verified (Wave 1 Merged; WP-A in PR #34)** *(Merged into `main`; WP-A closure pushed on `feature/wp-a-request-validation` `c495e9d` / PR #34 awaiting full CI.)* |
| **SEC-CODE-05-R** | **P1** | Tier 3 | تنفيذ سياسة `D-02` المعتمدة: حد أدنى `15 Unicode Code Points` (`Rune`)، حد أقصى `>= 64` يُحسم بـ PoC، تطبيع `NFC` (دون `NFKC`) وتوافق `Identity V3`/`v1.`، مقارنة قائمة حظر كاملة (شائعة + سياقية + توجه `HIBP Pwned Passwords`) عبر `ICompromisedPasswordChecker` عند إنشاء/تغيير/إعادة تعيين كلمة المرور فقط (الاختيار النهائي بين Online `k-Anonymity` وOffline Corpus والحد الأقصى النهائي مؤجلان لـ PoC؛ راجع [Stage-2-Owner-Decisions.md](./Stage-2-Owner-Decisions.md) `D-02`). | حسم Online مقابل Offline والحد الأقصى النهائي عبر PoC | **Owner Approved — Security Policy & Architecture Direction (`Deferred — Stage 3`)** |
| **SEC-CODE-06-T** | **P1** | Tier 2 | إضافة اختبارات `Set-Cookie` (`Secure`, `SameSite=Lax`, `HttpOnly`, `Path=/`, غياب `Domain`, طول `<= 4096`, خلو القيمة من PII) وتصلب كوكيز `ExternalScheme` و`TwoFactorRememberMeScheme` صراحةً دون إزالتها (`__Host-`, `SecurePolicy.Always`, `HttpOnly`, `SameSite=Strict`, `Path=/`) مع `CookieSecurityHardeningTests` (`3/3` Release) و`Sec06SessionIntegrityAndConcurrencyTests` + `SqlSessionTicketPayloadProtectionTests` (`29/29` Release). | لا يوجد | **Partially Verified (Wave 1)** *(Merged into `main`; CI Run `47290250469` passed.)* |
| **SEC-CODE-07** | **P0/P1** | Tier 3 | إضافة `Cache-Control: no-store` على استجابات API الحساسة (`V14.3.2`) عبر `WithSensitiveNoStoreCacheControl()` + `UseSensitiveResponseNoStore()` بعد `UseRouting()` مع اختبارات `ResponseCachingSecurityTests` *(يُؤجَّل `Clear-Site-Data` كقرار منفصل مرتبط بـ `V14.3.1` وReact SPA)*. | لا يوجد | **Partially Verified (Wave 1)** *(Merged into `main`; CI Run `47290165193` passed.)* |
| **SEC-SUPPLY-02** | **P1** | Tier 2/3 | ترقية فحص NuGet في `ci.yml` إلى JSON حتمي، تفعيل `Directory.Build.props` + `packages.lock.json` (`--locked-mode`)، تثبيت Actions بـ Full Commit SHA، وإضافة `security-supply-chain.yml` (`Gitleaks`, `CycloneDX SBOM`, `CodeQL C#`, `Dependency Review`). *(المواصفة: [SEC-SUPPLY-01-Supply-Chain-Security-Assessment.md](./SEC-SUPPLY-01-Supply-Chain-Security-Assessment.md))*. | موافقة المالك | **Partially Verified (Wave 1)** *(Merged into `main`; CI Run `47292166454` & Supply Chain Run `47292166527` passed.)* |

---

## 2. بوابات البنية التحتية والتشغيل (Infrastructure & Operational Gates — P0/P1)

1. **`GAP-004` (P0 — Data Protection):** تنفيذ ضوابط `D-07` المعتمدة (`Deferred — Stage 3`): تزويد شهادة X.509 الفعلية المستقلة عن شهادات/مفاتيح SQL، تدويرها، نسخها الاحتياطي المستقل، وإثبات استعادة Key Ring عبر Instances متعددة.
2. **`GAP-009` (P0 — Email Lifecycle, Delivery & MFA/Passkeys):** تنفيذ سياسات Stage 3 المؤجلة: `D-03` (دورة حياة تأكيد البريد)، و`D-05` (MFA لجميع الأدوار وPasskeys لـ `PlatformAdmin` بعد PoC)، و`D-06` (**`Owner Approved — Architecture Direction`**, `Deferred — Stage 3`: مزود معاملاتي مُدار خلف `IRetailFlowEmailSender` و`EmailOutbox` `30d`/`90d` مع أحداث التسليم والارتداد والـ Suppression وSPF/DKIM/DMARC، دون اختيار مزود تجاري بعد لحين PoC ومراجعة PDPL الأردني 24/2023)، ومفتاح `EmailCooldown:FingerprintKeyBase64` (64 بايت).
3. **`GAP-011` (P0 — SQL Server 2022 & Production Infrastructure):** تنفيذ سياسة `D-07` المعتمدة (`Owner Approved — Security Policy & Architecture Direction`, `Deferred — Stage 3`): فصل هويات `Runtime`/`Migration`/`Backup`/`DBA` بأقل صلاحية، عزل الشبكة وفرض TLS (`TrustServerCertificate=False` وتقييم Strict Encryption/TDS 8.0)، `TDE` وحماية النسخ الاحتياطية، `SQL Server Audit`، تقييم `CIS SQL Server 2022 Benchmark`، و**Restore Drill فعلي معزول** *(الاستضافة والطبعة وآلية المصادقة و`RPO`/`RTO` بعد BIA مؤجلة؛ ومدد الاحتفاظ خاضعة لـ `D-08`)*.
4. **`GAP-015` (P1 — Privacy, Logging & Monitoring):** تنفيذ حوكمة `D-08` المعتمدة (`Owner Approved — Privacy Policy & Governance Direction`, `Deferred — Stage 3`): Data Inventory، سجل المعالجين، سير عمل حقوق أصحاب البيانات (`15` يوم عمل / `10` أيام للشكاوى)، جدول الاحتفاظ ومحو النسخ الاحتياطية (مع حفظ `EmailOutbox` `30d`/`90d`)، تنقيح السجلات و`HMAC` (`pseudonymization`)، OpenTelemetry/SIEM، توسيع `Audit:`، وتقييم `DPO`/`DPIA`/النقل عبر الحدود والخرق (`24h`/`72h`) بعد المراجعة القانونية المؤهلة.
5. **`GAP-018` (P1 — Performance & Concurrency):** اختبارات الحمل (`k6`/`NBomber`) لقياس `P95`, `P99`, Throughput, Deadlocks.

---

## 3. قرارات مالك المشروع المطلوبة (`Stage-2-Owner-Decisions.md`)

تم توثيق وتفصيل جميع قرارات المالك (`D-01` إلى `D-08`) وتوصياتها الافتراضية وبدائلها المرفوضة في السجل المرجعي الموحد: [Stage-2-Owner-Decisions.md](./Stage-2-Owner-Decisions.md).
- **المعتمد مسبقاً:** `OWASP ASVS 5.0.0 — Level 2` ([SECURITY-ASSURANCE-PROGRAM.md](./SECURITY-ASSURANCE-PROGRAM.md))، وجميع قرارات المالك الثمانية (`D-01` و`D-06`: `Owner Approved — Architecture Direction`؛ `D-02`–`D-05` و`D-07`: `Owner Approved — Security Policy & Architecture Direction`؛ `D-08`: `Owner Approved — Privacy Policy & Governance Direction`) — جميعها بتحفظ **`Deferred — Stage 3`** دون شهادة امتثال قانوني أو اختيار نهائي للمزودين/الاستضافة/مدد الاحتفاظ الفردية.
- **حالة Stage 2 & Stage 3:** **Stage 2 — Formally Closed (`2026-12-04`, Product Owner Authorized)**؛ حزمة **Wave 1** (`SEC-CODE-07`, `SEC-CODE-06-T`, `SEC-CODE-02-T`, `SEC-SUPPLY-02`) مدمجة في `main` (`69df5f31`)، وحزمة **WP-A** مرفوعة في PR #34، وحزمة **WP-B** منفذة محلياً على `feature/wp-b-supply-chain`؛ ويليها **Wave 2** (`SEC-CODE-03` → `SEC-CODE-05-R` → `SEC-CODE-01`) ثم **Wave 3** (`GAP-015` → `GAP-018` → `GAP-004` → `GAP-009` → `GAP-011` → `GAP-006`). تبقى حالة الإنتاج **`Not Ready for Production`**.

---

## 4. بوابة أمان React SPA المستقبلية (`GAP-006` — Conditional Gate)

> لا توجد ملفات React SPA في المستودع حالياً. عند بناء الواجهة في `wwwroot/` بنمط Same-Origin (`ADR-007`)، تُلزم القائمة التالية:

- **Authentication & Sessions:** الاعتماد الكامل على `__Host-RetailFlow.Session` (`HttpOnly`) دون تخزين أي توكنات في `localStorage`/`sessionStorage`؛ معالجة `401`/`403` بإعادة توجيه آمنة ومسح حالة العميل عند انتهاء الجلسة أو تبديل المتجر (`Tenant switching`).
- **CSRF:** إضافة `IAntiforgery` synchronizer token من الخادم مع `X-CSRF: 1` و`SameSite=Lax`.
- **XSS & CSP:** منع `dangerouslySetInnerHTML` (أو تعقيم صارم عبر DOMPurify عند الضرورة)، فرض `Content-Security-Policy` لـ HTML (`script-src 'self'` دون `'unsafe-inline'`)، وترميز المخرجات في React.
- **API & Concurrency Hygiene:** استخدام `AbortController`، منع الإرسال المزدوج (`Double submission`)، إرسال `Idempotency-Key` في `Checkout` و`RetryDelivery`، ومزامنة عقود TypeScript مع OpenAPI (`GAP-013`).
- **Verification:** تشغيل اختبارات Playwright E2E على `Product Host` الفعلي (وليس فقط `SessionTransportSpike`).
