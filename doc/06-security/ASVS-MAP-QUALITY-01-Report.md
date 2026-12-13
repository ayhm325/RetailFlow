# تقرير التدقيق والتصحيح المنهجي لمصفوفة ASVS 5.0.0 (`ASVS-MAP-QUALITY-01`)

> **Snapshot reconciliation 2026-12-09:** هذه الوثيقة تصف baseline/checkout أقدم لم يكن يحتوي React/TypeScript. الأرشيف الحالي يحتوي `web/`؛ لذلك لا تستخدم جمل "no frontend" كحقيقة حالية. يلزم إعادة تنفيذ التقييم/الـ mapping على `web/` قبل اعتماد ASVS أو Frontend security posture.


> **مصالحة مصدر 2026-12-09:** هذه الوثيقة تتضمن لقطة أقدم من `RetailFlow-Audit.zip`، وليست دليلاً على حالة الأرشيف الحالي. المصدر الحالي يضم React/TypeScript في `web/`، ويحمل تحديثات Health وIf-Match وSupply Chain في [Security-Implementation-Update-2026-12-09.md](./Security-Implementation-Update-2026-12-09.md). لا تُعد أرقام ASVS أو حالات CI القديمة إعادة تحقق حالية؛ لا يوجد `.git` داخل ZIP ولا تم تشغيل الاختبارات في بيئة هذه المراجعة.

> [!NOTE] Implementation & Verification Status (2026-12-04)
> This historical Stage 1 audit report is preserved as recorded on `2026-12-03` (`966908f0133dde39c9286ebafa858e4a9145420e`).
> Subsequent implementation on `feature/wp-b-supply-chain` (HEAD `1a20b7a6d95e46837a7afdd270742c3213be1dcd`) has added `RedisAccountRateLimiter` (`StackExchange.Redis` 3.5.0, fail-closed `503` in Production; live Redis server not tested locally), `15..128` `Rune` + NFC + HIBP k-Anonymity fail-closed password checks, `RequireConfirmedEmail = true` with non-enumerating `/auth/register` (`200 OK`), and `RetailFlow.Audit.Merchant` structured logging. TOTP remains enforced for `PlatformAdmin` (Passkeys deferred), and `EmailOutbox` + `SmtpEmailSender` are preserved. See [Security-Sign-Off.md](./Security-Sign-Off.md) and [ASVS-5.0-Security-Requirements-Matrix.md](./ASVS-5.0-Security-Requirements-Matrix.md) for current status.

> [!NOTE]
> **Historical report.** This Stage-1 mapping review was performed before the current-main frontend baseline. For the 2026-12-09 assessment and remediation plan, use [Security-Assessment-and-Remediation-Plan.md](./Security-Assessment-and-Remediation-Plan.md). Recalculate all applicability/evidence against current main before reusing the mapping statistics.

**البرنامج:** RetailFlow Security Assurance Program — Stage 1  
**المعرف:** `ASVS-MAP-QUALITY-01`  
**الفرع / Commit المرجعي:** `feature/security-asvs5-baseline` @ `966908f0133dde39c9286ebafa858e4a9145420e`  
**تاريخ التدقيق:** `2026-12-03`  
**الحالة:** **Partially Complete (Pending Independent Review by Separate Reviewer)**

---

## 1. الملخص التنفيذي (Executive Summary)
تم تنفيذ تدقيق شامل على مستوى كل متطلب رسمي من متطلبات **OWASP ASVS `5.0.0`** (`345` متطلباً عبر `V1–V17`) مقابل الكود الفعلي في `src/` وملفات `.csproj` و`tests/` وCI. تم استبدال المصدر السابق المأخوذ من `latest` بالمصدر المستقر الرسمي **`v5.0.0_release`**، وإزالة جميع التعيينات المتضخمة (`Not Applicable` و`Conditional` التي كانت محسوبة كـ `Verified`)، وتصحيح التعيينات الخاطئة في `V1` و`V5` و`V15` و`V16`.

