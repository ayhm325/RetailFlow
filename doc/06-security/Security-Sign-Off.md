# حالة الاعتماد الأمني (Security Sign-Off & Readiness Gate)


> **مصالحة مصدر 2026-12-09:** هذه الوثيقة تتضمن لقطة أقدم من `RetailFlow-Audit.zip`، وليست دليلاً على حالة الأرشيف الحالي. المصدر الحالي يضم React/TypeScript في `web/`، ويحمل تحديثات Health وIf-Match وSupply Chain في [Security-Implementation-Update-2026-12-09.md](./Security-Implementation-Update-2026-12-09.md). لا تُعد أرقام ASVS أو حالات CI القديمة إعادة تحقق حالية؛ لا يوجد `.git` داخل ZIP ولا تم تشغيل الاختبارات في بيئة هذه المراجعة.

## Current codebase status — 2026-12-16 (supersedes the historical status below)

- **Codebase & CI hardening (`2026-12-09`..`2026-12-16`):**
  - Health diagnostic disclosure restricted to MFA-protected `PlatformAdmin` (`/health/ready/details`); `/health/ready` rate-limited per IP; `/health/live` exempt.
  - Strict RFC 9110 `If-Match` parsing/evaluation unified across Cart, Orders, Categories, Products, Inventory, and Delivery Zones.
  - Supply-chain workflow (`.github/workflows/security-supply-chain.yml`) includes `npm audit`, web CycloneDX SBOM, and CodeQL `javascript-typescript` + `csharp` on SHA-pinned Node 24 actions.
  - `MerchantOwner` mandatory TOTP MFA (`MfaChallenges`, `PlatformSecurity:RequireMerchantMfa = true`) implemented and verified.
  - `WP-SEC-A..E` (`2026-12-16` on `feature/merchant-dashboard-completeness`): Login-CSRF `IsSameOriginIfPresent` enforced on all unsafe routes + `X-CSRF: 1` on `/auth/mfa/enroll/setup` & `/auth/mfa/cancel` (`AnonymousAuthCsrfAndContentTypeTests` `1/1`); nested BOLA/BFLA/BOPLA route matrix verified (`RouteAuthorizationMatrixTests` `1/1`); `GlobalLimiter` distributed via `RedisHttpPartitionRateLimiter` with HMAC-SHA256 IP keys (`RedisHttpPartitionRateLimit_*` + `OwaspApiSecurityIntegrationTests` `14/14`); `Clear-Site-Data: "cookies", "storage"` on logout (`CookieSecurityHardeningTests` + `ResponseCachingSecurityTests` `10/10`); OpenAPI core route inventory verified (`OpenApiContractInventoryTests` `1/1`); `Incident-Response-Runbook.md` added; `RetailFlow.Domain.UnitTests` `72/72` passed.
- **Decision:** **Not Ready for Production Security Sign-off** and **not an ASVS Level 2 attestation**. Production provisioning (Data Protection X.509 certificate & Restore Drill, SQL Server TLS/TDE/Audit/Least Privilege/`Gate E`, live multi-instance Redis, SMTP/DNS `SPF/DKIM/DMARC`, OTLP/SIEM exporter wiring, `D-05` Passkeys, `D-06` managed email provider, load testing, CI `frontend-e2e` PR run, and Jordan PDPL legal review) remain open.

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
