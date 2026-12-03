# خطة معالجة الأمن المرتبة حسب المخاطر (Security Remediation Backlog)

**المرجع:** `OWASP ASVS 5.0.0` + `Security-Gap-Register.md`  
**تاريخ التحديث:** 2026-12-03

---

## 1. مسار التنفيذ البرمجي (Code Remediations — جاهز للتنفيذ فور اعتماد الـ Baseline)

| الترتيب | المعرف | الأولوية | الاعتماديات | النطاق البرمجي الدقيق | التحقق المطلوب (RED/GREEN) |
|---|---|---|---|---|---|
| **1** | **SEC-CODE-01** | **P1** | لا يوجد | معالجة أخطاء التسجيل وإنشاء المتجر في `AuthService` و`PlatformStoreService` و`RetailFlowExceptionHandler` لإرجاع `400`/`409` `ProblemDetails` بدلاً من `500`. | اختبار تكامل يثبت `400` لكلمة مرور ضعيفة و`409` لبريد مكرر دون تسريب تفاصيل داخلية. |
| **2** | **SEC-CODE-02** | **P1** | لا يوجد | ضبط `MaxRequestBodySize` في `ProductHostExtensions` وإضافة حدود أطوال موحدة لحقول النصوص في `MerchantEndpoints` و`CustomerOrderEndpoints` و`AuthEndpoints`. | اختبار تكامل يثبت رفض الحمولة الضخمة (`413`) والنصوص المتجاوزة للحد (`400`). |
| **3** | **SEC-CODE-04** | **P1** | لا يوجد | توحيد سياسة Fail-Closed في `DataProtectionSetup` و`PlatformSecurityOptionsValidator` لتشمل `!environment.IsDevelopment()` (بما فيها `Staging`). | اختبار وحدة/تكامل لبيئة `Staging` يثبت رفض التشغيل دون شهادة أو مع تعطيل MFA. |
| **4** | **SEC-CODE-03** | **P0** | قرار سياسة حدود المعدل | استكمال بقية بنود `SEC-01` (تحديد معدل محاولات الدخول/MFA/إعادة تعيين كلمة المرور لكل حساب عبر SQL أو موزع إذا تعددت الـ Instances) وتوثيق `ForwardedHeaders` / `KnownProxies`. | اختبار تكامل يثبت `429` عند تجاوز الحد على مستوى الحساب عبر IPs متعددة. |
| **5** | **SEC-CODE-05** | **P1** | لا يوجد | توسيع قائمة حظر كلمات المرور الشائعة/المخترقة (`SEC-04`) في `RetailFlowPasswordValidator`. | اختبار `PasswordPolicyHardeningTests` على كلمات مخترقة إضافية. |
| **6** | **SEC-SUPPLY-01** | **P1** | لا يوجد | إضافة فحص الثغرات (`dotnet list package --vulnerable --include-transitive`) وفحص الأسرار وتوليد SBOM في `.github/workflows/ci.yml`. | نجاح تشغيل CI workflow مع خطوات الفحص. |
| **7** | **DOC-SYNC-01** | **P2** | لا يوجد | تصحيح تعليق `AUTH-ADR-01` في `SqlSessionTicketStore.cs:19` إلى `ADR-004` و`ADR-006` وإضافة `Audit:` لتعديلات التاجر (`GAP-015`). | مراجعة كود + اختبار سجل تدقيق التاجر. |

---

## 2. بوابات البنية التحتية والتشغيل (Operational & Infra Gates — تتطلب بيئة إنتاجية / مالك العمليات)

1. **`GAP-004` (P0):** تزويد شهادة X.509 الفعلية لـ `DataProtection` في الإنتاج ونسخها الاحتياطي وإثبات إجراء تدويرها (`PreviousCertificates`).
2. **`GAP-009` / `WP-SEC01-C` (P0):** تزويد `EmailCooldown:FingerprintKeyBase64` (64 بايت) وإعدادات SMTP الإنتاجية (`EnableSsl=true`, `PublicBaseUrl` HTTPS)، وإتمام تسجيل MFA لحساب `PlatformAdmin`.
3. **`GAP-011` (P0):** إعداد ملفات النشر الآمنة، فصل صلاحيات DB Principal للتطبيق (`Least Privilege` دون `sysadmin`) عن حساب Migration، تفعيل TLS دون `TrustServerCertificate=True`، تفعيل TDE وSQL Server Audit، وتنفيذ Restore Drill موثق (`RPO`/`RTO`).
4. **`GAP-015` & `GAP-018` (P1):** تفعيل OpenTelemetry / SIEM والتنبيهات الأمنية، وتشغيل اختبارات الحمل (`k6`/`NBomber`).

---

## 3. قرارات مالك المشروع والواجهة المستقبلية (Owner Decisions & Future SPA)

1. **تحديد مستوى `ASVS 5.0.0` المستهدف (`L1` أم `L2`)** واعتماد هذا الـ Baseline رسمياً.
2. **حسم `RequireConfirmedEmail`** (هل يلزم تأكيد البريد قبل تسجيل الدخول أو الشراء؟).
3. **تقييم `Passkeys / WebAuthn`** لـ `PlatformAdmin` وفق `NIST SP 800-63B-4` (مقاومة التصيد).
4. **عند بناء React SPA (`GAP-006`):** إضافة `IAntiforgery` synchronizer token، وCSP صريحة لـ `wwwroot/index.html`، واختبارات Playwright على `Product Host`.
