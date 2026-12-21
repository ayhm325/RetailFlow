**Document ID:** SEC-BASELINE-2026-12  
**Version:** 1.3 (Execution update 2026-12-18 — Redis TLS/ACL, SIEM pipeline, supply-chain and browser CI gates)  
**Assessment date:** 2026-12-09 (reconciled 2026-12-18 on `security/production-security-hardening-2026-12`)  
**Repository baseline:** inspected `main` @ `b219b3da5294e64010a5dc8ea5e889f9aecef8aa`; current implementation branch `security/production-security-hardening-2026-12`  
**Runtime:** .NET 10 / ASP.NET Core 10 / EF Core 10 / SQL Server 2022 / React + TypeScript  
**Approved security objective:** OWASP ASVS 5.0.0 Level 2، مع ضوابط Level 3 مختارة ومبررة بنموذج التهديد.  
**Status:** Engineering assessment and remediation plan — not a penetration-test certificate, legal opinion, or ASVS compliance declaration.

> **قاعدة الاستخدام:** هذا هو سجل التخطيط الأمني المرجعي للحالة التي تمت مراجعتها على main في التاريخ أعلاه. لا يعني أن كل نتيجة ثغرة مستغلة. كل بند يحدد نوع الدليل: نقص في الكود، أو نقص تحقق، أو اعتماد تشغيلي، أو تحسين. لا يُغلق أي بند لمجرد إضافة كود؛ الإغلاق يحتاج اختبارًا مناسبًا ودليلًا على البيئة التي ينطبق عليها الضابط.

## Repository pointer reconciliation — 2026-12-22

The repository's current `main` pointer is `ce338fb0049fae4b23415cc2e7b98248319735b8`. This is **not** a new security assessment of that commit. The assessment findings and execution records below retain their original inspected SHAs, dates, workflow run IDs, and evidence scopes. Do not relabel an earlier CI run or ASVS count as verification of this newer baseline. Revalidate each open/closed finding against current source and required CI/live-environment evidence before using this plan as a release approval.

**Readiness remains:** `Not Ready for Production Security Sign-off`; no ASVS Level 2 attestation or penetration-test certificate is claimed.

## Current execution addendum — 2026-12-20 (SEC-BACKUP-01)

The bounded `SEC-BACKUP-01` code remediation is recorded in [SEC-BACKUP-01-Implementation-Record-2026-12-20.md](./SEC-BACKUP-01-Implementation-Record-2026-12-20.md). On the synchronized feature-branch code tree `7e924efedd7be00bf3ea6565fc6ee64828a99abf`, RetailFlow CI #815 completed successfully. The backup-specific gate passed **30/30 assertions**; the full run also passed Product Host Build/Unit/Spike, all three SQL integration shards (**742 total**), Redis Integration, Frontend Quality Gates, all three Playwright/Axe-Core shards (**131 total**), Windows PowerShell 5.1 publish compatibility, and publish-artifact HTTP verification.

The implementation removes shell execution of Manifest/state data, constrains Manifest-controlled paths, serializes retention with backup/off-site operations, makes new FULL/DIFF backups fail closed on invalid metadata, emits a Manifest-validation metric, and passes the `sqlcmd` password using `SQLCMDPASSWORD`.

This is **not** a full security reassessment and does not supersede historical ASVS counts. Production Backup encryption certificate provisioning, SQL Server TLS/CA trust, off-site immutability and restore evidence, RPO/RTO, the shared-volume writer trust boundary, the LOG retention configuration mismatch, and independent security assurance remain open.

**Current decision remains `Not Ready for Production Security Sign-off`.**

## Current execution addendum — 2026-12-18

The active implementation work is recorded in [Security-Hardening-Execution-2026-12-18.md](./Security-Hardening-Execution-2026-12-18.md). This addendum supersedes prior stale workflow/Redis/OTLP findings where explicitly stated; it does not supersede historical ASVS counts or claim a new ASVS audit.

- Redis TLS, named ACL identity and password are now required by non-Development startup validation; Production Compose requires an external managed Redis endpoint.
- OTLP log export is configured for the security audit category only; actual SIEM delivery remains unverified.
- A new active supply-chain workflow identity replaced the disabled workflow identity. Run `50159343200` succeeded for Gitleaks, .NET/Web SBOM and npm audit on `25a4a1f`; latest-head verification remains pending.
- Browser E2E is now a required CI job and is provisioned with an ephemeral TLS + ACL Redis service while the Product Host remains in Production mode.
- `SEC-007` and `SEC-009` were reconciled as existing code/test controls, not open code gaps.
- Branch protection settings, CodeQL Default Setup language selection, real SIEM delivery, managed Redis provisioning, production certificates, SQL and restore drills, independent ASVS review, and legal review remain open.

**Current decision remains `Not Ready for Production`.**

## 1. الملخص التنفيذي

المراجعة تؤكد أن RetailFlow يحتوي على ضوابط أمنية فعلية ومتقدمة في عدة حدود مهمة: ASP.NET Core Identity، Cookies محمية من نوع __Host-، Server-side Session Tickets في SQL Server، Security Stamp validation، فصل نطاق هوية المتجر، Tenant-scoped queries وEndpoint Filters، MFA لـ PlatformAdmin، Password screening، CSRF guard للطلبات المصادق عليها، CSP nonce، وSupply Chain Workflows.

لكن **وجود الضوابط في الكود لا يثبت جاهزية Production**. أكبر النواقص المتبقية تتعلق بإثبات وتجهيز بيئة التشغيل، وتوسيع الاختبارات لتشمل واجهة React الفعلية، وقياس مقاومة إساءة الاستخدام على عدة Instances، وإكمال المراقبة والاستجابة للحوادث.

### 1.1 الحالة التي أمكن التحقق منها

- main عند SHA 7c6ebd4... هو خط الأساس لهذا المستند.
- CI Run 48019331755 اكتمل بنجاح: بناء .NET، SQL Server integration tests، NuGet vulnerability scan، اختبارات Product Host، واختبارات web الأساسية (npm ci, typecheck, lint, Vitest, build).
- Job Frontend Browser E2E & Axe-Core (Playwright) كان **Skipped** في ذلك التشغيل؛ والـ workflow يشترط vars.PLAYWRIGHT_E2E_ENABLED == 'true'. لذلك نجاح CI لا يثبت أن المتصفح اختبر تكامل Cookies وCSRF وCSP والـ tenant switching على Product Host في ذلك الـ run.
- .github/workflows/security-supply-chain.yml يتضمن Gitleaks وCycloneDX SBOM وCodeQL وDependency Review. الكود الحالي يضبط CodeQL على csharp فقط، وSBOM action على path: src؛ لذلك لا يغطي تحليل CodeQL الـ TypeScript ولا يثبت أن SBOM الحالي يضم web/npm dependencies. كما لم نثبت تشغيل Supply Chain workflow على SHA الحالي ضمن الأدلة التي راجعناها.
- لم نتحقق من GitHub Repository Settings (Branch Protection، Required Checks، Secret Scanning/Push Protection)؛ هذه ليست قابلة للاستنتاج من ملفات Workflow وحدها.
- سجلات أمنية حالية في doc/06-security/ تحمل Baseline قديمًا (feature/wp-b-supply-chain / SHA 1a20b7...) وبعضها ما زال يصف React SPA على أنها مستقبلية. لا تستخدم تلك الملفات كدليل على main قبل تحديثها.

