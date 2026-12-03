# Stage 2 — تقييم المخاطر والقرارات المعمارية الأمنية (Risk Assessment & Architecture Decisions)

**البرنامج:** RetailFlow Security Assurance Program — Stage 2  
**الفرع / Commit المرجعي:** `feature/security-asvs5-baseline` @ `03125376ce8d373b59c50891572fbbcb035d71c0`  
**الهدف المعتمد:** `OWASP ASVS 5.0.0 — Level 2`  
**تاريخ الإعداد:** `2026-12-03`  
**الحالة:** **Prepared in Parallel — Pending Stage 1 Independent Review Closure & Product Owner Approvals** *(لا تبدأ تنفيذات Stage 3 قبل اعتماد Stage 1 والقرارات المعلقة أدناه)*.

---

## 1. النتائج الكبرى المرتبة حسب المخاطر (Ranked Major Findings)

| الترتيب | المعرف / الفجوة | الخطورة | السبب الجذري (Root Cause) | أثر الأعمال (Business Impact) | المالك المقترح |
|---|---|---|---|---|---|
| **1** | **`SEC-CODE-03`** (`ASVS V4.2.1`, `V6.3.1`, `V6.3.2`, `V15.3.4`) | **Critical / High (P0)** | `PartitionedRateLimiter` في الذاكرة لكل Instance ومقسم بـ `IP` فقط؛ `UseForwardedHeaders()` دون ضبط `KnownProxies`؛ غياب throttling حسابي لـ `login`, `reset-password`, `confirm-email`, `2fa/*`. | هجمات Distributed Brute Force، استنزاف CPU (`PBKDF2 220k`)، أو تزوير `X-Forwarded-For` لتجاوز الحظر. | Security Engineering Lead + Product Owner |
| **2** | **`GAP-011`** (`ASVS V12.1.1`, `V14.1.1`, `V14.3.x`) | **Critical (P0)** | غياب تعريف حساب DB بأقل صلاحية (`Least Privilege`)، وعدم فرض SQL TLS دون `TrustServerCertificate=True` في التشغيل، وغياب TDE وSQL Audit وRestore Drills. | تسرب قاعدة البيانات أو فقدانها دون خطة استعادة مجربة، أو اختراق واسع عبر صلاحيات DB مفرطة. | Infrastructure / DB Ops + Product Owner |
| **3** | **`GAP-004`** (`ASVS V11.3.1`, `V11.3.2`) | **Critical (P0)** | الكود جاهز (`DataProtectionSetup.cs`) لكن شهادة X.509 الإنتاجية وإجراء تدويرها ونسخها الاحتياطي غير مزودة تشغيلياً. | فقدان مفاتيح تشفير الجلسات وأسرار TOTP عند إعادة النشر أو تلف الشهادة. | Infrastructure Ops + Product Owner |
| **4** | **`GAP-009`** (`ASVS V6.1.1`, `V6.5.x`, `V6.6.x`) | **Critical (P0)** | SMTP الإنتاجي غير مهيأ؛ `RequireConfirmedEmail=false`؛ TOTP لـ `PlatformAdmin` غير مقاوم للتصيد (غياب Passkeys/WebAuthn). | اختطاف حساب `PlatformAdmin` عبر التصيد أو تعطل استعادة الحسابات وتأكيد البريد في الإنتاج. | Product Owner + Security Engineering Lead |
| **5** | **`SEC-CODE-07`** (`ASVS V14.3.2`, `V14.3.1`) | **High (P0/P1)** | غياب ترويسة `Cache-Control: no-store` على استجابات API الحساسة المصادق عليها، وغياب `Clear-Site-Data` على `/logout`. | بقاء بيانات حساسة (طلبات، سلة، بيانات تاجر) في ذاكرة التخزين المؤقت للمتصفح أو بروكسي مشترك. | Implementation Agent (Stage 3) |
| **6** | **`GAP-015`** (`ASVS V16.2.2`, `V16.3.2`, `V16.4.2`, `V16.4.3`) | **Medium-High (P1)** | السجلات محلية في `ILogger` فقط؛ غياب OpenTelemetry/OTLP/SIEM، غياب تحقق تزامن الساعة، وغياب حماية السجلات وتغطية بقية تعديلات التاجر. | تعذر اكتشاف الاختراقات والتلاعب المخزوني في الوقت المناسب أو فقدان سلامة الأدلة الجنائية. | Security Engineering Lead + Ops |
| **7** | **`SEC-CODE-05-R`** (`ASVS V6.2.4`) | **Medium (P1)** | قائمة الحظر الثابتة (~58 عبارة) غير كافية مقارنة بمعيار `NIST SP 800-63B-4`، واحتساب الطول بـ UTF-16 `string.Length`. | قبول كلمات مرور مخترقة بطول 15+ حرفاً. | Security Engineering Lead + Product Owner |
| **8** | **`SEC-SUPPLY-02`** (`ASVS V13.4.1`, `V15.2.1`, `V15.2.4`) | **Medium (P1)** | فحص NuGet بالـ CI يعتمد `grep` النصي؛ غياب `packages.lock.json` وSecret Scanning وSBOM وCodeQL وAction SHA pinning. | مخاطر سلسلة التوريد البرمجية وتبعيات غير حتمية. | Implementation Agent + Repo Owner |
| **9** | **`SEC-CODE-06-T` & `SEC-CODE-02-T`** (`ASVS V3.3.1–5`, `V4.2.1`) | **Medium (P1)** | غياب اختبارات `Set-Cookie` التفصيلية (`HttpOnly`, `SameSite`, `Secure`, `<=4096`)، ووجود `ExternalScheme`/`TwoFactorRememberMeScheme` غير مستخدمة، وغياب اختبارات chunked `413` و`>500` حرف. | انحراف صامت في إعدادات الكوكي أو قبول حمولات chunked غير محدودة. | Implementation Agent (Stage 3) |
| **10** | **`GAP-018` & `GAP-006`** (`ASVS V3.*`, `V15.4.*`) | **Medium (P1 / Conditional)** | غياب اختبارات الحمل (`P95/P99/Deadlocks`) وغياب React SPA (`IAntiforgery` + HTML CSP + Playwright). | مخاطر الأداء تحت الضغط وثغرات المتصفح عند بناء الواجهة مستقبلاً. | QA / Frontend + Implementation Agent |

