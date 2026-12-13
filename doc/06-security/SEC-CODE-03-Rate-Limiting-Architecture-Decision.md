# SEC-CODE-03 — مواصفة قرار معمارية تحديد المعدل (Rate Limiting Architecture Decision)


> **مصالحة مصدر 2026-12-09:** هذه الوثيقة تتضمن لقطة أقدم من `RetailFlow-Audit.zip`، وليست دليلاً على حالة الأرشيف الحالي. المصدر الحالي يضم React/TypeScript في `web/`، ويحمل تحديثات Health وIf-Match وSupply Chain في [Security-Implementation-Update-2026-12-09.md](./Security-Implementation-Update-2026-12-09.md). لا تُعد أرقام ASVS أو حالات CI القديمة إعادة تحقق حالية؛ لا يوجد `.git` داخل ZIP ولا تم تشغيل الاختبارات في بيئة هذه المراجعة.

**المعرف:** `SEC-CODE-03` (استكمال `SEC-01` — راجع قرار المالك `D-01` في [Stage-2-Owner-Decisions.md](./Stage-2-Owner-Decisions.md))  
**الطبقة (Tier):** `Tier 3 — Security / Architecture / Data Integrity`  
**الفرع / Commit المرجعي:** `feature/wp-b-supply-chain` (`1a20b7a6d95e46837a7afdd270742c3213be1dcd`)  
**تاريخ التحديث:** `2026-12-04`  
**الحالة:** **Implemented in Code (`RedisAccountRateLimiter` + `InMemoryAccountRateLimiter`) | Live Multi-Instance Redis Execution: Pending Verification** *(تم تنفيذ التوجه المعماري `D-01` في الكود واختبار `503` عند عدم الاتصال وبنية سكربت Lua محلياً؛ بينما لم يُختبر خادم Redis حي متعدد الـ Instances محلياً، وتبقى `KnownProxies` وEdge/WAF مؤجلة للنشر).*

---

## 1. التنفيذ الحالي في الكود (Current Implementation)

يعتمد النظام حالياً على أربع آليات منفصلة في `src/`، لكل منها وظيفة محددة ولا تغني إحداها عن الأخرى:

1. **Distributed Per-Account & Account+IP Rate Limiter (`D-01`)** ([RedisAccountRateLimiter.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Infrastructure/Identity/RedisAccountRateLimiter.cs), [DependencyInjection.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Infrastructure/DependencyInjection.cs#L103-L141), [RetailFlowExceptionHandler.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Api/Hosting/RetailFlowExceptionHandler.cs#L157-L188)):
   - يستخدم `StackExchange.Redis` `3.5.0` لتنفيذ سكربت Lua ذري لنافذة منزلقة (`SlidingWindowLuaScript`) مع مهلة انتهاء صريحة (`PEXPIRE`) ومفاتيح مستعارة بـ `HMAC-SHA256` (`rl:acct_ip:{op}:{scope}:{hmac}:{ip}` و`rl:acct:{op}:{scope}:{hmac}`), وإرجاع `Retry-After` عند التجاوز (`RateLimitExceededException` -> `429`).
   - يفشل مغلقاً (`RateLimitServiceUnavailableException` -> `503 Service Unavailable` مع `Retry-After: 5`) في `Production` عند تعذر الاتصال بـ Redis أو أخطاء Redis/Timeout.
   - يستخدم `InMemoryAccountRateLimiter` فقط عند `RateLimiting:UseRedis=false` أو في البيئات غير الإنتاجية دون اتصال Redis.
   - **حدود التحقق الحالي:** تم اختبار سلوك `503` عند عدم الاتصال وبنية سكربت Lua في `SecCode03RateLimitingTests`، **ولم يُختبر خادم Redis حي محلياً**.
2. **IP-Based Fixed Window Rate Limiter** ([ProductHostExtensions.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Api/Hosting/ProductHostExtensions.cs)):
   - `PartitionedRateLimiter` في الذاكرة لكل App Instance.
   - `PermitLimit = 120`، `AuthPermitLimit = 20`، `WindowSeconds = 60`، `QueueLimit = 0`.
   - يُقسم المسارات `/api/stores/{slug}/...` على `store:{slug}:ip:{ip}` (مع بادئة `auth:` للمسارات الحساسة)، وبقية المسارات على `global:ip:{ip}`، ويستثني `/health*`.
3. **Identity Account Lockout** ([DependencyInjection.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Infrastructure/DependencyInjection.cs#L89-L91)):
   - قفل الحساب بعد `5` محاولات كلمة مرور فاشلة لمدة `15` دقيقة (`MaxFailedAccessAttempts = 5`, `DefaultLockoutTimeSpan = 15m`)، وقفل MFA بعد `5` محاولات TOTP/Recovery فاشلة لمدة `15` دقيقة في [AuthService.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Infrastructure/Identity/AuthService.cs).
4. **Email Cooldown & Durable Outbox (`WP-SEC01-C` / `F-06`)** ([SqlEmailCooldownStore.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Infrastructure/Identity/SqlEmailCooldownStore.cs)):
   - تحمي `forgot-password` و`resend-confirmation` و`register` عبر SQL `dbo.EmailCooldownReservations` (`sp_getapplock` + بصمة HMAC-SHA256 للحساب والمستلم بـ `60s`).
5. **Forwarded Headers** ([ProductHostExtensions.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Api/Hosting/ProductHostExtensions.cs)):
   - يعتمد `UseForwardedHeaders()` على الإعداد الافتراضي (Loopback فقط) ما لم تُضبط `KnownProxies`/`KnownNetworks`؛ وقد ثُبّت تجاهل ترويسة `X-Forwarded-For` غير الموثوقة في `SecCode03RateLimitingTests`.

---

## 2. الفجوة المثبتة وتغطية المسارات (Proven Gap & Endpoint Coverage)

| المسار الفعلي | الحماية الحالية | الفجوة المثبتة |
|---|---|---|
| `POST /api/stores/{slug}/auth/login` | `AuthPermitLimit=20/60s` لكل `IP` + Identity Lockout `5/15m` (`lockoutOnFailure: true`) | قفل الحساب موجود مسبقاً؛ الفجوة المتبقية هي غياب `KnownProxies`/`KnownNetworks` وطبقة Edge/WAF والحدود الموزعة ضد Credential Stuffing واستنزاف PBKDF2 عبر IPs متعددة *(لا يُكرَّر عداد SQL lockout)* |
| `POST /api/platform/auth/login` | `AuthPermitLimit=20/60s` لكل `IP` + Identity Lockout `5/15m` + MFA Lockout (`5/15m` ذري في SQL) | نفس الفجوة في Edge/WAF والحدود الموزعة و`KnownProxies` عبر Instances *(لا يُكرَّر عداد SQL lockout)* |
| `POST /api/stores/{slug}/auth/register` | `AuthPermitLimit=20/60s` لكل `IP` | لا يوجد حد موزع؛ عرضة لتسجيل آلي من بوتات متعددة الـ IPs |
| `POST /api/stores/{slug}/auth/forgot-password` و`/api/platform/auth/forgot-password` | `AuthPermitLimit=20/60s` لكل `IP` + SQL `EmailCooldown` (`60s`) | مغطى للحسابات الموجودة؛ الحسابات غير الموجودة تعتمد على `IP` limiter المحلي وEdge/WAF وغياب حد موزع |
| `POST /api/stores/{slug}/auth/reset-password` و`/api/platform/auth/reset-password` | `AuthPermitLimit=20/60s` لكل `IP` فقط | لا يوجد throttling موزع مستقل لكل حساب ولكل IP لمنع تخمين التوكن عبر IPs متعددة |
| `POST /api/stores/{slug}/auth/confirm-email` | `AuthPermitLimit=20/60s` لكل `IP` فقط | لا يوجد throttling موزع لحماية التحقق من التوكن عبر IPs متعددة |
| `POST /api/stores/{slug}/auth/resend-confirmation` | `AuthPermitLimit=20/60s` لكل `IP` + SQL `EmailCooldown` (`60s`) | مغطى بـ `EmailCooldown`، وينقصه حد موزع عبر Instances لكل حساب ولكل IP |
| `POST /api/stores/{slug}/auth/2fa/*` و`/api/platform/auth/2fa/*` | `AuthPermitLimit=20/60s` لكل `IP` + MFA Lockout `5/15m` (SQL ذري عبر `ExecuteUpdateAsync`) | قفل MFA موجود مسبقاً؛ الفجوة المتبقية هي غياب `KnownProxies` وحدود IP موزعة وEdge/WAF عبر Instances *(لا يُكرَّر عداد SQL lockout)* |
| واجهات المتاجر (`Store APIs`) | `PermitLimit=120/60s` لكل `IP` بالذاكرة | غياب حصص موزعة لكل متجر ولكل مستخدم ولكل endpoint بحسب كلفة العملية |

---

## 3. المراجع الرسمية والتمييز المعياري (Official Sources & Standards vs Architecture)
- **OWASP ASVS 5.0.0:** `V4.2` (API Rate Limiting)، `V6.3.1` / `V6.3.2` (Anti-automation & Brute-force protection)، `V15.3.4` (Reverse Proxy / Forwarded Headers).
- **OWASP API Security Top 10:2023:** `API4:2023` Unrestricted Resource Consumption.
- **Microsoft Learn (.NET 10):** [ASP.NET Core Rate Limiting Middleware](https://learn.microsoft.com/en-us/aspnet/core/performance/rate-limit?view=aspnetcore-10.0) و[Proxy and Load Balancer Configuration](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0).
- **NIST SP 800-63B-4 (July 2025):** Section 5.2.2 (Rate Limiting / Throttling — حد أقصى من المحاولات الفاشلة دون الاعتماد على IP وحده).
- **التمييز الإلزامي:** تفرض المعايير المذكورة أهداف الحماية ومنع استنزاف الموارد والأتمتة، **ولا تفرض** استخدام معمارية الطبقات الأربع أو Redis أو خوارزمية بعينها؛ بل تمثل هذه الترتيبات قرارات معمارية معتمدة لـ RetailFlow.

---

## 4. المعمارية المعتمدة من المالك (`D-01: Owner Approved — Architecture Direction`)

### أ. طبقات الحماية الأربع
1. **Edge Protection:** CDN/WAF وحماية DDoS وضوابط IP وأتمتة على مستوى الشبكة (اختيار المزود مؤجل لحين معرفة بنية الاستضافة).
2. **Application-Level Protection:** سياسات ASP.NET Core Rate Limiting مخصصة لكل endpoint لحماية موارد التطبيق المحلية والتزامن، **مع حظر اعتبار العدادات المحلية في الذاكرة إنفاذاً موزعاً عالمياً**.
3. **Distributed Rate Limiting:** عدادات مشتركة عبر App Instances:
   - **العدادات الموزعة المدعومة بـ Redis هي التوجه التنفيذي المفضل.**
   - يُعد **API Gateway مُدار / خدمة تحديد معدل مشتركة** بديلاً معمارياً مقبولاً.
   - يتطلب اختيار التقنية النهائي التحقق من التوافق مع الاستضافة، والتوافر، والتكلفة التشغيلية، وسلوك الفشل، و**PoC للأداء** *(لم يُختر Redis كمزود إنتاجي نهائي بعد)*.
4. **Identity & Business-Level Protection:**
   - إبقاء `ASP.NET Core Identity Lockout` (`5/15m`) وعداد فشل MFA في SQL (`5/15m`) دون إضافة عدادات SQL مكررة لـ `login` أو `MFA`.
   - إضافة ضوابط مكملة للتسجيل، واستعادة كلمة المرور، وتأكيد البريد/إعادة الإرسال، وواجهات الأعمال المناسبة.

### ب. البدائل المرفوضة
- الإبقاء على الذاكرة المحلية فقط (`PartitionedRateLimiter` لا يتوزع عبر Instances).
- تكرار عدادات SQL لـ `/login` أو `/2fa/*` فوق Lockout الموجود.
- اعتماد خوارزمية واحدة أو عتبات رقمية موحدة لجميع المسارات.

---

## 5. الأبعاد والخوارزميات وتوجيه السياسات (Dimensions, Algorithms & Policy Direction)

1. **أبعاد تحديد المعدل (Dimensions):**
   - فرض أبعاد مستقلة حيثما ينطبق: **`Per-IP`**، **`Per-Account`**، **`Per-Store / Tenant`** (عندما يقتضي سياق الأعمال)، و**`Per-Endpoint / Operation-Cost`**.
   - يمكن استخدام إشارة مجمعة **`Account + IP`** اختيارياً لرصد المخاطر الإضافي، **ولا تحل محل الحدود المستقلة**.
   - **منع حجب الخدمة عن المستخدم (`Attacker-Induced DoS`):** يُمنع أي تقييد حسابي يمكّن مهاجماً من تعطيل وصول مستخدم شرعي.
   - **الخصوصية:** استخدام معرفات حسابات مستعارة مبنية على **`HMAC`** لمفاتيح العدادات الموزعة؛ يُحظر وضع البريد النصي أو كلمات المرور أو التوكنات أو الأسرار في مفاتيح Redis أو سجلات Rate Limiting.
2. **اختيار الخوارزميات (Algorithm Selection):**
   - **Token Bucket:** مفضل لحركة API العامة والاندفاعات المضبوطة.
   - **Sliding Window:** للعمليات الحساسة التي تتطلب حدوداً زمنية أدق.
   - **Concurrency Limiter:** للعمليات المكلفة وحماية الموارد المقيدة.
   - **قاعدة:** لا توجد خوارزمية واحدة تناسب كل endpoint؛ ويُحسم الربط النهائي عبر تحليل التهديدات وتصميم التنفيذ واختبار الحمل.
3. **توجيه السياسات حسب المسار (Endpoint Policy Direction — دون فرض قيم رقمية موحدة):**

| المسار / العملية | الحماية المستهدفة |
|---|---|
| **Login** | Identity Lockout الموجود + حماية IP مستقلة + ضوابط Edge |
| **MFA verification** | عداد MFA الموجود + حماية IP مستقلة |
| **Registration** | حدود سرعة مستقلة للـ IP وللحساب/البريد + حماية من البوتات |
| **Password Reset** | حدود مستقلة لكل حساب ولكل IP + ضوابط `EmailCooldown`/`Outbox` الموجودة |
| **Resend Confirmation** | حدود لكل حساب ولكل IP + `Outbox` cooldown الموجود |
| **Confirm Email** | حماية من إساءة التحقق من التوكن دون قفل الحساب |
| **Store APIs** | حصص لكل متجر ولكل مستخدم ولكل endpoint حسب كلفة العملية |

---

## 6. معايير القبول والاعتماديات المؤجلة (`Stage 3`)

### أ. معايير القبول للأداء والمرونة والأمان
- إثبات الإنفاذ عبر عدة App Instances (`Cross-instance enforcement`).
- عدم تجاوز الحدود الموزعة تحت الطلبات المتزامنة.
- تصميم سلوك فشل Redis/Gateway صراحةً لكل endpoint (`Fail-open` مقابل `Fail-closed` بناءً على تحليل التهديدات والتوافر).
- مراعاة المستخدمين الشرعيين خلف `Shared NAT` في حدود IP، ومقاومة DoS المتعمد في ضوابط الحساب.
- حماية مفاتيح `HMAC` وخطة تدويرها.
- مقاييس الرصد: الطلبات المقبولة/المرفوضة، استجابات `HTTP 429`، كمون المحدد (`limiter latency`)، أخطاء الخلفية (`backend errors`)، ونمو الأقسام (`partition growth`).
- اختبارات الحمل: قياس كمون `P95`/`P99` والإنتاجية (`throughput`).
- اختبارات الأمان: distributed credential stuffing، إساءة التسجيل، إغراق استعادة كلمة المرور، والتزامن متعدد الـ Instances.
- *(لا تُخترع أرقام أداء أو عتبات رقمية هنا؛ تُحدد من قياسات خط الأساس ومتطلبات المنتج).*

### ب. حالة التنفيذ والتحقق المتبقية (Implementation & Verification Status)
- **منفذ في الكود:** `RedisAccountRateLimiter` (`StackExchange.Redis` `3.5.0`، سكربت Lua ذري لنافذة منزلقة مع TTL، مفاتيح `HMAC-SHA256`، `Retry-After`، فشل مغلق `503` في Production) و`InMemoryAccountRateLimiter` (عند `RateLimiting:UseRedis=false` أو خارج Production دون Redis).
- **معلق للتحقق التشغيلي:** (1) اختبار خادم Redis حي متعدد الـ Instances (`Cross-instance enforcement`)؛ (2) ضبط `KnownProxies`/`KnownNetworks` في بيئة الاستضافة؛ (3) طبقة Edge/CDN/WAF؛ (4) اختبارات الحمل `P95`/`P99` و`GAP-018`؛ (5) تدوير مفاتيح `HMAC` ومقاييس الرصد.
