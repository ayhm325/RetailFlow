# RetailFlow — حزمة التوثيق الهندسي

**الإصدار:** 1.3.2 (Same-Origin Hosting Implementation & Post-Sync Verification)\
**تاريخ التحديث:** 2026-12-18
**المستودع:** https://github.com/ayhm325/RetailFlow  
**المرجع الحالي لهذا التحديث:** فرع `feature/wp-host-01-react-publish-artifact` عند commit `b15fa46db6898122cc3c7f97a42ddf466245e01e`، المبني على `main` عند `b99b7f96c2f09b0fa2fd86bdf20185de28d27862` (PR `#46`).
**حالة هذا التحديث:** `ADR-FE-001` معتمد؛ `WP-HOST-01` في حالة **`Verified`** بعد نجاح التحقق المحلي وPush/PR CI بعد المزامنة ورفع publish artifact. وظيفة Frontend Browser E2E & Axe-Core كانت `Skipped` بشرط تفعيل منفصل، مع نجاح Playwright smoke المحلي للـ publish output.

> هذا التحديث المحدد النطاق مبني على الكود والوثائق في `main` عند `b99b7f96c2f09b0fa2fd86bdf20185de28d27862` مع تحقق التنفيذ على `b15fa46db6898122cc3c7f97a42ddf466245e01e`. عند التعارض، الكود هو دليل التنفيذ، والاختبارات ونتائج CI دليل السلوك المختبَر ضمن الـ commit الذي شُغّلت عليه، والمراجع الرسمية دليل للممارسة الموصى بها؛ ولا يحوّل أي منها الميزة غير الموجودة إلى ميزة منفذة.

> **Historical documentation sync note:** Earlier living-reference reconciliation was performed against `69c38577618b398c94795cb7fd2389519873cbaf`. The current reference-architecture study and proposed ERD are pinned to `main` @ `0bab05785b023bc61ba203d3b2c6788e58c42a73` (41 DbSet declarations and 49 Product Host EF migration classes). Existing baseline/domain/data documents still require a separate full synchronization pass; do not treat their older commit headers as the current code baseline.

> **Security execution update — 2026-12-20:** The current security code review baseline is `main` @ `99a4c134`; the `SEC-BACKUP-01` code verification commit is `7e924ef` on `feature/security-backup-integrity-phase1`. See [the implementation record](./06-security/SEC-BACKUP-01-Implementation-Record-2026-12-20.md). The older WP-HOST-01 release metadata and other historical snapshots below are retained as historical records; they are not current repository baselines.

## كيف تستخدم الحزمة؟

**خطة تحديث الواجهة الأمامية:** ابدأ من [Frontend Engineering Modernization Plan](./02-architecture/Frontend-Modernization-Plan.md) لمراجعة خط أساس `web/`، والنتائج المؤكدة، وحزم العمل، وضوابط عدم كسر وظائف وتصميم المتجر ولوحة التاجر.

**اتجاه المنصة وتصميم البيانات المستهدف:** ابدأ من [Commerce Reference Architecture Study](./02-architecture/Commerce-Reference-Architecture-Study.md) لمقارنة nopCommerce وVirto Commerce وShopify وMicrosoft Learn، ثم [Target Data Model and ERD](./05-data/Target-Data-Model-and-ERD.md) و[Commerce Data Model Review](./05-data/Commerce-Data-Model-Review-and-Decision-Register.md) لمراجعة العلاقات والقرارات ومخاطر الترحيل. هذه وثائق تصميم مقترح؛ لا يعني وجودها اعتماد EF Core migrations أو تغيير قاعدة البيانات.

**ابدأ الآن بالتقييم الأمني المحدث:** [SEC-BACKUP-01 — Backup Metadata, File Boundary & Retention Hardening](./06-security/SEC-BACKUP-01-Implementation-Record-2026-12-20.md) يوثق أول حزمة معالجة، وPoC، والتغييرات، ونتائج CI، وما بقي من اعتماد تشغيلي. [سجل تنفيذ التحصين الأمني 2026-12-18](./06-security/Security-Hardening-Execution-2026-12-18.md) يحفظ سجل العمل السابق.  [Security Assessment and Remediation Plan](./06-security/Security-Assessment-and-Remediation-Plan.md) يسجل نتائج `main` الحالية، ويصنف الفجوات، ويحدد Work Packages وخطوات الإصلاح والاختبارات ومعايير الإغلاق. [Security Standards and Practitioner References](./11-references/Security-Standards-and-Practitioner-References.md) يربط كل قرار بالمصادر الرسمية ومراجع الخبرة. لا تعتبر أرقام ASVS أو حالات الـ Gap المسجلة قبل 2026-12-09 baseline حاليًا قبل إعادة التحقق.

