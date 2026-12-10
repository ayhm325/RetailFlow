# مراجعة الأدلة المستهدفة والتصحيحات (`ASVS-MAP-QUALITY-01-R1`)

> **Snapshot reconciliation 2026-12-09:** هذه الوثيقة تصف baseline/checkout أقدم لم يكن يحتوي React/TypeScript. الأرشيف الحالي يحتوي `web/`؛ لذلك لا تستخدم جمل "no frontend" كحقيقة حالية. يلزم إعادة تنفيذ التقييم/الـ mapping على `web/` قبل اعتماد ASVS أو Frontend security posture.


> **مصالحة مصدر 2026-12-09:** هذه الوثيقة تتضمن لقطة أقدم من `RetailFlow-Audit.zip`، وليست دليلاً على حالة الأرشيف الحالي. المصدر الحالي يضم React/TypeScript في `web/`، ويحمل تحديثات Health وIf-Match وSupply Chain في [Security-Implementation-Update-2026-12-09.md](./Security-Implementation-Update-2026-12-09.md). لا تُعد أرقام ASVS أو حالات CI القديمة إعادة تحقق حالية؛ لا يوجد `.git` داخل ZIP ولا تم تشغيل الاختبارات في بيئة هذه المراجعة.

> [!NOTE] Implementation & Verification Status (2026-12-04)
> This historical Stage 1 independent review (`R1`) is preserved as recorded on `03125376ce8d373b59c50891572fbbcb035d71c0`.
> Subsequent implementation on `feature/wp-b-supply-chain` (HEAD `1a20b7a6d95e46837a7afdd270742c3213be1dcd`) has implemented `RedisAccountRateLimiter` (`StackExchange.Redis` 3.5.0, fail-closed `503` in Production; live Redis server not tested locally), `15..128` `Rune` + NFC + HIBP k-Anonymity fail-closed password validation, `RequireConfirmedEmail = true` + non-enumerating `/auth/register` (`200 OK`), and `RetailFlow.Audit.Merchant` structured logging, while preserving `PlatformAdmin` TOTP (Passkeys deferred) and `EmailOutbox` + `SmtpEmailSender`. See [Security-Sign-Off.md](./Security-Sign-Off.md) for current status.

**المستودع:** `ayhm325/RetailFlow`  
**الفرع:** `feature/security-asvs5-baseline`  
**Commit المراجَع:** `03125376ce8d373b59c50891572fbbcb035d71c0` (المبني على `3de3480f80ad8e6ae45727ae9abcd67db54eafec`)  
**المرحلة:** Stage 1 — Security Baseline Integrity  
**المراجع المستقل:** وكيل مراجعة منفصل (`research` subagent `0a0d0579-d809-425d-a5dc-158779b36c11`) — النتيجة: **`PASS`** (ملاحظة sandbox: تعذر وصول الوكيل المنفصل إلى مسار `scratch\asvs-5.0.0-stable.csv`، وتم التحقق من SHA-256 `6124dba1...` مباشرةً في الجلسة الرئيسية من أصل `v5.0.0_release`).

---

## 1. تصحيح تباين العملية والأدلة (Process / Evidence Discrepancy)
- ذكر تقرير `ASVS-MAP-QUALITY-01` في جولته الأولى أنه لم يتم عمل commit أو push، لكن المستخدم فوراً بعد ذلك أصدر تفويضاً صريحاً (`ارفع ع نفس الفرع دئما`) فتم إنشاء Commit `3de3480f80ad8e6ae45727ae9abcd67db54eafec` ورفعه إلى `origin/feature/security-asvs5-baseline`. يُسجَّل هنا أن `3de3480` هو الـ Commit الفعلي على الفرع وقت بدء `R1`.

---

## 2. نتائج التحقيق في `R1-01` (`V3.3.1`–`V3.3.5` — Cookies)

