# حالة الاعتماد الأمني (Security Sign-Off & Readiness Gate)


> **مصالحة مصدر 2026-12-09:** هذه الوثيقة تتضمن لقطة أقدم من `RetailFlow-Audit.zip`، وليست دليلاً على حالة الأرشيف الحالي. المصدر الحالي يضم React/TypeScript في `web/`، ويحمل تحديثات Health وIf-Match وSupply Chain في [Security-Implementation-Update-2026-12-09.md](./Security-Implementation-Update-2026-12-09.md). لا تُعد أرقام ASVS أو حالات CI القديمة إعادة تحقق حالية؛ لا يوجد `.git` داخل ZIP ولا تم تشغيل الاختبارات في بيئة هذه المراجعة.

## Repository pointer reconciliation — 2026-12-22

Current code pointer: `main` @ `0bab05785b023bc61ba203d3b2c6788e58c42a73`. This does not constitute a new production control review, live-environment check, restore drill, external penetration test, or ASVS reassessment. The evidence below remains tied to its recorded commit and workflow run. **Decision remains Not Ready for Production Security Sign-Off.**

## Current hardening status — 2026-12-20 (SEC-BACKUP-01 merged; hygiene fixes on work branch; not a release sign-off)

- **Merged `main` baseline:** `c0f531d8500f70be92768b1e7ebb41c9cec822d6` (PR #77 merged `SEC-BACKUP-01` / `feature/security-backup-integrity-phase1`).
- **CI on `main` @ `c0f531d`:** [RetailFlow CI #50607218695](https://github.com/ayhm325/RetailFlow/actions/runs/50607218695) succeeded (Backup Ops, .NET, SQL Integration, Redis, Frontend, Playwright/Axe-Core, publish verification). [Security & Supply Chain #50607218696](https://github.com/ayhm325/RetailFlow/actions/runs/50607218696) succeeded for Gitleaks, .NET/Web SBOM, and npm audit; Dependency Review and PR-only Security Gate were skipped because the event was `push`.
- **Follow-up code hygiene branch (`security/code-hygiene-2026-12`, not merged yet):**
  - `scripts/ops/retention-sql.sh`: enforces separate `BACKUP_LOG_RETENTION_DAYS` (with validation), transitively protects predecessor `LOG` backups and referenced `FULL` bases across retention chains, and fails closed with `retailflow_backup_chain_validation_status=0` when an active `LOG` LSN gap is detected; covered by Tests `10a–10e` and `11a–11h` in `scripts/tests/test-backup-ops.sh`.
  - `deploy/docker-compose.prod.yml`: SQL Server healthcheck switched from `sqlcmd -P` to `SQLCMDPASSWORD`.
  - `deploy/sql/init-least-privilege.sql`: documents Microsoft Learn KB 4502458 rationale for retaining `GRANT CREATE DATABASE` on `retailflow_backup` while `RESTORE VERIFYONLY` runs under the same identity.
  - **Open in code/supply-chain:** `Dockerfile` base-image digest pinning (requires registry digest lookup), CodeQL Default Setup language verification in GitHub settings, and `main` ruleset review.
- **Verification on `security/code-hygiene-2026-12`:** Linux CI Backup Operations Security & Integrity Tests passed **`43/43`** (including `Test 5e` POSIX symlink check). Locally on Windows Git Bash, `bash -n` passed (`0`) and `test-backup-ops.sh` passed `42/43` (Test `5e` only fails on Windows where `ln -s` does not create a POSIX symlink without symlink privileges). New Tests `11i–11k` cover reversed/cyclic LSNs and 40-digit LSN chains.
- **Code finding addressed (SEC-BACKUP-01):** Manifest and schedule-state files are parsed as bounded data, not sourced as shell; Manifest paths are constrained, retention shares the backup lock and preflights all records, and invalid metadata prevents new FULL/DIFF backups while the validation metric is exposed. See [SEC-BACKUP-01](./SEC-BACKUP-01-Implementation-Record-2026-12-20.md).
- **Decision:** **Not Ready for Production Security Sign-Off.** Shared-volume metadata authenticity, SQL backup certificate/Database Master Key provisioning, SQL Server TLS/CA trust, Data Protection certificate custody/recovery, off-site immutability, live restore/RPO/RTO evidence, SIEM ingestion/alerting, external penetration testing, and full ASVS 5.0.0 Level 2 reassessment remain open. No production deployment is authorized by this record.

## Current hardening status — 2026-12-18 (work branch; not a release sign-off)

- **Review baseline:** `main` @ `b219b3da5294e64010a5dc8ea5e889f9aecef8aa`; work branch `security/production-security-hardening-2026-12`.
- **Code changes in the work branch:** non-Development Redis TLS + named ACL validation; external managed Redis Production Compose configuration; filtered security OTLP log export and authenticated HTTPS Collector egress; required Browser E2E job; new active supply-chain workflow identity; per-run TLS/ACL Redis for Product Host Production E2E.
- **Supply-chain evidence:** Run `50159343200` completed successfully on `25a4a1fb5c9f2d1bb65d7bcd06e9a3c33559a6cc`: Gitleaks, .NET SBOM, Web SBOM, and npm audit succeeded. npm audit found `0` vulnerabilities at the configured `high` threshold. Dependency Review was skipped because this was a push, not a pull request. This run predates later documentation and CI Redis ACL refinement commits; current-head rerun is required.
- **Latest-head evidence at record update:** RetailFlow CI Run `50159615841` was pending and Security/Supply Chain Run `50159616036` was queued on `28134eb1d8e632b61933896123990485167426fc`. Neither may be marked successful until GitHub reports completion.
- **CodeQL:** The advanced upload jobs were removed because GitHub rejected the SARIF uploads while CodeQL Default Setup is enabled. CodeQL must be confirmed in repository settings for both C# and JavaScript/TypeScript; this workflow deliberately does not claim to run CodeQL.
- **Existing security findings reconciled:** `SEC-007` (Merchant MFA session assurance) and `SEC-009` (PlatformAdminEnrollment separation) already have supporting code/tests and were stale as open findings; see [Security-Hardening-Execution-2026-12-18.md](./Security-Hardening-Execution-2026-12-18.md).

**Decision:** **Not Ready for Production Security Sign-off.** This branch is not merged; latest CI was not yet complete; real managed Redis, SIEM, Data Protection certificate custody/restore, SQL production controls, GitHub branch rules, load/restore drills, independent ASVS review, external penetration testing, and Jordan PDPL legal review remain open. No ASVS Level 2 certification or security guarantee is claimed.

---
## Current codebase status — 2026-12-16 (supersedes the historical status below)

- **Codebase & CI hardening (`2026-12-09`..`2026-12-16`):**
  - Health diagnostic disclosure restricted to MFA-protected `PlatformAdmin` (`/health/ready/details`); `/health/ready` rate-limited per IP; `/health/live` exempt.
  - Strict RFC 9110 `If-Match` parsing/evaluation unified across Cart, Orders, Categories, Products, Inventory, and Delivery Zones.
  - Supply-chain workflow (`.github/workflows/security-supply-chain.yml`) includes `npm audit`, web CycloneDX SBOM, and CodeQL `javascript-typescript` + `csharp` on SHA-pinned Node 24 actions.
  - `MerchantOwner` mandatory TOTP MFA (`MfaChallenges`, `PlatformSecurity:RequireMerchantMfa = true`) implemented and verified.
  - `WP-SEC-A..E` & Stage 5 hardening (`2026-12-16`): Login-CSRF `IsSameOriginIfPresent` + `X-CSRF: 1`; nested BOLA/BFLA/BOPLA route matrix (`RouteAuthorizationMatrixTests`); distributed `GlobalLimiter` (`RedisHttpPartitionRateLimiter`); `Clear-Site-Data` on logout; OpenTelemetry OTLP exporter (`ObservabilitySetup.cs`, `ObservabilityHardeningTests` `3/3`, `deploy/otel-collector-config.yaml`); OpenAPI route/method contract gate (`ADR-012`, `OpenApiContractInventoryTests` `1/1`); Brevo transactional email + suppression webhook (`ADR-010`/`ADR-011`); hardened production `deploy/docker-compose.prod.yml` + `k6` load test (`scripts/load-tests/retailflow-load-test.js`).
- **Decision:** **Not Ready for Production Security Sign-off** and **not an ASVS Level 2 attestation**. Live production provisioning (Data Protection X.509 certificate & Restore Drill execution, SQL Server TLS/TDE/Audit/Least Privilege/`Gate E`, live multi-instance Redis, Brevo custom domain `SPF/DKIM/DMARC`, live SIEM ingestion endpoint, `D-05` Passkeys/WebAuthn PoC & implementation, live staging load test execution, full Stage 5 ASVS 5.0.0 row-by-row re-audit, and Jordan PDPL legal review) remain open.

---


**المعيار المرجعي:** `OWASP ASVS 5.0.0` (`v5.0.0_release`, `345` متطلباً عبر `V1–V17`؛ الهدف المعتمد من المالك: **Level 2**)
**الفرع / Commit المرجعي:** `feature/wp-b-supply-chain` (`1a20b7a6d95e46837a7afdd270742c3213be1dcd`)
**تاريخ التقييم:** `2026-12-04`

---

## 1. القرار والحالة العامة (Overall Verification & Readiness)

- **تصنيف الحالة الحالية:** **`Partially Verified`**
- **حالة الامتثال لـ OWASP ASVS 5.0.0:** **غير معتمد (Not Certified)** — بعد إعادة احتساب صفوف مصفوفة `ASVS 5.0.0` (`345` متطلباً، نطاق **`Applicable` L1+L2 = `178` متطلباً**): **`58 Verified`**، **`116 Partially Verified`**، **`4 Not Implemented`** *(وإجمالاً عبر الـ 345: `59 Verified`، `184 Partially Verified`، `4 Not Implemented`، `98 Not Started`؛ دون احتساب `Conditional`/`Not Applicable` ضمن `Verified`)*.
- **قرار الجاهزية للإنتاج:** **Not Ready for Production** — تم تنفيذ واختبار ضوابط Stage 2 (`D-01`–`D-04`، TOTP لـ `PlatformAdmin`، و`RetailFlow.Audit.Merchant`) محلياً **باستثناء التنفيذ الحي لـ Redis متعدد الـ Instances** (حيث اختُبر محلياً سلوك الفشل المغلق `503` وبنية سكربت Lua فقط)؛ وتبقى بوابات `P0` التشغيلية (`GAP-004`, `GAP-009` لـ Passkeys وSMTP المُدار, `GAP-011`) و`GAP-015` (OTLP/SIEM) و`GAP-018` مفتوحة.

---

## 2. حالة الأدلة وخط الـ CI

| المصدر | النطاق | الحالة الدقيقة |
|---|---|---|
| **GitHub Actions CI (`main` @ `69df5f31`, `e46d3025`)** | `PR #33` (`83aaaf0` → `main` `69df5f31`): CI Run `47301709848` (`completed` / `success`) & Supply Chain Run `47301709802` (`completed` / `success`); `e46d3025`: Supply Chain Run `47299129138` (`completed` / `success`) | **Passed on `main` (`69df5f31` PR #33)** *(WP-A PR #34 @ `c495e9d` وWP-B بانتظار اكتمال CI النهائي)* |
| **Local Unit Tests** | `RetailFlow.Domain.UnitTests` | **Passed: 27/27** (0 Failed, 0 Skipped). |
| **Local SQL Integration Tests (Targeted)** | `SecurityBaselineRemediationTests`, `ProductHostIntegrationTests`, `DataProtectionHardeningTests`, `PlatformAdminMfaHardeningTests`, `OwaspApiSecurityIntegrationTests`, `PasswordPolicyHardeningTests` على SQL Server `.` | **Passed: 54/54** (0 Failed, 0 Skipped). |
| **NuGet Vulnerability Scan** | `dotnet list package --vulnerable --include-transitive` (بما يشمل `StackExchange.Redis` `3.5.0`) | **Passed: 0 vulnerable packages** (clean result). |

---

## 3. ملخص الضوابط والاعتماد المطلوب

- **ضوابط منفذة ومختبرة برمجياً محلياً:**
  - **D-01 (Rate Limiting):** `RedisAccountRateLimiter` (`StackExchange.Redis` `3.5.0`، سكربت Lua ذري لنافذة منزلقة مع TTL، مفاتيح `HMAC-SHA256`، ترويسة `Retry-After`، فشل مغلق `503` في Production عند تعذر Redis؛ و`InMemoryAccountRateLimiter` فقط عند `RateLimiting:UseRedis=false` أو خارج Production دون Redis). *ملاحظة:* لم يُختبر خادم Redis حي محلياً (تم اختبار `503` عند عدم الاتصال وبنية سكربت Lua فقط في `SecCode03RateLimitingTests`).
  - **D-02 (كلمات المرور وHIBP):** سياسة `15..128` نقطة ترميز Unicode (`Rune`)، تطبيع `NFC`، توافق التجزئات القديمة غير المطبّعة بإرجاع `SuccessRehashNeeded`، وفحص HIBP Online k-Anonymity (`Add-Padding: true`، مهلة افتراضية `5s`، فشل مغلق `ServiceUnavailable` في `SecCode05RBreachedPasswordTests` و`PasswordPolicyHardeningTests`).
  - **D-03 + D-04 (تأكيد البريد ومنع التعداد):** `RequireConfirmedEmail = true`، مسار `/auth/register` يعيد دائماً `200 OK` برسالة عامة غير كاشفة دون إصدار جلسة قبل التأكيد، جدولة `EmailConfirmation` في `EmailOutbox`، وإرجاع `null` للبريد المكرر دون إنشاء حساب أو جلسة أو إغراق Outbox (`D03D04EmailConfirmationAndEnumerationTests`).
  - **D-05 / D-06:** فرض TOTP لـ `PlatformAdmin` (Passkeys مؤجلة)، والإبقاء على `EmailOutbox` + `SmtpEmailSender`.
  - **سجلات تدقيق التاجر:** سجلات `RetailFlow.Audit.Merchant` المهيكلة عبر عمليات التاجر في `MerchantEndpoints.cs` (`MerchantAuditLoggingTests`).
  - **الضوابط الأساسية المسبقة:** `PBKDF2-SHA512 220k`، `SqlSessionTicketStore` المشفر، عزل المستأجرين، حدود `1 MiB`، `Cache-Control: no-store`، وتصلب كوكيز المصادقة.
- **ضوابط جزئية أو ناقصة الدليل / معلقة قبل الإنتاج:** التحقق الحي لخادم Redis متعدد الـ Instances و`KnownProxies`/Edge WAF (`D-01`)، Passkeys (`D-05`)، استبدال `SmtpEmailSender` بمزود مُدار (`D-06`)، `GAP-015` (OTLP/SIEM)، `GAP-018` (Load tests)، وبوابات الإنتاج `GAP-004`/`GAP-009`/`GAP-011`.
- **حالة Stage 2 & Stage 3:** **Stage 2 — Formally Closed (`2026-12-04`, Product Owner Authorized)**؛ حزمة **Wave 1** مدمجة في `main` (`69df5f31`)، وضوابط **Wave 2** (`D-01`–`D-04` + `RetailFlow.Audit.Merchant`) منفذة ومختبرة محلياً على `feature/wp-b-supply-chain` (`1a20b7a6`)، وتبقى حالة الإنتاج **`Not Ready for Production`**.
