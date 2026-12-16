# Stage 2 — تقييم المخاطر والقرارات المعمارية الأمنية (Risk Assessment & Architecture Decisions)

> **Historical snapshot — 2026-12-04 (reconciled 2026-12-16):** This Stage 2 assessment refers to branch `feature/wp-b-supply-chain` and commit `1a20b7a6d95e46837a7afdd270742c3213be1dcd`. It is retained as a decision/evidence history, not as the current source or CI status. Subsequent work through `2026-12-16` closed `SEC-CODE-07` (`Cache-Control: no-store` + `Clear-Site-Data`), `SEC-SUPPLY-02` (`web/` CodeQL/SBOM/npm audit), `MerchantOwner` MFA, Login-CSRF protection, and distributed `GlobalLimiter`. Read [Security-Assessment-and-Remediation-Plan.md](./Security-Assessment-and-Remediation-Plan.md) and [Security-Sign-Off.md](./Security-Sign-Off.md) for current status.


**البرنامج:** RetailFlow Security Assurance Program — Stage 2  
**الفرع / Commit المرجعي:** `feature/wp-b-supply-chain` @ `1a20b7a6d95e46837a7afdd270742c3213be1dcd`  
**الهدف المعتمد:** `OWASP ASVS 5.0.0 — Level 2`  
**تاريخ التحديث:** `2026-12-04`  
**الحالة:** **Stage 2 — Formally Closed (`2026-12-04`, Product Owner Authorized)** — تم تنفيذ واختبار ضوابط Wave 2 الأساسية (`D-01` `RedisAccountRateLimiter` باستثناء Redis الحي، `D-02` `15..128` `Rune` + NFC + HIBP fail-closed، `D-03`/`D-04` `RequireConfirmedEmail=true` + `/auth/register` غير الكاشف، و`RetailFlow.Audit.Merchant`) محلياً على `feature/wp-b-supply-chain`؛ وتبقى حالة الإنتاج **`Not Ready for Production`**. *(السجل القانوني للقرارات: [Stage-2-Owner-Decisions.md](./Stage-2-Owner-Decisions.md))*.

---

## 1. النتائج الكبرى المرتبة حسب المخاطر (Ranked Major Findings)