## 2. الفرع والـ Commit وسلامة المصدر الرسمي
- **Branch:** `feature/security-asvs5-baseline`
- **HEAD:** `966908f0133dde39c9286ebafa858e4a9145420e` (Stage 0 commit)
- **Official Stable Release Tag:** `v5.0.0_release` (Published `2025-05-30T09:35:31Z`)
- **Asset:** `OWASP_Application_Security_Verification_Standard_5.0.0_en.csv` (Asset ID: `259362914`, Size: `105,446` bytes, UTF-8)
- **SHA-256 المتحقق منه محلياً:** `6124dba176dc563f66363a11ae0c47f9b86b8a4a84c66a793670bd196ed86cd5` (يطابق القيمة المرجعية المسجلة؛ وكان التباين السابق `f6668739...` ناتجاً عن سحب أصل `latest` غير المستقر).

## 3. منهجية التدقيق والنطاق والاستثناءات
- **المنهجية:** فحص `.csproj` و`src/` بحثاً عن العمليات الحساسة (`Process.Start`, `HttpClient`, `Ldap`, `XPath`, `XmlDocument`, `Xslt`, `IFormFile`, `SmtpClient`, `WebRTC`, `UseForwardedHeaders`, `JsonSerializer`)، وفحص تدفق `ProductImage.cs`، وفصل `Applicability` عن `Verification` وفق [SECURITY-ASSURANCE-PROGRAM.md](./SECURITY-ASSURANCE-PROGRAM.md).
- **الاستثناءات:** `experiments/IdentitySpike/` و`experiments/SessionTransportSpike/` مستبعدة من إثباتات Product Host؛ ولا توجد ملفات React SPA في المستودع.

## 4. نتائج اكتمال المصفوفة وتوزيع الانطباق والتحقق (Recalculated Statistics)
- **المخزون الرسمي (`v5.0.0_release`):** `345` متطلباً (`L1: 70`, `L2: 183`, `L3: 92`؛ التراكمي `L1+L2 = 253`).
- **توزيع الانطباق (All 345):** `Applicable: 243` | `Conditional: 68` | `Not Applicable: 34` | `Undetermined: 0`.
- **توزيع التحقق (All 345):** `Verified: 59` | `Partially Verified: 180` | `Not Implemented: 4` | `Not Started: 102` *(جميع الـ 68 Conditional + 34 Not Applicable)*.
- **جاهزية الهدف المعتمد (`Applicable` L1 + L2 فقط = `175` متطلباً):**
  - `Verified`: **`58`**
  - `Partially Verified`: **`113`**
  - `Not Implemented`: **`4`** (`ASVS-5.0.0-V6.5/V6.6` Phishing-resistant Passkeys, `V16.2.2`, `V16.4.2`, `V16.4.3`)
- **توزيع المستوى الثالث (`L3 = 92`):** `L3 — Proposed for Selection: 23` | `L3 — Outside Approved L2 Target: 69`.

## 5. جدول التصحيحات الجوهرية (Key Corrections Table)