---

## 2. القرارات المعمارية والبدائل المرفوضة (ADRs & Rejected Alternatives)

1. **`SEC-CODE-03` (مواصفة جاهزة لـ ADR جديد: `ADR-010` مقترح):**
   - **القرار المقترح:** عدادات SQL Server ذرية ببصمات `HMAC-SHA256` (`Account` + `Account+IP`) فوق طبقة الـ IP في الذاكرة + ضبط صريح لـ `KnownProxies`/`KnownNetworks` ([SEC-CODE-03-Rate-Limiting-Architecture-Decision.md](./SEC-CODE-03-Rate-Limiting-Architecture-Decision.md)).
   - **البدائل المرفوضة:** (أ) الإبقاء على الذاكرة المحلية فقط (يفشل عند تعدد Instances)، (ب) إدخال Redis فوراً (يضيف بنية تحتية خارج `ADR-002` دون إثبات عجز SQL في `GAP-018`).
2. **`SEC-CODE-07` (`Cache-Control: no-store`):**
   - **القرار المقترح:** Middleware أو EndpointFilter يفرض `Cache-Control: no-store` و`Pragma: no-cache` على `/api/stores/*/auth/*` (المصادق عليها)، `/cart`, `/orders`, `/merchant/*`, و`/api/platform/*`، مع `Clear-Site-Data: "cookies", "storage"` (أو `"cookies"`) على `/logout`.
   - **البديل المرفوض:** الاعتماد على إعدادات المتصفح الافتراضية أو تطبيق `no-store` على الكتالوج العام القابل للتخزين المؤقت.
3. **`SEC-CODE-05-R` (كلمات المرور المخترقة):**
   - **القرار المقترح:** تقييم قائمة Offline مضغوطة (Bloom/HashSet من top 100k NIST/SecLists) كخيار افتراضي لا يعتمد على الشبكة الخارجية، أو k-Anonymity اختياري بـ `HttpClient` معزول.
   - **البديل المرفوض:** إرسال كلمة المرور أو كامل التجزئة لخدمة خارجية دون k-Anonymity.