روابط الأدلة:
- [Commit baseline](https://github.com/ayhm325/RetailFlow/commit/7c6ebd4ed24c3358083140a1adc85f615a93e960)
- [CI Run 48019331755](https://github.com/ayhm325/RetailFlow/actions/runs/48019331755)
- [CI workflow](../../.github/workflows/ci.yml)
- [Supply-chain workflow](../../.github/workflows/security-supply-chain.yml)

### 1.2 ما لا تدعيه هذه المراجعة

لم يثبت هذا العمل وجود SQL Injection أو Authentication Bypass أو BOLA/IDOR قابل للاستغلال في النسخة الحالية. ولم ينفِ وجودها في كل Endpoint. لم يتم تشغيل DAST أو اختبار اختراق خارجي أو تدقيق إعدادات الاستضافة الحية أو مراجعة أسرار الإنتاج. هذه البنود تبقى خارج ما يمكن إثباته من قراءة المستودع ونتيجة CI وحدهما.

## 2. قواعد التصنيف والأولوية

### 2.1 نوع النتيجة

| الرمز | المعنى | متى نستخدمه |
|---|---|---|
| Code Gap | متطلب منطبق لا يظهر له ضابط كافٍ في الكود الحالي | مثال: تحليل TypeScript غير موجود في CodeQL workflow |
| Verification Gap | الضابط موجود لكن لا يوجد الاختبار أو الدليل الكافي لإثباته | مثال: Redis Lua implementation موجود لكن الاختبار متعدد Instances غير مثبت |
| Operational Blocker | يحتاج إعدادًا أو تشغيلًا أو دليلًا خارج Git | مثال: شهادة Data Protection الفعلية وRestore Drill |
| Design Improvement | تحسين موصى به لتقليل المخاطر أو تحسين القدرة على الكشف | مثال: WebAuthn/Passkeys أو API versioning |
| Documentation Drift | المستند لا يعكس الكود/الفرع الحالي | مثال: وثيقة تقول إن React SPA غير موجودة رغم وجود web/ |

### 2.2 الأولوية

- P0 — Production Gate: لا نوصي بإطلاق تجاري ببيانات حقيقية قبل إغلاقه أو قبول الخطر رسميًا.
- P1 — High: ضابط مهم ضد اختراق الحسابات أو تجاوز العزل أو إساءة الاستخدام؛ يعالج قبل الإطلاق العام أو خلال بوابة إطلاق محددة.
- P2 — Medium: يعزز المراقبة، القابلية للاستعادة، إدارة التبعيات، أو تقليل المخاطر.
- P3 — Improvement: تحسين طويل المدى لا يدل وحده على ثغرة حالية.

شدة الأثر ليست حكمًا بأن الاستغلال حدث. تقدير المخاطر الأولي يتغير بعد اختبار قابلية الاستغلال، وحدود التعرض، والضوابط التعويضية.

## 3. الضوابط الموجودة التي يجب الحفاظ عليها

هذه ليست قائمة لإعادة تنفيذها؛ هي أساس قائم يجب أن نحافظ عليه ونوسع اختباره:

| المجال | الدليل الحالي | القرار |
|---|---|---|
| Cookie Auth | __Host-RetailFlow.Session, Secure, HttpOnly, SameSite=Lax, Path=/, مع ITicketStore | الحفاظ على إعدادات Cookie وعدم نقل Session secrets إلى Browser Storage |
| Session lifecycle | SqlSessionTicketStore, IDataProtector, idle/absolute expiry, Security Stamp, scope/role/MFA validation | توسيع اختبارات race/revocation بدل استبدال التصميم |
| Tenant isolation | RetailFlowIdentityScopeMiddleware, TenantClaimMatchEndpointFilter, ScopedUserStore, tenant-scoped services | كل Endpoint جديد يجب أن يرث نفس ضوابط الـ scope ويضيف ownership check للمورد |
| Platform MFA | RequireAdminMfa مفروض خارج Development؛ amr=mfa منفصل عن mfa_enrolled | الحفاظ على الفصل، والتوسع في مقاومة التصيد وإدارة الاسترداد |
| Password controls | 15–128 Unicode code points، NFC، HIBP k-anonymity، lockout وlegacy rehash | الحفاظ على policy وعدم إضافة composition rules عشوائية |
| CSRF | X-CSRF: 1 + Sec-Fetch-Site + Origin/Referer للطلبات المصادق عليها؛ React API client يرفق header للـ unsafe methods | لا نضيف IAntiforgery تلقائيًا دون تغير threat model؛ نثبت جميع الحالات في Browser/API tests |
| HTTP/CSP | HSTS خارج Development، HTTPS redirection، security headers، per-response CSP nonce | إضافة Browser regression checks مع عدم إدخال unsafe-inline |
| Supply chain | Gitleaks، CycloneDX action، CodeQL C#، Dependency Review، SHA-pinned Actions، NuGet vulnerability scan | توسيع النطاق إلى web/ والتحقق من enforcement على GitHub |
| Request sizing | سقف 1 MiB وBoundedRequestBodyStream لطلبات بلا Content-Length | المحافظة على chunked-body وstreaming tests |

المراجع المعيارية: ASVS 5.0.0، OWASP API Security Top 10 2023، Microsoft ASP.NET Core 10 Security Guidance.

## 4. سجل النتائج المفتوحة

### R-01 — Data Protection certificate provisioning and recovery

- **الأولوية:** P0
- **النوع:** Operational Blocker
- **المواقع:** src/RetailFlow.Api/Hosting/DataProtectionSetup.cs، DataProtection:CertificatePath، DataProtection:PreviousCertificates، DataProtectionKeys
- **الموجود:** الكود يفرض شهادة X.509 في Production عبر ValidateOnStart()، ويخزن Key Ring في SQL Server، ويدعم الشهادات السابقة والتدوير.
- **الناقص:** لا يوجد دليل مستودع على إصدار شهادة الإنتاج الفعلية، وحماية المفتاح الخاص، وتخزين نسخة احتياطية مستقلة، وتجربة استعادة Key Ring بعد فقدان Instance أو قاعدة بيانات.
- **سيناريو الخطر:** فقدان الشهادة الخاصة أو مفاتيح Data Protection قد يجعل التطبيق غير قادر على فك حماية Tickets/بيانات محمية سابقة، وقد يؤدي إلى فقدان جلسات المستخدمين أو تعذر فك بيانات MFA المحمية. نسخ SQL وحده قد لا يكفي إذا لم تُستعد الشهادة المطابقة.
- **خطة الإصلاح:**
  1. اختيار KMS/Secret Manager أو مخزن شهادات مُدار، وإصدار شهادة مخصصة لـ Data Protection بعيدًا عن مفاتيح SQL/TLS.
  2. منح هوية تشغيل التطبيق صلاحية قراءة المفتاح الخاص فقط؛ منع حسابات Runtime العادية من تصديره أو تغييره.
  3. حفظ نسخة Recovery مشفرة ومقيدة الوصول، مع سجل مالك/صلاحية/تاريخ انتهاء.
  4. توثيق Rotation: نشر الشهادة الجديدة أولًا، إبقاء الشهادات القديمة ضمن PreviousCertificates ما دامت هناك مفاتيح قديمة تحتاج لفك الحماية، ثم إزالة القديمة بعد إثبات انتهاء الحاجة.
  5. تنفيذ Restore Drill معزول: استعادة قاعدة DataProtectionKeys والشهادة إلى بيئة نظيفة، وتشغيل تطبيق جديد، والتحقق من فك بيانات اختبار محمية قبل/بعد التدوير.
- **لماذا هذا الاختيار؟** يتوافق مع Microsoft Data Protection key management: Key Ring يحتاج حماية صلاحيات ومفتاح تشفير؛ المفاتيح القديمة قد تظل مطلوبة لفك بيانات موجودة بعد انتهاء صلاحيتها.
- **الفائدة:** منع فقدان القدرة على فك بيانات الجلسات والرموز المحمية، وتقليل أثر تعطل منطقة/خادم أو تدوير شهادة.
- **اختبارات الإغلاق:** DataProtectionHardeningTests + اختبار نشر fail-closed + Restore Drill موثق + Rotation Drill على نسخة غير إنتاجية.
- **شرط الإغلاق:** تقرير استعادة، Certificate thumbprints (دون أسرار)، صلاحيات KMS، وتوقيع مسؤول التشغيل.

### R-02 — SQL Server production security and disaster recovery

- **الأولوية:** P0
- **النوع:** Operational Blocker
- **المواقع:** ConnectionStringResolver.cs، RetailFlowDbContext، EF migrations، deployment configuration
- **الموجود:** Production يتطلب Connection String صريحًا. قيمة TrustServerCertificate=True الظاهرة في ConnectionStringResolver تخص Development fallback؛ لا نعتبرها إعداد Production.
- **الناقص:** لم نرَ أدلة تشغيلية تثبت فصل هويات Runtime/Migration/Backup/DBA، أو TLS certificate validation في Production، أو TDE/backup encryption، أو SQL Audit، أو Restore Drill/RPO/RTO.
- **سيناريو الخطر:** سرقة حساب التطبيق بصلاحيات واسعة تسمح بتعديل schema أو إنشاء مستخدمين أو حذف بيانات؛ أو اعتراض اتصال SQL عند تعطيل التحقق من الشهادة؛ أو فقدان بيانات بسبب نسخة احتياطية غير قابلة للاستعادة.
- **خطة الإصلاح:**
  1. إنشاء هويات منفصلة: Runtime identity بصلاحيات DML الضرورية فقط؛ Migration identity لصلاحيات DDL عند النشر فقط؛ Backup identity للنسخ والاستعادة؛ وDBA break-glass مراقب.
  2. استخدام اتصال مشفر مع تحقق فعلي من شهادة SQL: Encrypt=True;TrustServerCertificate=False والتحقق من سلسلة الثقة واسم المضيف.
  3. تقييم SQL Server 2022 edition/hosting لدعم TDE؛ تشفير قاعدة البيانات وملفات النسخ الاحتياطية حيث يلزم، وحفظ شهادات/مفاتيح TDE منفصلة عن الخادم وقاعدة البيانات.
  4. تمكين SQL Server Audit للأحداث المناسبة (تغييرات الصلاحيات، الأدوار، إعدادات الأمان والوصول الإداري) وإرسال السجلات إلى مخزن محمي.
  5. إعداد Backup policy مع retention ونسخ خارج منطقة الفشل، ثم Restore Drill إلى instance منفصل.
  6. اعتماد RPO/RTO بعد Business Impact Analysis، ثم إثبات تحقيقهما بقياس فعلي.
  7. مقارنة الإعدادات مع Microsoft SQL Server Security Guidance وCIS SQL Server Benchmark المناسب للإصدار/الطبعة.
- **لماذا هذا الاختيار؟** Least Privilege يقلل blast radius؛ TLS validation يحمي سرية/سلامة الاتصال؛ TDE/backup encryption تحمي البيانات عند سرقة الملفات؛ وRestore Drill يثبت قابلية الاستعادة بدل افتراضها.
- **الفائدة:** تقليل أثر اختراق حساب Runtime، ومنع اعتراض اتصال قاعدة البيانات، وإثبات استعادة الخدمة والبيانات.
- **اختبارات الإغلاق:** SQL permission review؛ اتصال TLS ناجح مع TrustServerCertificate=False وفشل شهادة غير موثوقة؛ اختبار restore وقياس RPO/RTO؛ مراجعة Audit events.
- **شرط الإغلاق:** Infrastructure evidence من بيئة شبيهة بالإنتاج؛ لا يغلق من قراءة Connection String فقط.

### R-03 — Global IP rate limiter is per-instance; live Redis distribution is unproven

- **الأولوية:** P1
- **النوع:** Design Improvement + Verification Gap
- **المواقع:** ProductHostExtensions.cs (GlobalLimiter, RedisRateLimiterHealthCheck)، RedisAccountRateLimiter.cs، DependencyInjection.cs
- **الموجود (`REDIS-WP-01` + `WP-SEC-C`):** Account-level limiter و`GlobalLimiter` للمسارات العامة/المصادقة يستخدمان `RedisAccountRateLimiter` (`TryAcquireHttpPartitionAsync` + `RedisHttpPartitionRateLimiter`) مع بصمات `HMAC-SHA256` لعناوين IP (بدون تخزين IP خام في Redis) وفشل مغلق `503` في البيئات غير التطويرية، وإضافة `RedisRateLimiterHealthCheck` على `/health/ready` مع بقاء `/health/live` معفى و`/health/ready` محلياً لضمان إرجاع `503` عند تعطل Redis.
- **الناقص:**
  - محدد `/health/ready` نفسه يظل محلياً لكل Instance (وهو مقصود كي يظل فحص الجاهزية متاحاً لتشخيص تعطل Redis).
  - لا يوجد دليل على اختبار خادم Redis حي مشترك بين عدة Instances منفصلة على مستوى العمليات/العُقد (تم التحقق محليًا من `RedisHttpPartitionRateLimit_FailsClosedWhenDisconnected` و`SecCode03RateLimitingTests` عبر `DispatchProxy`).
- **سيناريو الخطر:** مع Scale-out قد يحصل العميل على حصة IP منفصلة في كل Instance، فتزيد الحصة الفعلية مع عدد النسخ. كما قد يبقى Redis dependency degraded غير واضح للمشغلين إذا لم توجد metrics/alerts مناسبة.
- **خطة الإصلاح:**
  1. إضافة integration environment يحتوي على Redis فعلي (Container/managed test service) ونسختين على الأقل من Product Host.
  2. إرسال login/reset requests من نفس account+IP إلى النسختين؛ إثبات أن quota المشتركة تُطبق كما هو متوقع.
  3. اختبار HMAC key ثابت ومتطابق على Instances، Redis ACL/TLS/private network، reconnect، timeout، failover، eviction وpersistence behavior.
  4. تقرير سياسة Global IP limiting: إما edge/API gateway/WAF موزع، أو Redis-backed distributed IP limiter. لا نعدّ in-memory limit حماية مشتركة.
  5. إضافة Health/Telemetry لـ Redis dependency، مع تحديد الفرق بين Liveness وReadiness وسلوك fail-closed عند الانقطاع.
  6. راجع مفاتيح Redis التي تحتوي IP خامًا؛ قيّم HMAC/retention لتقليل البيانات الشخصية في keyspace دون كسر التشخيص.
- **لماذا هذا الاختيار؟** Microsoft توضح أن limiter داخل العملية لا يشارك الحالة تلقائيًا بين السيرفرات؛ OWASP API4 يطلب حدودًا تتناسب مع الموارد وخطر الاستهلاك.
- **الفائدة:** ثبات الحصص مع Scale-out، رؤية مبكرة لتعطل Redis، وقياس فعلي لمقاومة Credential Stuffing/abuse.
- **اختبارات الإغلاق:** distributed multi-instance test؛ Redis outage/recovery test؛ global IP limit عبر أكثر من Node؛ health/alert test؛ load test.
- **ملاحظة:** لا نغيّر fail-closed إلى fail-open لمجرد تحسين Availability؛ أي استثناء يحتاج threat analysis وموافقة مالك المنتج.

### R-04 — Reverse proxy trust and client IP provenance

- **الأولوية:** P1
- **النوع:** Operational Blocker + Verification Gap
- **الموقع:** ProductHostExtensions.cs (ForwardedHeadersSettings, UseForwardedHeaders)
- **الموجود:** إعداد KnownProxies وKnownNetworks وForwardLimit موجود في الكود، وUseForwardedHeaders() يسبق HSTS/HTTPS redirect.
- **الناقص:** عنوان البروكسي الفعلي، وقيم الثقة الحية، وعزل Kestrel عن الإنترنت، وسلوك مزود الاستضافة لم تثبت من المستودع.
- **سيناريو الخطر:** إذا قبل التطبيق Forwarded Headers من مصدر غير موثوق، قد يزوّر المهاجم عنوان العميل أو scheme ويؤثر على IP rate limiting وبعض قرارات HTTPS.
- **خطة الإصلاح:**
  1. رسم المسار الفعلي: Internet → CDN/WAF → Load Balancer/Reverse Proxy → Kestrel.
  2. ضبط KnownProxies/KnownNetworks بقيم المزود الفعلية وForwardLimit الصحيح.
  3. منع الوصول المباشر إلى Kestrel من الإنترنت إذا كان يعتمد على Forwarded Headers.
  4. عدم تفعيل ASPNETCORE_FORWARDEDHEADERS_ENABLED=true دون فهم أثره على Known Proxies/Known Networks في منصة الاستضافة.
  5. كتابة اختبارات: Header من proxy موثوق يغير IP؛ Header من مصدر غير موثوق يُهمل؛ سلسلة Forwarded متعددة؛ proxy down/direct connection؛ HTTPS redirect صحيح.
- **لماذا هذا الاختيار؟** Microsoft توصي بحصر مصادر Forwarded Headers في proxies/networks موثوقة؛ X-Forwarded-For وحده لا يثبت هوية العميل.
- **الفائدة:** Rate limiting صحيح، وتقليل spoofing، وتجنب redirect loops أو تفسير خاطئ للـ scheme.
- **شرط الإغلاق:** config export من بيئة staging + network diagram + automated spoofing tests.

### R-05 — Anonymous authentication routes and Login-CSRF verification

- **الأولوية:** P1 — **Implemented & Verified Locally (`WP-SEC-A`, 2026-12-16)**
- **النوع:** Hardened & Verified on Backend SQL Integration; CI Browser E2E Pending PR
- **المواقع:** `ProductHostExtensions.cs` CSRF middleware؛ `AuthEndpoints.cs`؛ `web/src/api/client.ts`؛ `AnonymousAuthCsrfAndContentTypeTests.cs`
- **الموجود (`2026-12-16`):** `IsSameOriginIfPresent` (`Sec-Fetch-Site` + `Origin`/`Referer`) مفروض الآن على **جميع** الطلبات غير الآمنة حتى المجهولة لمنع Login-CSRF؛ ومسارات تحدي MFA الخالية من الجسم (`/auth/mfa/enroll/setup`، `/auth/mfa/cancel`) تشترط أيضاً `X-CSRF: 1`. جميع مسارات المصادقة المجهولة المعتمدة على JSON ترفض `application/x-www-form-urlencoded` و`text/plain` و`multipart/form-data` (`415`/`404`)، وتم التحقق من ذلك في `AnonymousAuthCsrfAndContentTypeTests` (`1/1` Passed على SQL Server المحلي بعد `RED -> GREEN`).
- **المتبقي:** تشغيل `frontend-e2e` في CI عند رفع PR للتحقق من سيناريو المتصفح الحي.

### R-06 — MerchantOwner MFA and phishing resistance

- **الأولوية:** P1
- **النوع:** Design Improvement يحتاج قرار Product Owner
- **المواقع:** PlatformSecurityOptions، AuthEndpoints.cs، AuthService.cs، Merchant authorization policies، existing 2FA routes
- **الموجود (`2026-12-13`):** TOTP MFA مفروض لحساب `PlatformAdmin` و`MerchantOwner` (`PlatformSecurity:RequireMerchantMfa = true`, `MfaChallenges`, `MerchantMfaEndToEndTests`) خارج Development؛ وتُفرض `X-CSRF: 1` + `IsSameOriginIfPresent` على مسارات تحدي MFA.
- **الناقص:** TOTP ليس phishing-resistant مثل WebAuthn/Passkeys (`D-05` مؤجل)، وMFA العملاء الاختياري مؤجل كذلك.
- **الخطر:** الاستيلاء على حساب MerchantOwner قد يسمح بالتأثير في المنتجات والطلبات والمخزون وإعدادات المتجر.
- **خطة الإصلاح:**
  1. اعتماد سياسة حسابات التاجر: هل MFA إلزامي لكل MerchantOwner أم للمالكين/العمليات عالية الخطورة فقط؟ التوصية: إلزامه لحسابات المالك وصلاحيات الإدارة الحساسة.
  2. تعريف amr/enrollment state موثوق من DB لا من بيانات العميل، مع فصل "مسجل MFA" عن "هذه الجلسة اجتازت MFA".
  3. إضافة Step-up Authentication للعمليات عالية الأثر (إدارة مستخدمين، تغييرات أمان الحساب، إجراءات حساسة على المتجر).
  4. تنفيذ PoC WebAuthn/Passkeys مع User Verification، origin/RP ID validation، attestation policy، recovery/replacement، وإبطال الجلسات.
  5. عدم إبقاء TOTP fallback روتينيًا إذا كان الهدف مقاومة التصيد؛ وثّق مسار recovery الآمن والحالات الاستثنائية.
- **لماذا هذا الاختيار؟** NIST SP 800-63B-4 وOWASP MFA guidance يميزان مقاومة التصيد ويؤكدان دورة حياة المصادقات والتعافي.
- **الفائدة:** تقليل Account Takeover لحسابات ذات تأثير تجاري، وحماية العمليات التي قد لا يحميها Password + TOTP وحدهما من صفحات تصيد proxy.
- **اختبارات الإغلاق:** Merchant policy bypass tests؛ un-enrolled/replacement-pending tests؛ WebAuthn origin/RP-ID/replay tests؛ recovery abuse tests.
- **شرط الإغلاق:** قرار مكتوب من Product Owner قبل تغيير سياسة دخول التجار.

### R-07 — Product Host browser E2E is not required in the latest CI run

- **الأولوية:** P1
- **النوع:** Verification Gap
- **المواقع:** .github/workflows/ci.yml، web/playwright.config.*، web/src/api/client.ts، ProductHostExtensions.cs
- **الحقيقة:** CI run 48019331755 نجح، لكن Job Frontend Browser E2E & Axe-Core (Playwright) تم تخطيه لأن PLAYWRIGHT_E2E_ENABLED ليس true في ذلك التشغيل.
- **المخاطر التي لا تغطيها Vitest وحدها:** Cookie behavior عبر المتصفح، Secure/SameSite، CSP nonce، CSRF، login flows، cross-store navigation، browser caching، وأخطاء متأخرة بعد تبديل المتجر.
- **خطة الإصلاح:**
  1. تحديد بيئة Browser E2E مستقرة (ephemeral Product Host + SQL Server + Redis test service أو staging غير إنتاجي مع بيانات اختبار).
  2. تشغيل Playwright في PR/main gate بدل إبقائه skipped؛ إذا كانت البيئة الخارجية مطلوبة، اجعل النتيجة واضحة blocked بدل success بلا تفسير.
  3. اجمع الاختبارات في مجموعات: session cookie; CSRF/auth transitions; tenant switch; CSP; role-based navigation and API calls; recovery flows.
  4. أضف DAST baseline محدودًا إلى بيئة مؤقتة أو staging مصرح بها باستخدام OWASP ZAP، مع allowlist للمسارات وغياب destructive scans في Production.
  5. احتفظ بالـ traces/screenshots عند الفشل دون تضمين Cookies أو Tokens أو بيانات شخصية.
- **لماذا هذا الاختيار؟** اختبارات المتصفح هي المكان الصحيح لإثبات سلوك browser-managed cookies وCSP وFetch Metadata؛ Unit tests لا تحاكي المتصفح كاملًا.
- **الفائدة:** منع merge لتغيير يمس الجلسة أو CSRF أو CSP دون اختبار المنتج من منظور المتصفح.
- **معايير الإغلاق:** job ناجح على PR وmain على SHA معروف؛ لا يكون skipped؛ Browser matrix يثبت أهم الرحلات.

### R-08 — Extend Supply Chain Security to the actual frontend

- **الأولوية:** P1
- **النوع:** Code Gap + Repository Settings Verification
- **المواقع:** .github/workflows/security-supply-chain.yml، .github/workflows/ci.yml، web/package-lock.json
- **الموجود (`2026-12-09`..`2026-12-16`):** Gitleaks v3، CycloneDX SBOM لـ `src/` و`web/`، `npm audit --audit-level=high`، CodeQL C# و`javascript-typescript`، Dependency Review، SHA-pinned Node 24 Actions، وNuGet vulnerability scan.
- **غير المتحقق:** Branch Protection / Required Status Checks / Push Protection / Secret Scanning settings على مستوى إعدادات GitHub، ونتيجة تشغيل `security-supply-chain.yml` بعد التحديث الأخير.
- **خطة الإصلاح:**
  1. توسيع CodeQL إلى csharp وjavascript-typescript بعد التحقق من build setup.
  2. توليد SBOM منفصل أو موحد لـ .NET وnpm، مع حفظه كـ artifact وربطه بـ commit/release.
  3. إضافة npm audit --audit-level=high أو OSV scanner بسياسة false-positive review وSLA للتحديث؛ لا تجعلها fail on every low-severity dev-only issue بدون policy.
  4. تحقق من Gitleaks + GitHub Secret Scanning/Push Protection، وفعّل push protection إذا كان متاحًا للخطة والإعداد.
  5. اضبط Branch Protection: Required CI + Supply Chain + Review rules، ومنع bypass الإداري غير المبرر.
  6. تأكد أن permissions لكل Job أقل ما يمكن؛ لا تمنح security-events: write خارج CodeQL job.
- **لماذا هذا الاختيار؟** NIST SSDF وGitHub Secure Use يربطان سلامة التبعيات والـ build workflow بمسؤولية دورة التطوير؛ CodeQL يدعم JavaScript/TypeScript.
- **الفائدة:** كشف ثغرات Frontend dependencies وسلوك TypeScript، وإثبات provenance للمكونات المنشورة، وتقليل خطر dependency/action compromise.
- **معايير الإغلاق:** CodeQL C# + JS/TS نتائجها منشورة؛ SBOM يغطي src وweb؛ dependency scan يعمل في PR؛ settings screenshots/API evidence وRequired Checks مثبتة.

### R-09 — Centralized security monitoring and incident response

- **الأولوية:** P1
- **النوع:** Operational Blocker لمنتج SaaS عام
- **المواقع:** RetailFlow.Audit.*، CorrelationIdMiddleware، RetailFlowTelemetry، Health checks
- **الموجود (`2026-12-16`):** Structured audit logs للمصادقة والمنصة والتاجر والأمن؛ Correlation ID؛ Health checks لـ Database وEmail Outbox وRedis (`RedisRateLimiterHealthCheck`)؛ `RetailFlowTelemetry` مع `retailflow.csrf.rejections`؛ ودليل الاستجابة للحوادث [Incident-Response-Runbook.md](../08-operations/Incident-Response-Runbook.md).
- **الناقص:** ربط OTLP exporters/SIEM الفعلي والتنبيهات المركزية وتجربة Tabletop في بيئة الإنتاج.
- **خطة الإصلاح:**
  1. تصميم event taxonomy: Auth success/failure، lockout، MFA enable/disable/recovery، session revoke، cross-tenant denial، role changes، privileged actions، rate-limit rejection، Redis unavailable، outbox backlog/dead-letter، unexpected 5xx، elevated 429/503.
  2. إضافة OpenTelemetry traces/metrics/log export إلى backend مراقبة محمي (OTLP/SIEM) مع correlation عبر traceId وX-Correlation-ID.
  3. Redaction قبل التصدير: لا تسجل Passwords، Cookies، Access Tokens، Recovery Codes، reset/confirmation tokens، مفاتيح HMAC، SMTP/SQL credentials؛ قلل PII واستخدم pseudonymous identifiers عند الحاجة.
  4. تعريف Alerts ذات Thresholds قابلة للضبط: burst login failures، repeated cross-store denials، platform MFA reset، Redis outage، outbox DeadLettered، unexpected 5xx، elevated 429/503.
  5. إضافة Redis readiness/health check مع تحديد متى يؤثر في readiness ومتى يبقى instance حيًا لكنه لا يقبل auth-sensitive traffic.
  6. كتابة Incident Response Runbook: detection → triage → containment → credential rotation/session revocation → recovery → notification/legal review → postmortem.
- **لماذا هذا الاختيار؟** OWASP Logging Cheat Sheet يوصي بتسجيل أحداث المصادقة والصلاحيات والجلسات، وحماية السجلات ومنع تسرب الأسرار؛ NIST SSDF يدعم الاستجابة والتعلم المستمر.
- **الفائدة:** اكتشاف الهجوم بدل انتظار بلاغ عميل، تقليل زمن الاستجابة، وتوفير دليل قابل للتتبع عند التحقيق.
- **معايير الإغلاق:** synthetic alert tests؛ redaction tests؛ OTLP exporter health؛ incident tabletop exercise؛ retention/access policy للسجلات.

### R-10 — Production load, concurrency and resource-consumption verification

- **الأولوية:** P1
- **النوع:** Verification Gap
- **المواقع:** Checkout/Cart/Inventory services، RedisAccountRateLimiter، Product Host limiter، SQL indexes
- **الموجود:** SQL integration tests وRowVersion/ETag/If-Match/Idempotency/lease controls، وconcurrency limiter لبعض المسارات.
- **الناقص:** قياسات production-like لـ P95/P99، throughput، connection pool pressure، SQL deadlocks، queue saturation، Redis latency، وmulti-instance abuse behavior.
- **خطة الإصلاح:**
  1. بناء سيناريوهات k6 أو NBomber: read catalog، login bursts، forgot-password، customer checkout، merchant inventory writes، concurrent retry/idempotency.
  2. تشغيلها على بيئة منفصلة عن Production ببيانات اصطناعية وحسابات اختبار.
  3. قياس P50/P95/P99، throughput، error rate، SQL deadlocks/timeouts، Redis latency، queue depth، memory/CPU.
  4. اختبر graceful degradation عند Redis/SQL latency، وعند Outbox backlog، وعند زيادة الطلبات.
  5. ضع limits بناء على SLA وcapacity، لا أرقامًا تخمينية.
- **لماذا هذا الاختيار؟** OWASP API4 يربط استهلاك الموارد بالـ CPU/memory/storage/bandwidth والعمليات المكلفة؛ اختبار الوظائف وحده لا يثبت السلوك تحت الضغط.
- **الفائدة:** تقليل مخاطر DoS عبر استنزاف CPU/DB، واكتشاف نقطة الانهيار قبل العملاء.
- **معايير الإغلاق:** تقرير حمل موثق مع profile الحمل والبيئة والأرقام وقرار thresholds.

### R-11 — Production email delivery and account recovery operations

- **الأولوية:** P1
- **النوع:** Operational Blocker + Design Improvement
- **الموجود:** EmailOutbox وSmtpEmailSender؛ EmailSettingsValidator يفرض SMTP host/from address وTLS وHTTPS PublicBaseUrl خارج Development.
- **الناقص:** لا يوجد دليل على إعداد Production SMTP الفعلي، أو SPF/DKIM/DMARC، أو bounce/complaint webhooks وsuppression وprovider-side delivery telemetry.
- **خطة الإصلاح:**
  1. اعتماد مزود بريد إنتاجي وPoC لموثوقية التسليم والـ retries وrate limits.
  2. إدارة SMTP/API credentials داخل secret manager؛ وعدم وضعها في appsettings/Git.
  3. إعداد SPF وDKIM وDMARC للدومين والتحقق من نتائجها.
  4. إضافة bounce/complaint/suppression processing مع idempotent webhook validation (signature + replay protection).
  5. اختبار Reset/Confirm/Invitation links: HTTPS فقط، انتهاء token، single-use حيث ينطبق، generic responses، وعدم تسجيل token في logs.
  6. مراقبة outbox age/dead-letter/delivery failure، وتحديد إجراء يدوي آمن لإعادة الإرسال.
- **لماذا هذا الاختيار؟** البريد قناة استعادة حساب؛ إذا تعطل أو تم تزوير أحداثه أو تسربت روابطه يصبح جزءًا من سطح الهجوم.
- **الفائدة:** موثوقية تأكيد الحساب وإعادة كلمة المرور ودعوات التجار، وتقليل فرص abuse وتسرب الروابط.
- **معايير الإغلاق:** provider config verified؛ SPF/DKIM/DMARC reports؛ webhook authenticity tests؛ outbox end-to-end tests.

### R-12 — Privacy governance and Jordan PDPL applicability

- **الأولوية:** P1 قبل جمع بيانات عملاء إنتاجية
- **النوع:** Operational/Legal Governance Gap
- **الموجود:** أجزاء من تنقيح السجلات واحتفاظ EmailOutbox وقرارات D-08 موثقة.
- **الناقص:** Data Inventory شامل للـ Customer/Merchant/Platform/Orders/Email/Logs/Backups/Processors، جدول احتفاظ شامل، إجراءات حقوق أصحاب البيانات، تقييم مشاركة البيانات عبر الحدود والمعالجين، وتقييم ما إذا كانت DPO/DPIA/إشعارات الحوادث واجبة قانونيًا.
- **خطة الإصلاح:**
  1. إعداد Data Inventory: فئة البيانات، المصدر، الغرض، الأساس القانوني الذي يقرره المستشار، مكان التخزين، المستلمون، retention، حذف/إخفاء الهوية.
  2. رسم تدفق البيانات إلى SQL، Redis، SMTP/provider، logs/OTLP، backups، support access.
  3. تحديد processor/subprocessor agreements ومواقع التخزين والنقل عبر الحدود.
  4. وضع سياسة retention لكل فئة، تشمل النسخ الاحتياطية والسجلات وEmailOutbox؛ مع منع حذف بيانات يجب الاحتفاظ بها قانونيًا دون قرار موثق.
  5. إعداد مسار Request Handling للحقوق والاعتراض/التصحيح/الحذف حيث ينطبق، وإجراءات incident/breach response.
  6. إجراء مراجعة قانونية مؤهلة لقانون حماية البيانات الشخصية الأردني رقم 24 لسنة 2023 قبل اعتماد المهل والواجبات القانونية؛ لا تُنسخ مهل من وثائق قديمة قبل التحقق من نص القانون واللوائح والتعليمات السارية.
- **لماذا هذا الاختيار؟** حماية البيانات لا تقتصر على تشفيرها؛ تتطلب معرفة ما نجمعه ولماذا وأين ينتقل ومتى يحذف ومن يستطيع الوصول إليه.
- **الفائدة:** خفض مخاطر التسرب والتخزين الزائد، وتحسين ثقة العملاء والقدرة على الاستجابة للطلبات والحوادث.
- **معايير الإغلاق:** approved data inventory + retention schedule + processor register + legal review + tested deletion/incident procedures.

### R-13 — API inventory, versioning and published contract

- **الأولوية:** P2
- **النوع:** Design Improvement
- **المواقع:** Minimal API endpoint groups، AddOpenApi()، Development-only MapOpenApi()، doc/04-api
- **الناقص:** لا يوجد OpenAPI artifact منشور/متجدد ومقارن في CI كعقد release ثابت؛ API version/deprecation policy ما زالت Open Item.
- **خطة الإصلاح:** استخراج OpenAPI artifact من بناء SQL-free/secret-free، assert endpoints/auth metadata/problem detail schemas، diff gate، اعتماد سياسة versions/deprecation وAPI inventory مرتبطة بإصدار كل release.
- **لماذا؟** API inventory يساعد على كشف endpoints المنسية/القديمة، والعقد الثابت يمنع drift بين backend والـ web client.
- **الفائدة:** تقليل shadow/undocumented endpoints ومخاطر تغيير سلوك التوثيق/الصلاحيات دون معرفة.

### R-14 — Security documentation drift and evidence freshness

- **الأولوية:** P1
- **النوع:** Documentation Drift
- **الموجود:** ASVS matrix، Threat Model، OWASP matrices، security register، runbooks، references.
- **المشكلة:** عدد من ملفات doc/06-security/ ما زال يسجل branch/commit مرجعيًا بتاريخ 2026-12-04، وبعضها يقول إن React SPA غير موجود. هذا لا يعكس main بعد دمج PR #39.
- **خطة الإصلاح:**
  1. اعتماد SHA baseline واحد لكل Assessment revision.
  2. تحديث Threat Model ليشمل Browser/React SPA الحالية ومسارات /s/{slug} و/platform.
  3. إعادة فحص Applicability وEvidence لكل متطلبات ASVS المرتبطة بـ Frontend وCSP وCSRF وcache/tenant switching.
  4. إعادة تشغيل حسابات ASVS matrix من المصدر الرسمي، مع عدم نسخ الأعداد التاريخية على أنها current.
  5. تحديث Security Test Matrix وCI run IDs وSkipped jobs، وتحديد ما يخص Product Host وما يخص experiments/.
  6. إضافة review date/commit/evidence level لكل finding.
- **لماذا؟** التوثيق القديم قد يدفع إلى إصلاح مشكلة انتهت أو إلى تجاهل واجهة دخلت المنتج.
- **الفائدة:** خطة إصلاح لا تتعارض مع الكود، ومراجعة مستقلة قابلة لإعادة الإنتاج.

### R-15 — Systematic BOLA/BFLA/BOPLA verification across every API resource

- **الأولوية:** P1
- **النوع:** Verification Gap؛ لا يوجد استغلال BOLA/BFLA مثبت في هذه المراجعة.
- **المواقع:** src/RetailFlow.Api/Auth/*، Catalog/Orders/Merchant/Platform endpoint groups، RetailFlow.Application services، AuthorizationAndTenantIsolationTests، OwaspApiSecurityIntegrationTests.
- **الموجود (`2026-12-16`):** Tenant scope middleware وTenantClaimMatchEndpointFilter وScopedUserStore/ScopedRoleStore وtenant-scoped service queries واختبارات `AuthorizationAndTenantIsolationTests` و`OwaspApiSecurityIntegrationTests` و`RouteAuthorizationMatrixTests` (تتبع الطلبات العام عبر المتاجر، تفاصيل عميل التاجر، عزل `PlatformAdmin` عن مسارات المتاجر، ودعوات المنصة عبر المتاجر).
- **المتبقي:** إبقاء Route Inventory جزءاً من مراجعة أي Endpoint مستقبلي وإعادة التحقق في CI.
- **خطة الإصلاح:**
  1. استخراج قائمة كل Minimal API routes من endpoint groups وربطها بـ HTTP method وroute template وauthorization policy وIdentityScopeMetadata وEndpoint Filters.
  2. لكل route يحمل StoreId أو CustomerId أو ProductId أو OrderId أو InvitationId، تحقق أن تحميل المورد نفسه مقيد بالـ StoreId والمالك/العميل المقصود؛ لا تعتمد على فحص slug أو GUID وحده.
  3. راجع DTOs والـ update commands ضد over-posting: المستخدم لا يحدد StoreId أو Role أو status أو price authority أو ownership fields ما لم يكن ذلك مصرحًا صراحة.
  4. أنشئ matrix للممثلين: Anonymous / Customer A / Customer B / Merchant A / Merchant B / PlatformAdmin، مع expected 401/403/404 وفق سياسة عدم كشف وجود المورد.
  5. أضف اختبارات nested IDs وcross-store object IDs وcross-customer orders وforeign invitation IDs وrole escalation لكل مجموعة endpoints، ثم اجعل route inventory جزءًا من review template لأي Endpoint جديد.
- **لماذا هذا الاختيار؟** OWASP API Security Top 10 يضع BOLA وBOPLA وBFLA ضمن المخاطر الأساسية؛ PortSwigger يوصي باختبار horizontal/vertical access-control bypass بدل الاكتفاء بمراجعة route-level authorization.
- **الفائدة:** تقليل خطر قراءة أو تعديل بيانات متجر/عميل آخر، ومنع over-posting ورفع الصلاحيات عند نمو عدد Endpoints.
- **اختبارات الإغلاق:** authorization matrix لكل route؛ SQL integration tests لبيانات متجرين/عميلين حقيقيين؛ reviewer يراجع الاستعلام والـ DTO وليس الاختبار فقط.
- **شرط الإغلاق:** 100% من Product Host API routes مصنفة ولها positive + negative authorization evidence؛ routes الجديدة تفشل في CI إذا غاب metadata/ownership test المطلوب.

## 5. خطة الإصلاح المقترحة (Work Packages)

لا تُنفّذ جميع البنود دفعة واحدة. كل WP محدود النطاق، يمر بـ RED → GREEN → REFACTOR، ويُراجع مستقلًا إذا غيّر Security Boundary أو Production Configuration.

| WP | الأولوية | النطاق | التسلسل المقترح | مخرجات الإغلاق |
|---|---|---|---|---|
| SEC-WP-01 | P0 | Data Protection & recovery | Certificate/KMS design → permissions → previous certificate strategy → restore/rotation drill | تشغيل واستعادة موثقان واختبارات |
| SEC-WP-02 | P0 | SQL Server Production Security | runtime/migration/backup identities → TLS validation → TDE/backup encryption → SQL Audit → restore drill/RPO/RTO | Configuration evidence + permission audit + restore report |
| SEC-WP-03 | P1 | Redis/proxy/global rate limiting | live Redis two-instance test → proxy trust → distributed global IP decision → health/alerts | Distributed test + spoof test + outage test |
| SEC-WP-04 | P1 | Auth/CSRF/Merchant MFA | anonymous auth content-type & browser matrix → login-CSRF tests → Merchant MFA decision → step-up/Passkeys PoC | Threat-based test suite + owner decisions |
| SEC-WP-05 | P1 | Product Host Browser E2E | enable CI job → real host/session tests → tenant switch/CSP/CSRF → authorized DAST | E2E required check, no silent skip |
| SEC-WP-06 | P1 | Supply Chain | CodeQL TS → npm SCA → frontend SBOM → GitHub required checks/settings proof | Workflow runs + artifacts + settings evidence |
| SEC-WP-07 | P1 | Monitoring/Privacy/Email | OTLP/redaction → alerts/incident drill → email delivery/DMARC → Data Inventory/legal review | dashboard, test alerts, runbooks, privacy evidence |
| SEC-WP-08 | P1 | Load/abuse testing | k6/NBomber workloads → thresholds → failure modes → capacity decision | measured P95/P99 and resilience report |
| SEC-WP-09 | P1 | Security docs baseline | reconcile ASVS/Threat Model/Test Matrix/Registers to current main | current SHA, reviewed mapping, no stale Frontend assertions |
| SEC-WP-10 | P2 | API inventory/versioning | OpenAPI artifact → diff gate → API lifecycle policy | versioned API inventory and contract artifact |
| SEC-WP-11 | P1 | API authorization assurance | endpoint inventory → resource-scope audit → BOLA/BFLA/BOPLA matrix → SQL integration tests | route coverage matrix + independent authorization review |

### 5.1 شروط بدء كل WP

- تحديد owner وscope وout-of-scope.
- فتح test أولًا يثبت الفجوة أو يثبت السلوك المطلوب.
- تحديد مصادر Microsoft/OWASP/NIST ذات الصلة قبل اختيار implementation.
- عدم تغيير إعداد Production أو أسراره خلال الاختبارات المحلية.
- تحديد migration/rollback plan لأي تغيير DB/Identity/Session/CI.
- أي تغيير MFA أو email recovery أو tenant authorization يحتاج threat review مستقل.

### 5.2 Definition of Done موحد

لا يغلق الـ WP حتى تتوفر الأدلة التالية كلها بحسب نوع العمل:

1. **Requirement:** ASVS 5.0.0 ID أو WSTG scenario أو threat-model risk واضح.
2. **Code/config:** المسار الفعلي في Product Host؛ لا يُقبل دليل من experiments/ وحده.
3. **Tests:** أسماء الاختبارات والأوامر والبيئة والنتيجة؛ SQL-specific على SQL Server حقيقي، وBrowser behavior عبر Playwright.
4. **CI:** run ناجح على SHA نفسه؛ ويُذكر أي Job skipped/conditional.
5. **Operations:** evidence من staging/production-like عند الحاجة، دون نشر الأسرار.
6. **Independent review:** reviewer مختلف عن منفذ التغيير في البنود الحساسة.
7. **Risk disposition:** لا يزال Open أو Accepted Risk بقرار صاحب الصلاحية؛ القبول لا يعني Verified.

## 6. سياسة الأدلة والمراجع

ترتيب المرجعية:
1. **Normative:** OWASP ASVS 5.0.0 Level 2 هو هدف التحقق المعتمد؛ OWASP API Security Top 10 2023 يغطي مخاطر API.
2. **Test methodology:** OWASP WSTG v4.2 stable؛ يحدد سيناريوهات الاختبار وليس بديلًا لمتطلبات ASVS.
3. **Platform behavior:** Microsoft Learn المطابق لـ ASP.NET Core 10/EF Core 10/SQL Server 2022.
4. **Security engineering guidance:** OWASP Cheat Sheets، NIST SP 800-63B-4 للمصادقة وNIST SP 800-218 SSDF لدورة التطوير.
5. **Practitioner verification guidance:** PortSwigger Web Security Academy لمراجعة Access Control/IDOR/Authentication؛ يستخدم لتصميم الاختبار ولا يتقدم على نص المعيار الرسمي أو وثائق المنصة.
6. **Product evidence:** كود main، واختبارات tests/، وCI runs على SHA موثق، وأدلة بيئة التشغيل.

روابط وملاحظات تفصيلية: [Security Standards and Practitioner References](../11-references/Security-Standards-and-Practitioner-References.md).

## 7. قرار الجاهزية الحالي

**الحالة: Not Ready for Production Security Sign-off — بسبب أدلة تشغيلية واختبارات متبقية، وليس بسبب ثغرة حرجة مثبتة في كل البنود.**

أسباب منع التوقيع حاليًا:
- لا يوجد Restore Drill مثبت لمفاتيح Data Protection وشهادة X.509.
- لا توجد أدلة كاملة على SQL Server Production Security وLeast Privilege وTLS/TDE وBackup/Restore وRPO/RTO.
- Redis multi-instance and global IP limit semantics تحتاج إثباتًا في بيئة موزعة.
- Proxy trust الفعلي وGitHub Branch Protection settings يحتاجان دليلًا من البيئة.
- Product Host browser E2E كان Skipped في CI run المراجع.
- OTLP/SIEM/alerting وload testing وprivacy governance تحتاج إكمالًا قبل تشغيل SaaS عام.

لا تصدروا عبارة "OWASP ASVS Level 2 compliant" أو "penetration tested" بناءً على هذا المستند. الصياغة المسموحة حاليًا: **"RetailFlow targets OWASP ASVS 5.0.0 Level 2 and is executing an evidence-based remediation and verification plan."**

## 8. Change log

| Version | Date | Baseline | Change |
|---|---|---|---|
| 1.1 | 2026-12-16 | feature/merchant-dashboard-completeness | Reconciled R-03 (distributed GlobalLimiter + HMAC IP), R-05 (Login-CSRF verified), R-06 (MerchantOwner MFA), R-08 (web supply chain), R-09 (Incident Response Runbook & telemetry), R-15 (RouteAuthorizationMatrixTests). |
| 1.2 | 2026-12-16 | feature/security-stage-1 | Stage 1 remediation & closure (`WP-SEC-01..03` / `WP-CLOSE-01..05`): verified non-root `Dockerfile` + Production Compose startup (`DEP-001`, `DEP-002`), SQL runtime least privilege (`SEC-001`, `11/11` permission matrix), and bounded partition / Redis fail-closed `GlobalLimiter` (`SEC-002`, `SEC-003`, `14/14` live Redis + `TrustServerCertificate=False` SQL tests). |