| Requirement | Previous Mapping | Corrected Assessment | Evidence | Required Action |
|---|---|---|---|---|
| `V9.*` (7), `V17.*` (12), `V10.*` (36) | مصنفة `Verified` رغم أنها `N/A` أو `Conditional` | **`Not Started`** (`Not Applicable` أو `Conditional`) | `SECURITY-ASSURANCE-PROGRAM.md` §4.3: لا يُحسب `N/A` أو `Conditional` كـ `Verified` | الحفاظ على فصل الانطباق عن التحقق |
| `V1.2.5`–`V1.2.8`, `V1.2.10`, `V1.3.4`, `V1.3.5`, `V1.3.7`–`V1.3.9`, `V1.4.1`, `V1.4.3`, `V1.5.1` | مجمعة خطأً تحت `HTML/DOM encoding pending React SPA` (`Partially Verified`) | **`Not Applicable` + `Not Started`** | مسح `src/` و`.csproj`: صفر `Process.Start`, `Ldap`, `XPath`, `LaTeX`, `Csv`, `Template`, `JNDI`, `Memcached`, `unsafe`؛ `XmlDocument` داخلي فقط (`DataProtectionSetup.cs:156`) | إبقاء المراقبة عند إضافة تبعيات جديدة |
| `V1.3.6` (SSRF) & `V15.3.2` | مصنفة `Partially Verified` تحت `SPA` | **`Not Applicable` + `Not Started`** *(مشروط عند إضافة `HttpClient`)* | مسح `src/`: صفر `HttpClient`؛ `ProductImage.cs` يخزن URL نصي فقط ولا يجلبه الخادم | تفعيل فحص SSRF إذا أُضيف جلب URLs |
| `V5.*` (13) | مصنفة `Partially Verified` عبر حد `1 MiB` | **`Conditional` + `Not Started`** | لا يوجد `IFormFile`/multipart؛ `ProductImage.Create` يقبل `http`/`https` URL فقط | تقييد `ProductImage` إلى `https://` لاحقاً؛ وتطبيق `V5` عند إضافة رفع ملفات |
| `V15.3.4` (`ForwardedHeaders`) | مجمعة تحت `ProductHostIntegrationTests` | **`Applicable` + `Partially Verified`** (Evidence: Missing) | `ProductHostExtensions.cs:222` يستدعي `UseForwardedHeaders()` دون ضبط `KnownProxies`/`KnownNetworks` | ضبط واختبار `KnownProxies` في `SEC-CODE-03` / `GAP-011` |
| `V15.3.6` (JS Prototype Pollution) | مجمعة خطأً تحت `CartConcurrencyTests` | **`Conditional` + `Not Started`** | لا توجد ملفات JS/TS في المستودع | مراجعتها عند بناء React SPA (`GAP-006`) |
| `V16.2.2`, `V16.4.2`, `V16.4.3` | مصنفة `Partially Verified` | **`Applicable` + `Not Implemented`** | لا يوجد تحقق NTP/تزامن ساعات، ولا حماية السجلات من التعديل، ولا تصدير SIEM/OTLP | التنفيذ في `GAP-015` |
| `V1.3.11` (SMTP Injection) | مجمعة بشكل عام | **`Applicable` + `Partially Verified`** | `EmailDelivery.cs` يستخدم `MailMessage` (`IsBodyHtml=false`) لكن بلا اختبار سلبي لحقن ترويسات CRLF | إضافة اختبار CRLF وتقييم `MailKit` (`GAP-009`) |

## 6. الفجوات عالية المخاطر والقرارات المعمارية المطلوبة (Stage 2)
- **فجوات عالية المخاطر:** `SEC-CODE-03` (Rate limiting + `KnownProxies`)، `GAP-004` (شهادة Data Protection)، `GAP-009` (SMTP + MFA الإنتاجي + Passkeys/Phishing-resistance)، `GAP-011` (SQL Least Privilege, TLS, TDE, Restore Drill)، و`V16.2.2/V16.4.2/V16.4.3` (`GAP-015`).
- **متطلبات `Undetermined`:** `0` متطلب في المراجعة الحالية.
- **حالة المراجعة المستقلة:** **Pending Independent Review by Separate Reviewer** (تمت المراجعة الذاتية الدقيقة في هذه المهمة، ولكن وفق `SECURITY-ASSURANCE-PROGRAM.md` §3 لا تُعد هذه المهمة بديلاً عن مراجع مستقل منفصل).

## 7. قائمة تحقق معايير الخروج لـ Stage 1
- [x] مراجعة وثيقة حوكمة `Stage 0` والحفاظ على حالة المستودع.
- [x] التحقق من سلامة المصدر المستقر الرسمي `v5.0.0_release` (`6124dba1...`).
- [x] تدقيق جميع الـ `345` متطلباً وفصل `Applicability` عن `Verification`.
- [x] تصحيح التعيينات الخاطئة في `V1`, `V5`, `V9`, `V10`, `V15`, `V16`, `V17` وإزالة `Verified` غير المدعومة.
- [x] إعادة حساب الإحصائيات بدقة (`Applicable L1+L2 = 175`: `58 Verified`, `113 Partially Verified`, `4 Not Implemented`).
- [ ] **Independent Review by Separate Reviewer** (بانتظار مراجع مستقل).
