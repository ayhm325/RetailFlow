# فهرس وثائق الأمن — RetailFlow (`doc/06-security/`)

## Current execution record — 2026-12-20

The latest bounded security work package is [SEC-BACKUP-01 — Backup Metadata, File Boundary & Retention Hardening](./SEC-BACKUP-01-Implementation-Record-2026-12-20.md). It was merged into `main` at `c0f531d8500f70be92768b1e7ebb41c9cec822d6` (PR #77), where [RetailFlow CI #50607218695](https://github.com/ayhm325/RetailFlow/actions/runs/50607218695) and [Security & Supply Chain #50607218696](https://github.com/ayhm325/RetailFlow/actions/runs/50607218696) completed successfully for push-triggered jobs. Follow-up code hygiene fixes (`BACKUP_LOG_RETENTION_DAYS`, `SQLCMDPASSWORD` in SQL Server healthcheck, and `GRANT CREATE DATABASE` rationale) are on branch `security/code-hygiene-2026-12` (not merged yet, not a production sign-off).

## Current execution record — 2026-12-18

راجع [Security-Hardening-Execution-2026-12-18.md](./Security-Hardening-Execution-2026-12-18.md) لمعرفة ما نُفذ على فرع التحصين، نتائج CI الفعلية، وما بقي من أدلة Production وGitHub settings. حالة المشروع ما زالت **Not Ready for Production Security Sign-off** حتى اكتمال تلك البوابات.


**Current repository pointer (2026-12-22):** `main` @ `0bab05785b023bc61ba203d3b2c6788e58c42a73`. This is a documentation synchronization pointer only, not a new security assessment. The latest bounded backup implementation evidence remains pinned to its own merge/feature SHAs below; no new ASVS row-by-row reassessment, penetration test, live infrastructure verification, or production sign-off was performed by this documentation update. The decision remains **Not Ready for Production Security Sign-off**.

> **قاعدة القراءة:** الكود والاختبارات الفعلية في `src/` و`tests/` و`web/` و`.github/workflows/` هي المرجع التنفيذي. الوثائق في القسم (1) تعكس الوضع الحالي والمحدّث، بينما تبقى وثائق القسم (3) سجلات تاريخية محفوظة للأثر التدقيقي مع تنبيه مصالحة في أعلى كل منها.

---

## 1. المراجع الحية للوضع الحالي (Start Here — Current Living Docs)

| الوثيقة | الغرض |
|---|---|
| [Security-Assessment-and-Remediation-Plan.md](./Security-Assessment-and-Remediation-Plan.md) | التقييم الأمني المرجعي وخطة المعالجة (`R-01`–`R-15`) |
| [SEC-BACKUP-01-Implementation-Record-2026-12-20.md](./SEC-BACKUP-01-Implementation-Record-2026-12-20.md) | تنفيذ تحصين Manifest/State ومسارات النسخ والـ Retention ودليل CI والنواقص التشغيلية |
| [Security-Sign-Off.md](./Security-Sign-Off.md) | بوابة الاعتماد الأمني وحالة الجاهزية للإنتاج (`Not Ready for Production Security Sign-off`) |
| [Security-Architecture.md](./Security-Architecture.md) | معمارية الأمن والهوية ومخططات التدفق وحدود الثقة |
| [Security-Test-Matrix.md](./Security-Test-Matrix.md) | مصفوفة الاختبارات الأمنية ونتائج التنفيذ الفعلية |
| [Threat-Model.md](./Threat-Model.md) | نموذج التهديدات (`STRIDE` + `OWASP API Top 10`) |
| [Production-Gaps-and-Decision-Backlog.md](../10-open-items/Production-Gaps-and-Decision-Backlog.md) | سجل فجوات الإنتاج والقرارات المفتوحة |
| [Incident-Response-Runbook.md](../08-operations/Incident-Response-Runbook.md) | دليل الاكتشاف والاحتواء وتدوير الأسرار والاستجابة للحوادث |

---

## 2. مواصفات القرارات والمكونات الأمنية (Component & Integration Specs)

| الوثيقة | النطاق |
|---|---|
| [Frontend-Session-and-CSRF-Integration.md](./Frontend-Session-and-CSRF-Integration.md) | عقد الجلسات و`X-CSRF: 1` و`IsSameOriginIfPresent` و`Clear-Site-Data` مع React SPA |
| [Merchant-MFA-End-to-End-Implementation.md](./Merchant-MFA-End-to-End-Implementation.md) | تدفق TOTP MFA الإلزامي لـ `MerchantOwner` وعزل تحدي ما قبل المصادقة |
| [SEC-CODE-03-Rate-Limiting-Architecture-Decision.md](./SEC-CODE-03-Rate-Limiting-Architecture-Decision.md) | معمارية تحديد المعدل الموزع (`RedisAccountRateLimiter` + `RedisHttpPartitionRateLimiter`) |
| [SEC-SUPPLY-01-Supply-Chain-Security-Assessment.md](./SEC-SUPPLY-01-Supply-Chain-Security-Assessment.md) | تقييم أمن سلسلة التوريد (`.NET` + `web/` CodeQL, SBOM, `npm audit`, Gitleaks) |

---

## 3. السجلات التاريخية والمصفوفات المرجعية (Historical Audit Trail — Reconciled)

| الوثيقة | الملاحظة |
|---|---|
| [SECURITY-ASSURANCE-PROGRAM.md](./SECURITY-ASSURANCE-PROGRAM.md) | ميثاق برنامج الضمان الأمني وحوكمته |
| [Stage-2-Owner-Decisions.md](./Stage-2-Owner-Decisions.md) | قرارات مالك المنتج المعتمدة (`D-01`–`D-08`) |
| [Stage-2-Risk-Assessment-and-Architecture-Decisions.md](./Stage-2-Risk-Assessment-and-Architecture-Decisions.md) | تقييم مخاطر Stage 2 التاريخي (`2026-12-04`) |
| [ASVS-5.0-Security-Requirements-Matrix.md](./ASVS-5.0-Security-Requirements-Matrix.md) | مصفوفة `OWASP ASVS 5.0.0` (`345` متطلباً — تتطلب إعادة تدقيق شاملة في Stage 5) |
| [ASVS-MAP-QUALITY-01-Report.md](./ASVS-MAP-QUALITY-01-Report.md) | تقرير تدقيق Stage 1 التاريخي |
| [ASVS-MAP-QUALITY-01-R1-Independent-Review.md](./ASVS-MAP-QUALITY-01-R1-Independent-Review.md) | مراجعة R1 المستقلة التاريخية |
| [OWASP-Verification-Matrix.md](./OWASP-Verification-Matrix.md) | مصفوفة التحقق المستندة إلى OWASP |
| [Security-Gap-Register.md](./Security-Gap-Register.md) | سجل الفجوات التاريخي مع مصالحة `2026-12-16` |
| [Security-Remediation-Backlog.md](./Security-Remediation-Backlog.md) | خطة المعالجة التاريخية مع مصالحة `2026-12-16` |
| [Security-Implementation-Update-2026-12-09.md](./Security-Implementation-Update-2026-12-09.md) | سجل تحديثات `2026-12-09` (Health, `If-Match`, Web Supply Chain) |