ابدأ من `00-governance/Documentation-Standard.md` لفهم قواعد قراءة هذه الوثائق، ثم اقرأ نظرة المنتج والنطاق، فالمعمارية، ثم Domain وAPI وقاعدة البيانات والأمن والاختبارات والتشغيل. وثائق `09-traceability` تربط السلوك الملحوظ بمواقع الكود والاختبارات. أما `10-open-items` فتسجل ما لم يثبت أو ما يحتاج معالجة قبل إطلاق إنتاجي.

## شجرة الوثائق

```text
doc/
├── README.md
├── 00-governance/
│   ├── Documentation-Standard.md
│   └── Repository-Baseline.md
├── 01-product/
│   ├── Implemented-Capabilities-and-Scope.md
│   └── Product-Overview.md
├── 02-architecture/
│   ├── Commerce-Reference-Architecture-Study.md
│   ├── Architecture-Diagrams.md
│   ├── Architecture-Overview.md
│   ├── Frontend-Accessibility-UX-and-Performance-Standards.md
│   ├── Frontend-Foundation-Architecture.md
│   ├── Frontend-Modernization-Plan.md
│   ├── Frontend-Hosting-and-Routing-Contract.md
│   ├── WP-HOST-01-React-Production-Hosting-Integration.md
│   ├── Frontend-Localization-and-Formatting-Standards.md
│   ├── Frontend-Tenant-Cache-Strategy.md
│   ├── Runtime-Pipeline-and-Request-Flow.md
│   ├── WP-FE-01B-Implementation-Readiness.md
│   ├── WP-00-Frontend-Deep-Audit.md
│   └── adr/
│       ├── README.md
│       ├── ADR-TEMPLATE.md
│       ├── ADR-001-Layered-Product-Host.md
│       ├── ADR-002-SQL-Server-and-EF-Core.md
│       ├── ADR-003-Store-Scoped-Tenancy.md
│       ├── ADR-004-Cookie-Authentication-and-Server-Side-Tickets.md
│       ├── ADR-005-Checkout-Idempotency-and-Inventory-Reservation.md
│       ├── ADR-006-ASP.NET-Core-Identity-Adoption.md
│       ├── ADR-007-Commercial-MVP-Same-Origin-React-and-COD.md
│       ├── ADR-008-SQL-Backed-Email-Cooldown-and-Atomic-Reservation.md
│       ├── ADR-009-Durable-SQL-Email-Outbox.md
│       ├── ADR-010-Brevo-Transactional-Email-Provider.md
│       ├── ADR-011-Electronics-Storefront-Template.md
│       ├── ADR-012-API-Versioning-and-OpenAPI-Contract-Gate.md
│       ├── ADR-013-Per-Item-Stock-Count-Lock-and-Observation.md
│       ├── ADR-014-Permanent-Completed-Checkout-Idempotency.md
│       ├── ADR-015-Same-Origin-SPA-Custom-Header-CSRF-Amendment.md
│       ├── ADR-016-Brevo-Transactional-Email-and-Suppression-Webhook.md
│       ├── ADR-017-HIBP-Circuit-Breaker.md
│       ├── ADR-018-Multi-Vertical-Commerce-Core-and-Catalog.md
│       ├── ADR-FE-001-React-Boundary-and-Same-Origin-Hosting.md
│       ├── ADR-FE-002-API-Contract-Ownership-and-Type-Generation.md
│       ├── ADR-FE-003-Browser-Session-and-CSRF-Integration.md
│       ├── ADR-FE-004-Tenant-Context-and-Client-Cache-Isolation.md
│       ├── ADR-FE-005-Routing-Error-Handling-and-SPA-Host-Contract.md
│       └── ADR-FE-006-Frontend-CI-and-Quality-Gates.md
├── 03-domain/
│   ├── Commerce-Lifecycle.md
│   └── Domain-Model.md
├── 04-api/
│   ├── API-Errors-and-Validation.md
│   ├── Frontend-API-Contract-Strategy.md
│   └── API-Reference.md
├── 05-data/
│   ├── Commerce-Data-Model-Review-and-Decision-Register.md
│   ├── Target-Data-Model-and-ERD.md
│   ├── Database-Architecture.md
│   ├── Data-Dictionary.md
│   ├── EF-Migrations.md
│   ├── Phase-7.1-Implementation-Readiness-Reviewed.md
│   ├── Phase-7.1-WP-00-Implementation-Prompt-Reviewed-v2.md
│   ├── Relationship-Integrity-Audit.md
│   ├── RetailFlow_Consolidated_Engineering_Execution_Pack_v1.0.md
│   └── WP-05-Architecture-Decision-Addendum.md
├── 06-security/
│   ├── ASVS-5.0-Security-Requirements-Matrix.md
│   ├── ASVS-MAP-QUALITY-01-R1-Independent-Review.md
│   ├── ASVS-MAP-QUALITY-01-Report.md
│   ├── OWASP-Verification-Matrix.md
│   ├── SEC-CODE-03-Rate-Limiting-Architecture-Decision.md
│   ├── SEC-SUPPLY-01-Supply-Chain-Security-Assessment.md
│   ├── Security-Architecture.md
│   ├── Security-Implementation-Update-2026-12-09.md
│   ├── SECURITY-ASSURANCE-PROGRAM.md
│   ├── Security-Assessment-and-Remediation-Plan.md
│   ├── Security-Gap-Register.md
│   ├── Security-Remediation-Backlog.md
│   ├── Security-Sign-Off.md
│   ├── Security-Hardening-Execution-2026-12-18.md
│   ├── Security-Test-Matrix.md
│   ├── Frontend-Session-and-CSRF-Integration.md
│   ├── Stage-2-Owner-Decisions.md
│   ├── Stage-2-Risk-Assessment-and-Architecture-Decisions.md
│   └── Threat-Model.md
├── 07-quality/
│   ├── CI-Pipeline.md
│   ├── Frontend-CI-Quality-Gates.md
│   └── Testing-Strategy.md
├── 08-operations/
│   ├── Configuration-Reference.md
│   ├── Deployment-Runbook.md
│   ├── Health-and-Operations.md
│   ├── Local-Development.md
│   └── Wave3-Production-Readiness-Runbooks.md
├── 09-traceability/
│   ├── Feature-Code-Test-Matrix.md
│   └── Frontend-Standards-Traceability-Matrix.md
├── 10-open-items/
│   └── Production-Gaps-and-Decision-Backlog.md
└── 11-references/
    ├── Frontend-Official-Documentation-Register.md
    └── Standards-and-References.md
```