| الترتيب | المعرف / الفجوة | الخطورة | السبب الجذري (Root Cause) | أثر الأعمال (Business Impact) | المالك المقترح |
|---|---|---|---|---|---|
| **1** | **`SEC-CODE-03`** (`ASVS V4.2.1`, `V6.3.1`, `V6.3.2`, `V15.3.4`) | **Medium-High** | منفذ: `RedisAccountRateLimiter` (`StackExchange.Redis` `3.5.0`, سكربت Lua ذري لنافذة منزلقة مع TTL, مفاتيح `HMAC-SHA256`, `503` fail-closed في Production). **المتبقي:** اختبار خادم Redis حي متعدد الـ Instances، وضبط `KnownProxies` وEdge/WAF. | عدم التحقق الحي عبر Instances أو تزوير `X-Forwarded-For` خلف بروكسي غير مضبوط. | Security Engineering Lead + Product Owner |
| **2** | **`GAP-011`** (`ASVS V12.1.1`, `V14.1.1`, `V14.2.1`) | **Critical (P0)** | `D-07` معتمد كتوجّه (`Deferred — Stage 3`): غياب تعريف هويات DB (`Runtime`/`Migration`/`Backup`/`DBA` بأقل صلاحية)، وفرض SQL TLS (`TrustServerCertificate=False`) وعزل الشبكة، وTDE، و`SQL Audit`، و`CIS Benchmark`، وRestore Drills الفعلية؛ مع تأجيل الاستضافة والطبعة و`RPO`/`RTO`. | تسرب قاعدة البيانات أو فقدانها دون خطة استعادة مجربة، أو اختراق واسع عبر صلاحيات DB مفرطة. | Infrastructure / DB Ops + Product Owner |
| **3** | **`GAP-004`** (`ASVS V11.3.1`, `V11.3.2`) | **Critical (P0)** | الكود جاهز (`DataProtectionSetup.cs`)، و`D-07` معتمد كتوجّه (`Deferred — Stage 3`) لفصل أصول المفاتيح والشهادات الستة وإلزام شهادة X.509 ونسخها واستعادتها المستقلة عبر Instances. | فقدان مفاتيح تشفير الجلسات وأسرار TOTP عند إعادة النشر أو تلف الشهادة. | Infrastructure Ops + Product Owner |
| **4** | **`GAP-009`** (`ASVS V6.1.1`, `V6.3.3–4`, `V6.4.1/3/4`, `V6.5.1–5`) | **Critical (P0)** | منفذ: `RequireConfirmedEmail = true` (`D-03`) وفرض TOTP لـ `PlatformAdmin`؛ بينما يبقى Passkeys (`D-05`) واستبدال `SmtpEmailSender` بمزود مُدار مع Webhooks ومراجعة PDPL (`D-06`) مؤجلين. | اختطاف حساب `PlatformAdmin` عبر التصيد (لغياب Passkeys) أو تعطل تتبع التسليم الإنتاجي. | Product Owner + Security Engineering Lead |
| **5** | **`SEC-CODE-07`** (`ASVS V14.3.2`, `V14.3.1`) | **High (P0/P1)** | غياب ترويسة `Cache-Control: no-store` على استجابات API الحساسة المصادق عليها (`V14.3.2` — معالجة إلزامية)؛ بينما يظل `Clear-Site-Data` على `/logout` (`V14.3.1`) قرار تصميم منفصلاً يعتمد على حالة المتصفح وبناء React SPA. | بقاء بيانات حساسة (طلبات، سلة، بيانات تاجر) في ذاكرة التخزين المؤقت للمتصفح أو بروكسي مشترك. | Implementation Agent (Stage 3) |
| **6** | **`GAP-015`** (`ASVS V14.1.1`, `V16.2.2/5`, `V16.3.2`, `V16.4.2/3`) | **Medium-High (P1)** | السجلات محلية في `ILogger` فقط؛ و`D-08` معتمد كتوجّه (`Deferred — Stage 3`) لإتمام Data Inventory وجدول الاحتفاظ ومحو النسخ الاحتياطية وحوكمة المعالجين والنقل وتقييم `DPO`/`DPIA` والاستجابة للخرق (`24h`/`72h`) وتنقيح السجلات و`HMAC` وSIEM. | تعذر اكتشاف الاختراقات أو مخالفة التشريع الأردني لحماية البيانات أو فقدان سلامة الأدلة. | Security Engineering Lead + Ops + Legal |
| **7** | **`SEC-CODE-05-R`** (`ASVS V6.2.4`) | **Low (Implemented)** | منفذ ومختبر: `15..128` `Rune`، تطبيع `NFC`، `SuccessRehashNeeded` للتجزئات غير المطبّعة، وHIBP k-Anonymity (`Add-Padding: true`, مهلة `5s`, فشل مغلق). | رفض التسجيل/التغيير عند تعطل HIBP في الإنتاج (سلوك `fail-closed` مقصود). | Security Engineering Lead + Product Owner |
| **8** | **`SEC-SUPPLY-02`** (`ASVS V13.4.1`, `V15.2.1`, `V15.2.4`) | **Medium (P1)** | فحص NuGet بالـ CI يعتمد `grep` النصي؛ غياب `packages.lock.json` وSecret Scanning وSBOM وCodeQL وAction SHA pinning. | مخاطر سلسلة التوريد البرمجية وتبعيات غير حتمية. | Implementation Agent + Repo Owner |
| **9** | **`SEC-CODE-06-T` & `SEC-CODE-02-T`** (`ASVS V3.3.1–5`, `V4.2.1`) | **Medium (P1)** | غياب اختبارات `Set-Cookie` التفصيلية (`HttpOnly`, `SameSite`, `Secure`, `<=4096`)، ووجود `ExternalScheme`/`TwoFactorRememberMeScheme` غير مستخدمة، وغياب اختبارات chunked `413` و`>500` حرف. | انحراف صامت في إعدادات الكوكي أو قبول حمولات chunked غير محدودة. | Implementation Agent (Stage 3) |
| **10** | **`GAP-018` & `GAP-006`** (`ASVS V3.*`, `V15.4.*`) | **Medium (P1 / Conditional)** | غياب اختبارات الحمل (`P95/P99/Deadlocks`) وغياب React SPA (`IAntiforgery` + HTML CSP + Playwright). | مخاطر الأداء تحت الضغط وثغرات المتصفح عند بناء الواجهة مستقبلاً. | QA / Frontend + Implementation Agent |

---

## 2. القرارات المعمارية والبدائل المرفوضة (ADRs & Rejected Alternatives)