### أ. الأدلة الفعلية من الكود والاختبارات
- **تكوين الكوكي الأساسي** ([ProductHostExtensions.cs:64-74](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Api/Hosting/ProductHostExtensions.cs#L64-L74)):
  - `IdentityConstants.ApplicationScheme`: `Name = "__Host-RetailFlow.Session"`, `HttpOnly = true`, `SameSite = SameSiteMode.Lax`, `SecurePolicy = CookieSecurePolicy.Always`, `Path = "/"`، دون ضبط `Domain`.
  - `SqlSessionTicketStore.cs`: يخزن التذكرة في SQL Server ويعيد مفتاحاً عشوائياً (`Guid.NewGuid().ToString("N")`) محمياً بـ `IDataProtector` في الكوكي (~150–250 بايت، أقل بكثير من 4096 بايت).
- **ملاحظة المخططات الإضافية** ([ProductHostExtensions.cs:75-76](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Api/Hosting/ProductHostExtensions.cs#L75-L76)):
  - تم تسجيل `IdentityConstants.ExternalScheme` و`IdentityConstants.TwoFactorRememberMeScheme` بالإعدادات الافتراضية دون بادئة `__Host-`؛ ورغم عدم استدعائهما في `AuthService` (الذي يستخدم `SignInSessionAsync` على `ApplicationScheme`)، إلا أنهما مسجلان في DI.
- **حالة اختبارات `Set-Cookie` الفعلية:**
  - الاختبارات (`SqlSessionTicketPayloadProtectionTests`, `Sec06SessionIntegrityAndConcurrencyTests`, `WP02IdentityClaimsAndRoleStoreTests`) تتحقق من وجود `Set-Cookie` يبدأ بـ `__Host-RetailFlow.Session=`، لكن البحث الشامل في `tests/RetailFlow.Api.IntegrationTests/*.cs` أثبت **عدم وجود أي assertion صريح** يفحص خصائص `HttpOnly` أو `SameSite=Lax` أو `Secure` أو `Path=/` أو غياب `Domain` أو طول الكوكي `<= 4096` بايت على ترويسة `Set-Cookie` الفعلية.

### ب. التغييرات الدقيقة في المصفوفة (`R1-01`)
| Requirement | Level | Before (Applicability / Status) | After (Applicability / Status) | السبب والدليل |
|---|---|---|---|---|
| `v5.0.0-V3.3.1` | `L1` | `Applicable` / `Partially Verified` | **`Applicable` / `Partially Verified`** *(تحديث الدليل)* | `ApplicationScheme` مضبوط بـ `SecurePolicy.Always` و`__Host-`، لكن `ExternalScheme`/`TwoFactorRememberMeScheme` بإعدادات افتراضية ولا يوجد test assertion لـ `Secure`. |
| `v5.0.0-V3.3.2` | `L2` | `Conditional` / `Not Started` | **`Applicable` / `Partially Verified`** | Product Host يصدر كوكيز فعلياً؛ `SameSite=Lax` مهيأ لكن لا يوجد اختبار يفحص `SameSite=Lax` على `Set-Cookie`. |
| `v5.0.0-V3.3.3` | `L2` | `Conditional` / `Not Started` | **`Applicable` / `Partially Verified`** | `__Host-RetailFlow.Session` يطبق البادئة، لكن لا اختبار يفحص `Path=/` وغياب `Domain`، والـ schemes غير المستخدمة بلا `__Host-`. |
| `v5.0.0-V3.3.4` | `L2` | `Conditional` / `Not Started` | **`Applicable` / `Partially Verified`** | `HttpOnly=true` مهيأ والكوكي لا يُمرر في JSON، لكن لا يوجد اختبار يفحص `HttpOnly` على `Set-Cookie`. |
| `v5.0.0-V3.3.5` | `L3` | `Conditional` / `Not Started` | **`Applicable` / `Partially Verified`** *(L3 — Proposed for Selection)* | مفتاح الجلسة المحمي صغير (~150–250 بايت) لكن لا يوجد اختبار يفحص `<= 4096` بايت. |

---

## 3. نتائج التحقيق في `R1-02` (`V14.3.1`, `V14.3.2`, `V14.3.3` — Client Cache & Storage)

- **البحث الشامل في `src/`:**
  - لا يوجد أي تطابق لـ `Cache-Control`, `CacheControl`, `no-store`, `no-cache`, `Pragma`, `ResponseCaching`, `ResponseCache`, أو `Clear-Site-Data` في كامل `src/`.
- **التغييرات الدقيقة في المصفوفة (`R1-02`):**

| Requirement | Level | Before | After | السبب والدليل |
|---|---|---|---|---|
| `v5.0.0-V14.3.1` | `L1` | `Applicable` / `Partially Verified` *(دليل عام)* | **`Applicable` / `Partially Verified`** *(تحديث الدليل)* | `/logout` يحذف الكوكي وتذكرة SQL (`AuthEndpoints.cs:207-213`)، لكن لا يرسل `Clear-Site-Data` ولا يوجد React SPA DOM في لقطة 2026-12-04؛ الأرشيف بتاريخ 2026-12-09 يحتوي source في `web/` ويحتاج إعادة تحقق (`GAP-006`). |
| `v5.0.0-V14.3.2` | `L2` | `Applicable` / `Partially Verified` *(بسبب `DataProtection`/HMAC)* | **`Applicable` / `Not Implemented`** | لا يوجد أي `Cache-Control: no-store` أو `Pragma: no-cache` على الاستجابات المصادق عليها (`/auth/me`, `/cart`, `/orders`, `/merchant/*`, `/api/platform/*`). يتطلب حزمة **`SEC-CODE-07`**. |
| `v5.0.0-V14.3.3` | `L2` | `Applicable` / `Partially Verified` *(بسبب `PublicStoreCatalog`)* | **`Applicable` / `Partially Verified`** *(تحديث الدليل)* | `__Host-RetailFlow.Session` يخزن `sessionKey` مبهماً فقط دون PII؛ لا يوجد اختبار يفحص محتوى الكوكي، وتخزين المتصفح (`localStorage`/`sessionStorage`/`IndexedDB`) معلق حتى React SPA (`GAP-006`). |

---

## 4. الإحصائيات المعاد حسابها بعد `R1` (Verified Row-by-Row Counts)

- **المخزون الرسمي (`v5.0.0_release`):** `345` (`L1: 70`, `L2: 183`, `L3: 92` | التراكمي `L1+L2: 253`).
- **توزيع الانطباق (All 345):** `Applicable: 247` (`+4`) | `Conditional: 64` (`-4`) | `Not Applicable: 34` | `Undetermined: 0`.
- **توزيع التحقق (All 345):** `Verified: 59` | `Partially Verified: 183` (`+3`) | `Not Implemented: 5` (`+1`) | `Not Started: 98` (`-4`).
- **جاهزية الهدف المعتمد (`Applicable` L1 + L2 فقط = `178` متطلباً):**
  - `Verified`: **`58`**
  - `Partially Verified`: **`115`**
  - `Not Implemented`: **`5`** (`V6.5/V6.6` Passkeys, `V14.3.2` Cache-Control: no-store, `V16.2.2`, `V16.4.2`, `V16.4.3`)
- **توزيع `L3` (`92`):** `L3 — Proposed for Selection: 24` | `L3 — Outside Approved L2 Target: 68`.

---

## 5. حالة الـ CI والاختبارات الناقصة وعوائق الخروج
- **حالة CI الفعلية:**
  - **Run `47134616697`** على `3de3480f80ad8e6ae45727ae9abcd67db54eafec`: **`completed` / `success`**.
  - **Run `47132321664`** على `966908f0133dde39c9286ebafa858e4a9145420e`: **`completed` / `success`**.
- **الاختبارات الناقصة المضافة إلى خطة العمل:**
  - **`SEC-CODE-06-T`:** اختبارات تكامل صريحة لترويسة `Set-Cookie` (`Secure`, `SameSite=Lax`, `HttpOnly`, `Path=/`, غياب `Domain`, طول `<= 4096` بايت، خلو القيمة من PII) ومراجعة/إزالة `ExternalScheme`/`TwoFactorRememberMeScheme` غير المستخدمة.
  - **`SEC-CODE-07`:** إضافة `Cache-Control: no-store` على استجابات API المصادق عليها والحساسة + اختبارات التكامل، وتقييم `Clear-Site-Data` على `/logout`.
- **التوصية النهائية:**
  - اجتازت **Stage 1 (`ASVS-MAP-QUALITY-01-R1`)** المراجعة المستقلة (`PASS` من `0a0d0579-d809-425d-a5dc-158779b36c11`)؛ وتبقى جاهزية الانتقال إلى **Stage 3** مشروطة باعتماد **Stage 2** وقرارات المالك المعلقة.