4. **`GAP-009` (Passkeys / WebAuthn لـ `PlatformAdmin`):**
   - **القرار المقترح:** فتح ADR مستقل عند اعتماد المالك للانتقال من TOTP إلى WebAuthn/Passkeys لحساب `PlatformAdmin` (`NIST SP 800-63B-4` AAL3/Phishing-resistant)، مع مراعاة حدود التنفيذ المدمج في ASP.NET Core 10 Identity.
5. **SQL Server RLS (`GAP-011`):**
   - **القرار المقترح:** الإبقاء على `ScopedUserStore` + تصفية الخدمات + Composite FKs كضوابط أساسية، وعدم إضافة SQL RLS تلقائياً دون PoC يثبت أمان `SESSION_CONTEXT` مع Connection Pooling وBackground Workers.

---

## 3. تسلسل المعالجة المعتمد على الاعتماديات ومخاطر الترحيل والتراجع

### التسلسل المقترح لـ Stage 3
1. **الموجة 1 (تغييرات آمنة بلا ترحيل DB وبدون قرارات منتج معلقة):**
   - `SEC-CODE-07` (`Cache-Control: no-store` + اختبارات التكامل)
   - `SEC-CODE-06-T` (اختبارات `Set-Cookie` + مراجعة/تنظيف `ExternalScheme` و`TwoFactorRememberMeScheme`)
   - `SEC-CODE-02-T` (اختبارات chunked `413` + حدود نصوص DTOs + تقييد `ProductImage` إلى `https://`)
   - `SEC-SUPPLY-02` (تحسين فحص `ci.yml` + `packages.lock.json` + Secret Scan + SBOM + SHA pinning)
2. **الموجة 2 (تتطلب قرارات المالك + ترحيل EF Core لـ `SEC-CODE-03`):**
   - `SEC-CODE-03` (بعد اعتماد العتبات والبروكسي؛ يتضمن EF migration لجدول العدادات وتنظيفه؛ التراجع: `Down()` يحذف الجدول + Feature flag).
   - `SEC-CODE-05-R` (بعد اعتماد آلية كلمات المرور المخترقة؛ لا يتطلب ترحيل DB).
3. **الموجة 3 (المراقبة والحمل وبوابات الإنتاج والواجهة):**
   - `GAP-015` (OTLP/SIEM + بقية `Audit:` التاجر)
   - `GAP-018` (اختبارات الحمل — تقيس أثر `SEC-CODE-03` و`SessionTickets`)
   - `GAP-004` + `GAP-009` + `GAP-011` (تجهيز الإنتاج والـ Runbooks والـ Restore Drill)
   - `GAP-006` (مشروط ببناء React SPA)

### مخاطر الترحيل والتراجع (Migration & Rollback Risks)
- **`SEC-CODE-03`:** ترحيل جدول العدادات آمن وإضافي (`Up()` ينشئ جدولاً مستقلاً، `Down()` يحذفه دون مساس ببيانات المستخدمين)، لكن يجب اختبار `KnownProxies` في بيئة شبيهة بالإنتاج لتجنب حظر جميع المستخدمين تحت IP البروكسي.
- **`SEC-CODE-06-T` (إزالة `ExternalScheme`/`TwoFactorRememberMeScheme`):** يجب التأكد أولاً أن `SignInManager` لا يتطلب تسجيلهما في DI عند الاستدعاء؛ وإلا يُكتفى بتطبيق `__Host-` و`SecurePolicy.Always` و`HttpOnly=true` و`SameSite=Strict` عليهما.

---

## 4. قرارات المالك المطلوبة قبل فتح الموجة 2 وما بعدها
1. اعتماد عتبات `SEC-CODE-03` ونموذج البروكسي (`KnownProxies`).
2. حسم آلية `SEC-CODE-05-R` (Offline corpus أم k-Anonymity).
3. حسم `RequireConfirmedEmail`، ومقبولية `409 Conflict` في `/auth/register`، وخارطة طريق `Passkeys/WebAuthn` لـ `PlatformAdmin` (`GAP-009`).
4. اعتماد خطة نشر الإنتاج ومزود SMTP والشهادات (`GAP-004`, `GAP-011`).