1. **`SEC-CODE-03` (`D-01`: `Owner Approved — Architecture Direction` | التنفيذ: `Deferred — Stage 3`):**
   - **التوجه المعتمد:** معمارية متعددة الطبقات: (1) Edge/WAF وDDoS؛ (2) سياسات ASP.NET Core لكل endpoint (دون اعتبار العدادات المحلية بالذاكرة إنفاذاً موزعاً)؛ (3) عدادات موزعة عبر Instances (**Redis كتوجه مفضل** أو **Managed API Gateway / خدمة مشتركة كبديل مقبول** رهن التوافق والتوافر والتكلفة وسلوك الفشل وPoC)؛ (4) إبقاء Identity Lockout (`5/15m`) وMFA Lockout (`5/15m`) دون تكرار عدادات SQL، وإضافة ضوابط مستقلة (`Per-IP`, `Per-Account`, `Per-Store/Tenant`, `Per-Endpoint/Cost` + `HMAC` دون بريد نصي) لـ `register`, `reset-password`, `confirm-email`, `resend-confirmation`, و`Store APIs` ([Stage-2-Owner-Decisions.md](./Stage-2-Owner-Decisions.md) `D-01` و[SEC-CODE-03-Rate-Limiting-Architecture-Decision.md](./SEC-CODE-03-Rate-Limiting-Architecture-Decision.md)).
   - **البدائل المرفوضة:** (أ) الإبقاء على الذاكرة المحلية فقط؛ (ب) تكرار عداد SQL لـ `login`/`MFA` فوق Lockout الموجود؛ (ج) فرض خوارزمية أو عتبة رقمية واحدة لجميع المسارات. *(الحدود الرقمية ومزودو البنية/الاستضافة و`KnownProxies` مؤجلة لـ Stage 3)*.
2. **`SEC-CODE-07` (`Cache-Control: no-store`):**
   - **القرار المقترح:** فرض `Cache-Control: no-store` على استجابات API الحساسة المصادق عليها كمعالجة إلزامية (`V14.3.2`)؛ والتعامل مع `Clear-Site-Data` كقرار تصميم منفصل يعتمد على حالة المتصفح وبناء React SPA.
3. **`SEC-CODE-05-R` (`D-02`: `Owner Approved — Security Policy & Architecture Direction` | التنفيذ: `Deferred — Stage 3`):**
   - **السياسة والتوجه المعتمد:** حد أدنى موحد `15 Unicode Code Points` (`Rune`) لجميع الأدوار (سياسة RetailFlow)، وحد أقصى `>= 64` Code Points يُحسم بـ PoC دون اقتطاع صامت، وتطبيع `NFC` (دون `NFKC`) مع اختبار توافق `Identity V3` وتنسيق `v1.`، وبلا قواعد تركيب أو تدوير دوري، ومقارنة قائمة الحظر الكاملة (شائعة + سياقية + توجه `HIBP Pwned Passwords`) عبر `ICompromisedPasswordChecker` عند إنشاء/تغيير/إعادة تعيين كلمة المرور فقط *(الاختيار النهائي بين Online `k-Anonymity` وOffline Corpus والحد الأقصى النهائي مؤجلان لـ PoC في Stage 3)*.
   - **البديل المرفوض:** قائمة صغيرة فقط، قواعد تركيب/تدوير دوري، الانتقال إلى `NFKC`، استدعاء HIBP عند `Login`، أو تجاوز صامت عند تعطل HIBP.