## تحديث 2026-12-13 — Same-Origin Production Hosting (`WP-HOST-01` — `Verified`)

تم تنفيذ حزمة `WP-HOST-01` على فرع `feature/wp-host-01-react-publish-artifact` (PR `#46`) بعد دمج `main` (`b99b7f96c2f09b0fa2fd86bdf20185de28d27862`). التحقق المحلي بعد المزامنة نجح على Windows PowerShell `5.1.29683.1000` (`Test-PublishProduct.ps1` `9/9`، `publish-product.ps1` `60` ملف واجهة / `130` ملف نشر، و`PublishedArtifactIntegrationTests` `1/1` على LocalDB، وفحص Playwright ضد الـ publish output). كما نجح Push CI Run `49120550361` وPR CI Run `49120553963` على `b15fa46db6898122cc3c7f97a42ddf466245e01e`، بما فيها SQL Integration Shards الثلاثة وFrontend Quality Gates وWindows PowerShell 5.1 وPublish Artifact verification. تم رفع artifact بحجم أرشيف `30,965,965` bytes وSHA-256 `bdb9021ec75185b15dc33600e486390f1ed02ffa4fff71e707208d0d99f0487f`. وظيفة Frontend Browser E2E & Axe-Core كانت `Skipped` بشرط التفعيل، بينما نجح Playwright smoke المحلي. لا يشمل ذلك نشر Production أو اعتماد Gate E.