4. **`GAP-009` (`D-03` و`D-05` و`D-06`):**
   - **`D-03` (`Owner Approved — Security Policy & Architecture Direction` | التنفيذ: `Deferred — Stage 3`):** إلزام إثبات ملكية البريد قبل الوصول الكامل لجميع الأدوار (`Customer`, `MerchantOwner`, `PlatformAdmin`) مع فصل `EmailConfirmed`/`AccountStatus`/`InvitationStatus`/`StoreStatus`/`MFA`، وتدفق دعوة مقيدة لـ `MerchantOwner`، وتهيئة محكومة لـ `PlatformAdmin`، وإنفاذ الخادم عبر `SqlSessionTicketStore`/`SecurityStamp`، وحزمة ترحيل الحسابات الحالية، مع الحفاظ على عمر التوكن `30m` و`EmailOutbox` (`30d/90d`).
   - **`D-05` (`Owner Approved — Security Policy & Architecture Direction` | التنفيذ: `Deferred — Stage 3`):** MFA إلزامي لجميع الحسابات المصادق عليها (`Customer`, `MerchantOwner`, `PlatformAdmin`)؛ Passkey مقاوم للتصيد مع `User Verification` إلزامي لـ `PlatformAdmin` في الإنتاج دون TOTP fallback روتيني، وPasskeys مفضلة للتاجر والعميل (مع TOTP كخيار مدعوم)، و`Step-up` للعمليات الحساسة، بعد **PoC معزول** لتكامل `ASP.NET Core 10` (`IUserPasskeyStore` + `ScopedUserStore` + `SqlSessionTicketStore` + React SPA) دون ادعاء `AAL3`.
   - **`D-06` (`Owner Approved — Architecture Direction` | التنفيذ: `Deferred — Stage 3`؛ اختيار المزود: `Deferred`):** اعتماد مزود بريد معاملاتي مُدار (تفضيل HTTPS API خلف `IRetailFlowEmailSender` و`EmailOutbox` `30d/90d`؛ أو `MailKit` كعميل SMTP فقط عند الحاجة، دون `System.Net.Mail.SmtpClient`؛ حالات التسليم التسع وWebhooks والارتداد والـ Suppression؛ SPF/DKIM/DMARC وTLS؛ ومقارنة `Amazon SES`/`Twilio SendGrid`/`Azure Communication Services Email` عبر PoC ومراجعة قانونية لـ PDPL الأردني 24/2023).
5. **`ExternalScheme` & `TwoFactorRememberMeScheme` (`SEC-CODE-06-T`):**
   - **التصحيح المعتمد:** عدم حذف المخططين من `ProductHostExtensions.cs` قبل فحص اعتماد `SignInManager`؛ تُفضَّل تهيئة كوكيزهما بإعدادات متصلبة صراحةً واختبارهما.
6. **SQL Server RLS (`GAP-011`):**
   - **القرار المقترح:** الإبقاء على `ScopedUserStore` + تصفية الخدمات + Composite FKs كضوابط أساسية، وعدم إضافة SQL RLS تلقائياً دون PoC يثبت أمان `SESSION_CONTEXT` مع Connection Pooling وBackground Workers.
7. **`SEC-CODE-01` (`D-04` — Public Registration & Account Enumeration: `Owner Approved — Security Policy & Architecture Direction` | التنفيذ: `Deferred — Stage 3`):**
   - **السياسة المعتمدة:** استجابة عامة غير كاشفة في التسجيل العام (`200 OK` افتراضياً عند اكتمال المعالجة، أو `202 Accepted` فقط عند عدم اكتمالها فعلاً، دون `201 Created` انتقائي ودون تعديل الحساب القائم أو إصدار جلسة وفق `D-03`)، وتوحيد تطبيع البريد وقيد التفرد في DB، واختبارات التوزيع الزمني الإحصائية (دون `Thread.Sleep` كآلية أمان)، وفصل `Resend` بضوابط `D-01` و`EmailCooldown`، وحصر `409 Conflict` في العمليات الإدارية المصرح بها ضمن نطاق المستأجر/الإدارة (`ASVS V6.3.8` هو `L3` مختار كضابط أقوى، وليس L2).
8. **`GAP-004` & `GAP-011` (`D-07` — Production Infrastructure & SQL Server Security: `Owner Approved — Security Policy & Architecture Direction` | التنفيذ: `Deferred — Stage 3`):**
   - **السياسة والتوجه المعتمد:** الإبقاء على `SQL Server 2022`؛ حظر التعريض العام وفرض TLS (`TrustServerCertificate=False` وتقييم Strict Encryption/TDS 8.0)؛ فصل هويات `Runtime` / `Migration` / `Backup` / `DBA` بأقل صلاحية؛ `TDE` (مع حفظ شهادة TDE ومفتاحها للنسخ، وتقييم تشفير نسخ مستقل عند الحاجة)؛ فصل أصول المفاتيح الستة واستقلالية استعادة `DataProtectionKeys`؛ `SQL Audit` المحمي؛ مرجعية `CIS SQL Server 2022 Benchmark`؛ و**Restore Drill فعلي** قبل الإنتاج *(الاستضافة والطبعة وآلية المصادقة و`RPO`/`RTO` بعد BIA مؤجلة للمالك)*.
9. **`GAP-015` (`D-08` — PII, Privacy & Retention Governance: `Owner Approved — Privacy Policy & Governance Direction` | التنفيذ: `Deferred — Stage 3`):**
   - **السياسة والتوجه المعتمد:** 12 مبدأ خصوصية، Data Inventory (11 فئة)، تقييم `Controller`/`Processor` لكل نشاط، سير عمل حقوق أصحاب البيانات (`15` يوم عمل / `10` أيام للشكاوى)، جدول احتفاظ حسب الفئة ومحْو النسخ الاحتياطية (مع حفظ `EmailOutbox` `30d`/`90d`)، تنقيح السجلات و`HMAC` (بصفتها `pseudonymization` لا `anonymization`)، سجل المعالجين والنقل عبر الحدود (المادة 15)، تقييم `DPO`/`DPIA`، واستجابة الخرق (`24h`/`72h` وفق المادة 20) *(المدد الفردية والمراجعة القانونية المؤهلة مؤجلة)*.

---

## 3. تسلسل المعالجة المعتمد على الاعتماديات ومخاطر الترحيل والتراجع

### التسلسل المقترح لـ Stage 3
1. **الموجة 1 (تغييرات آمنة بلا ترحيل DB وبدون قرارات منتج معلقة):**
   - `SEC-CODE-07` (`Cache-Control: no-store` + اختبارات التكامل)
   - `SEC-CODE-06-T` (اختبارات `Set-Cookie` + مراجعة/تنظيف `ExternalScheme` و`TwoFactorRememberMeScheme`)
   - `SEC-CODE-02-T` (اختبارات chunked `413` + حدود نصوص DTOs + تقييد `ProductImage` إلى `https://`)
   - `SEC-SUPPLY-02` (تحسين فحص `ci.yml` + `packages.lock.json` + Secret Scan + SBOM + SHA pinning)
2. **الموجة 2 (تتطلب حسم الاعتماديات المؤجلة / قرارات المالك):**
   - `SEC-CODE-03` (`D-01` معتمد كتوجّه معماري؛ التنفيذ **`Deferred — Stage 3`** بعد حسم مزود الاستضافة، `KnownProxies`/`KnownNetworks`، اختيار Redis أو Gateway عبر PoC، العتبات الرقمية، وسلوك الفشل).
   - `SEC-CODE-05-R` (`D-02` معتمد كسياسة وتوجّه؛ التنفيذ **`Deferred — Stage 3`** بعد PoC للمقارنة بين HIBP Online `k-Anonymity` وOffline Corpus وحسم الحد الأقصى للطول `>= 64` Code Points وتوافق `Identity V3`/`v1.`).
   - `SEC-CODE-01` (`D-04` معتمد كسياسة وتوجّه؛ التنفيذ **`Deferred — Stage 3`** بالتكامل مع `D-03` و`D-01` لتوحيد استجابة التسجيل العام وحماية التوقيت والتفرد).
3. **الموجة 3 (المراقبة والحمل وبوابات الإنتاج والواجهة):**
   - `GAP-015` (OTLP/SIEM + بقية `Audit:` التاجر)
   - `GAP-018` (اختبارات الحمل — تقيس أثر `SEC-CODE-03` و`SessionTickets`)
   - `GAP-004` + `GAP-009` + `GAP-011` (تجهيز الإنتاج والـ Runbooks والـ Restore Drill)
   - `GAP-006` (مشروط ببناء React SPA)

### مخاطر الترحيل والتراجع (Migration & Rollback Risks)
- **`SEC-CODE-03`:** عزل طبقة العدادات الموزعة عبر `IOptions` / Feature Flag وتصميم سلوك الفشل (`Fail-open`/`Fail-closed`) لكل endpoint؛ واختبار `KnownProxies` في بيئة شبيهة بالإنتاج لتجنب حظر جميع المستخدمين تحت IP البروكسي.
- **`SEC-CODE-06-T` (إزالة `ExternalScheme`/`TwoFactorRememberMeScheme`):** يجب التأكد أولاً أن `SignInManager` لا يتطلب تسجيلهما في DI عند الاستدعاء؛ وإلا يُكتفى بتطبيق `__Host-` و`SecurePolicy.Always` و`HttpOnly=true` و`SameSite=Strict` عليهما.

---

## 4. قرارات المالك المطلوبة قبل فتح الموجة 2 وما بعدها
راجع التفاصيل الكاملة والبدائل وتأثير التراجع لكل قرار في السجل المرجعي الموحد: [Stage-2-Owner-Decisions.md](./Stage-2-Owner-Decisions.md) (`D-01` إلى `D-08`).