القرار يثبت فصل مصدر React عن ملفات الإنتاج، ويحدد تجميع `web/dist` داخل `wwwroot` في مجلد النشر `artifacts/publish/RetailFlow.Api/`، مع الإبقاء على `UseStaticFiles` في هذه المرحلة. لا يتضمن توسيع CSP أو تغيير API أو Authentication/CSRF أو قاعدة البيانات أو نشر التطبيق.

**حدود دليل CI:** التشغيل `49094358173` دليل تاريخي على فرع `feature/nexacore-storefront-catalog` فقط. أما إثبات WP-HOST-01 الحالي فهو Push Run `49120550361` وPR Run `49120553963` على commit `b15fa46db6898122cc3c7f97a42ddf466245e01e`.

## تحديث 2026-12-09

ابدأ من [`06-security/Security-Implementation-Update-2026-12-09.md`](./06-security/Security-Implementation-Update-2026-12-09.md) لقراءة التغييرات الأمنية الفعلية التي أُدخلت على المصدر، واختبارات الانحدار المضافة، والقيود التي ما زالت تحتاج بيئة Production أو تشغيل CI. لا تعتبر الحالات القديمة في الملفات التاريخية دليلاً على اكتمال الإصلاحات الجديدة.

## قواعد الحالة

- **Implemented:** يوجد تنفيذ في Product Host الأساسي `src/`، ويُشار إلى موضع الدليل.
- **Tested:** يوجد اختبار في `tests/` أو CI ينفّذ الاختبار؛ هذا لا يعني أن جميع ظروف الإنتاج قد اختُبرت.
- **Partially implemented:** التنفيذ موجود لكن هناك اعتماد أو سلوك مهم غير مكتمل/غير موصول.
- **Experimental:** الكود موجود تحت `experiments/` ولا يُعامل كجزء من Product Host.
- **Not found:** لم يظهر تنفيذ في الشجرة المفحوصة. لا يعني ذلك استحالة وجوده خارج هذا المستودع.
- **Open decision:** لا يكفي الكود لتحديد قرار المنتج أو التشغيل بصورة موثوقة.

## حدود الاعتماد

هذه النسخة Baseline توثيقية أولى. هي ليست Product Requirements Specification معتمدة من أصحاب المصلحة، ولا إثبات امتثال OWASP، ولا تقرير Penetration Test، ولا إثبات جاهزية Production. يجب مراجعة البنود المفتوحة في `10-open-items` وإقرارها قبل تحويل الوثائق إلى Baseline معتمد.

## تحديث 2026-12-18 — Frontend Engineering Modernization

تمت إعادة قراءة الواجهة الفعلية على `main` @ `b219b3da5294e64010a5dc8ea5e889f9aecef8aa`، وتسجيل خط الأساس وخطة العمل في [Frontend-Modernization-Plan.md](./02-architecture/Frontend-Modernization-Plan.md). أول شريحة تنفيذية تقوّي التحقق من وجهات API والتنقل بعد تطبيع URL، دون تغيير عقد الجلسة أو CSRF أو تصميم الواجهة. التغييرات على فرع `feature/frontend-url-boundary-hardening`؛ لا دمج أو نشر ضمن هذه الحزمة.

## تحديث 2026-12-19 — تدقيق الأمان وتشديد حدود مسارات MFA والدعوات

بناءً على التدقيق الأمني الشامل على `main` @ `b8157c18579f682ca430f66e76ffbc5b9b8bac51` (فرع الإصلاح `feature/security-mfa-ratelimit-sync`)، تم توسيع `IsSensitiveAuthPath` في `src/RetailFlow.Api/Hosting/ProductHostExtensions.cs` ليشمل `/auth/mfa/` و`/auth/accept-invitation` ضمن `AuthPermitLimit` في `GlobalLimiter` (استناداً إلى OWASP Multifactor Authentication Cheat Sheet وتوثيق ASP.NET Core `PartitionedRateLimiter`)، مع إضافة اختبار انحدار في `tests/RetailFlow.Api.IntegrationTests/SecurityHardeningVerificationTests.cs`. تبقى بوابات الإنتاج التشغيلية (Redis المُدار، شهادات Data Protection وTLS، SIEM/OTLP، حماية فرع `main`، واختبارات الحمل `k6`) مفتوحة حتى التزويد الفعلي.
