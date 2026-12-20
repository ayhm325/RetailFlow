# SEC-CODE-03 — مواصفة قرار معمارية تحديد المعدل (Rate Limiting Architecture Decision)


> **مصالحة مصدر 2026-12-09:** هذه الوثيقة تتضمن لقطة أقدم من `RetailFlow-Audit.zip`، وليست دليلاً على حالة الأرشيف الحالي. المصدر الحالي يضم React/TypeScript في `web/`، ويحمل تحديثات Health وIf-Match وSupply Chain في [Security-Implementation-Update-2026-12-09.md](./Security-Implementation-Update-2026-12-09.md). لا تُعد أرقام ASVS أو حالات CI القديمة إعادة تحقق حالية؛ لا يوجد `.git` داخل ZIP ولا تم تشغيل الاختبارات في بيئة هذه المراجعة.

> **مصالحة مع `main` @ `7e1295a` (2026-12-20):** تمت مراجعة `ProductHostExtensions.cs` و`LiveRedisGlobalRateLimiterTests.cs` فعليًا؛ `GlobalLimiter` **لم يعد** محليًا فقط عند تفعيل Redis، بل يستخدم `RedisHttpPartitionRateLimiter` بثلاثة مفاتيح تقسيم (تُخفى بـ `HMAC-SHA256` في Redis): **`auth:ip:{ip}`** لمسارات المصادقة الحساسة، و**`catalog:ip:{ip}`** لقراءة الكتالوج العامة (مع وضع تدهور متحكم به عند انقطاع Redis)، و**`global:ip:{ip}`** لبقية مسارات الـ API (عبر `BuildRateLimitPartitionKey`). كما يُستثنى `/health/live`، وتبقى مسارات `/health*` والأصول الثابتة (`static:ip:{ip}`) محددة محليًا في الذاكرة. في `LiveRedisGlobalRateLimiterTests`، يثبت `LiveRedis_TwoApiInstances_ShareGlobalPartition_AndBlockArbitrarySlugs` مشاركة **`catalog:ip:{ip}`**، ويثبت `LiveRedis_TwoApiInstances_ShareGlobalIpPartition_ForNonAuthNonCatalogRoutes` مشاركة **`global:ip:{ip}`**. ما يزال مفتوحًا: اختبار عمليتين/حاويتين منفصلتين تمامًا على مستوى OS/Container في Staging، وإعداد `KnownProxies`/`KnownNetworks` الفعلية وEdge/WAF، وحصص per-store/per-user المتخصصة.

**المعرف:** `SEC-CODE-03` (استكمال `SEC-01` — راجع قرار المالك `D-01` في [Stage-2-Owner-Decisions.md](./Stage-2-Owner-Decisions.md))  
**الطبقة (Tier):** `Tier 3 — Security / Architecture / Data Integrity`  
**المستودع / الفرع:** `ayhm325/RetailFlow` — `security/redis-global-limiter-proof` (مبني على `main` @ `c0f531d`)  
**تاريخ التحديث:** `2026-12-20` (مصالحة توثيقية مع التنفيذ الفعلي و`LiveRedisGlobalRateLimiterTests`)  
**الحالة:** **`REDIS-WP-01: CLOSED — APPROVED` | `WP-02: CLOSED — CI VERIFIED` | `WP-SEC-C: IMPLEMENTED & VERIFIED IN LIVE REDIS TESTS`** *(تبقى `KnownProxies`/`KnownNetworks` الإنتاجية، Edge/WAF، اختبارات الحمل، والتحقق من حاويتين/عقدتين مستقلتين في Staging أعمالًا تشغيلية منفصلة).*

---

## 1. التنفيذ الحالي في الكود (Current Implementation)

يعتمد النظام حالياً على أربع آليات منفصلة في `src/`، لكل منها وظيفة محددة ولا تغني إحداها عن الأخرى:

1. **Distributed Per-Account & Account+IP Rate Limiter (`D-01`)** ([RedisAccountRateLimiter.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Infrastructure/Identity/RedisAccountRateLimiter.cs), [DependencyInjection.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Infrastructure/DependencyInjection.cs#L103-L141), [RetailFlowExceptionHandler.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Api/Hosting/RetailFlowExceptionHandler.cs#L157-L188)):
   - يستخدم `StackExchange.Redis` `3.5.0` لتنفيذ سكربت Lua ذري لنافذة منزلقة (`SlidingWindowLuaScript`) مع مهلة انتهاء صريحة (`PEXPIRE`) ومفاتيح مستعارة بـ `HMAC-SHA256` (`rl:acct_ip:{op}:{scope}:{hmacAccount}:{hmacIp}` و`rl:acct:{op}:{scope}:{hmacAccount}` و`rl:http:{hmacPartition}`), وإرجاع `Retry-After` عند التجاوز (`RateLimitExceededException` -> `429`).
   - يفشل مغلقاً (`RateLimitServiceUnavailableException` -> `503 Service Unavailable` (`rate_limit_unavailable`) مع `Retry-After: 5`) في كل بيئة خارج `Development` عند تعذر الاتصال بـ Redis أو أخطاء Redis/Timeout، **دون أي Runtime fallback إلى InMemory**.
   - **سياسة البيئات (`REDIS-WP-01`):**
     - `Development`: يُسمح باستخدام `InMemoryAccountRateLimiter` وفق الإعدادات المعتمدة، ويمكن تفعيل Redis صراحةً عبر `RateLimiting:UseRedis=true` أو تزويد سلسلة اتصال.
     - كل بيئة خارج `Development` (`Staging`، `Production`، وأي بيئة أخرى): **Redis إلزامي** و**لا يُسمح باستخدام `InMemoryAccountRateLimiter`**؛ يفشل الإقلاع (`ValidateOnStart()`) إذا ضُبط `RateLimiting:UseRedis=false` أو غابت/تعطلت صيغة سلسلة الاتصال (`RateLimiting:RedisConnectionString` / `ConnectionStrings:Redis`) أو غاب `RateLimiting:HmacKeyBase64` (`>= 32` بايت Base64).
   - **دورة حياة الاتصال والجاهزية (`RedisRateLimiterHealthCheck`):** يُسجّل `ConnectionMultiplexer` كـ singleton مشترك مع `AbortOnConnectFail = false` لإعادة الاتصال التلقائي دون إعادة تشغيل؛ وتفشل نقاط `/health/ready` و`/health/ready/details` (`503 Unhealthy`) إذا كان المجمّع مفصولاً أو فشل `PING` المحدود زمنياً، بينما يبقى `/health/live` مستقلاً عن Redis.
   - **حدود التحقق:** بالإضافة إلى اختبارات المحاكاة، توجد اختبارات تكامل فعلية مع Redis حي (`LiveRedisRateLimitingTests` و`LiveRedisGlobalRateLimiterTests`، ضمن `[Trait("Category", "LiveRedis")]`). في `LiveRedisGlobalRateLimiterTests`: يثبت `LiveRedis_TwoApiInstances_ShareGlobalPartition_AndBlockArbitrarySlugs` مشاركة **`catalog:ip:{ip}`** (عبر مسارات الكتالوج بـ slugs عشوائية)، ويثبت `LiveRedis_TwoApiInstances_ShareGlobalIpPartition_ForNonAuthNonCatalogRoutes` مشاركة **`global:ip:{ip}`** (عبر مسارات غير مصادقة وغير كتالوج)، ويثبت `LiveRedis_DisconnectMidOperation_Returns503_AndRecoversOnReconnectWithoutRestart` و`LiveRedis_UnavailableRedisEndpoint_FailsClosedWith503` الفشل المغلق `503 rate_limit_unavailable` على مسارات المصادقة مع وضع التدهور المتحكم به لقراءة الكتالوج والتعافي التلقائي دون إعادة تشغيل. **تظل حدود الإثبات:** التشغيل داخل عملية الاختبار نفسها لا يثبت نشرًا متعدد العمليات/الحاويات أو عقد إنتاجية.
2. **Global HTTP/IP Rate Limiter (`RedisHttpPartitionRateLimiter` عند تفعيل Redis، و`In-Memory` فقط في `Development` بدون Redis)** ([ProductHostExtensions.cs](file:///c:/Users/ayhm325/source/RetailFlow/src/RetailFlow.Api/Hosting/ProductHostExtensions.cs)):
   - في البيئات خارج `Development` (وعند تفعيل Redis)، يستخدم `options.GlobalLimiter` صنف `RedisHttpPartitionRateLimiter` الذي يمرر الطلبات إلى `RedisAccountRateLimiter.TryAcquireHttpPartitionAsync(...)` بحصص مشتركة في Redis (تُخفى المفاتيح بـ `HMAC-SHA256`).
   - `PermitLimit = 120`، `AuthPermitLimit = 20`، `WindowSeconds = 60`، `QueueLimit = 0`.
   - مفاتيح التقسيم الفعلية: **`auth:ip:{ip}`** لمسارات المصادقة الحساسة (`IsSensitiveAuthPath`)، و**`catalog:ip:{ip}`** لقراءة الكتالوج العامة (`IsPublicCatalogReadPath`)، و**`global:ip:{ip}`** لبقية مسارات API (`BuildRateLimitPartitionKey`) — ولا يجزّئ أيًّا منها حسب `slug` غير موثوق. يُستثنى `/health/live`، بينما تبقى مسارات `/health*` (`health-ready:ip:{ip}`) والأصول الثابتة/SPA (`static:ip:{ip}`) محددة محليًا في الذاكرة.
3. **Identity Account Lockout** ([DependencyInjection.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Infrastructure/DependencyInjection.cs#L89-L91)):
   - قفل الحساب بعد `5` محاولات كلمة مرور فاشلة لمدة `15` دقيقة (`MaxFailedAccessAttempts = 5`, `DefaultLockoutTimeSpan = 15m`)، وقفل MFA بعد `5` محاولات TOTP/Recovery فاشلة لمدة `15` دقيقة في [AuthService.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Infrastructure/Identity/AuthService.cs).
4. **Email Cooldown & Durable Outbox (`WP-SEC01-C` / `F-06`)** ([SqlEmailCooldownStore.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Infrastructure/Identity/SqlEmailCooldownStore.cs)):
   - تحمي `forgot-password` و`resend-confirmation` و`register` عبر SQL `dbo.EmailCooldownReservations` (`sp_getapplock` + بصمة HMAC-SHA256 للحساب والمستلم بـ `60s`).
5. **Forwarded Headers** ([ProductHostExtensions.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Api/Hosting/ProductHostExtensions.cs)):
   - يعتمد `UseForwardedHeaders()` على الإعداد الافتراضي (Loopback فقط) ما لم تُضبط `KnownProxies`/`KnownNetworks`؛ وقد ثُبّت تجاهل ترويسة `X-Forwarded-For` غير الموثوقة في `SecCode03RateLimitingTests`.

---

## 2. الفجوة المثبتة وتغطية المسارات (Proven Gap & Endpoint Coverage)

| المسار الفعلي | الحماية الحالية | الفجوة المتبقية |
|---|---|---|
| `POST /api/stores/{slug}/auth/login` | Redis `auth:ip:{ip}` (`AuthPermitLimit=20/60s`) + Redis `rl:acct`/`rl:acct_ip` + Identity Lockout `5/15m` | غياب `KnownProxies`/`KnownNetworks` الفعلية وطبقة Edge/WAF واختبار حاويتين منفصلتين في Staging |
| `POST /api/platform/auth/login` | Redis `auth:ip:{ip}` (`AuthPermitLimit=20/60s`) + Redis `rl:acct`/`rl:acct_ip` + Identity Lockout `5/15m` + MFA Lockout (`5/15m`) | نفس الفجوة في Edge/WAF و`KnownProxies` واختبار حاويتين منفصلتين في Staging |
| `POST /api/stores/{slug}/auth/register` | Redis `auth:ip:{ip}` (`AuthPermitLimit=20/60s`) + Redis `AccountRateLimiter` | غياب `KnownProxies`/`KnownNetworks` الفعلية وطبقة Edge/WAF ضد البوتات متعددة الـ IPs |
| `POST /api/stores/{slug}/auth/forgot-password` و`/api/platform/auth/forgot-password` | Redis `auth:ip:{ip}` (`AuthPermitLimit=20/60s`) + Redis `AccountRateLimiter` + SQL `EmailCooldown` (`60s`) | غياب `KnownProxies`/`KnownNetworks` الفعلية وEdge/WAF |
| `POST /api/stores/{slug}/auth/reset-password` و`/api/platform/auth/reset-password` | Redis `auth:ip:{ip}` (`AuthPermitLimit=20/60s`) + Redis `AccountRateLimiter` | غياب `KnownProxies`/`KnownNetworks` الفعلية وEdge/WAF |
| `POST /api/stores/{slug}/auth/confirm-email` | Redis `auth:ip:{ip}` (`AuthPermitLimit=20/60s`) + Redis `AccountRateLimiter` | غياب `KnownProxies`/`KnownNetworks` الفعلية وEdge/WAF |
| `POST /api/stores/{slug}/auth/resend-confirmation` | Redis `auth:ip:{ip}` (`AuthPermitLimit=20/60s`) + Redis `AccountRateLimiter` + SQL `EmailCooldown` (`60s`) | غياب `KnownProxies`/`KnownNetworks` الفعلية وEdge/WAF |
| `POST /api/stores/{slug}/auth/2fa/*` و`/api/platform/auth/2fa/*` | Redis `auth:ip:{ip}` (`AuthPermitLimit=20/60s`) + MFA Lockout `5/15m` (SQL ذري) | غياب `KnownProxies`/`KnownNetworks` الفعلية وEdge/WAF |
| قراءة الكتالوج العامة (`Public Catalog GET`) | Redis `catalog:ip:{ip}` (`PermitLimit=120/60s`) + وضع تدهور متحكم به عند انقطاع Redis | غياب `KnownProxies`/`KnownNetworks` الفعلية وEdge/WAF وقياس الحمل |
| بقية واجهات المتاجر والمنصة (`Store & Platform APIs`) | Redis `global:ip:{ip}` (`PermitLimit=120/60s`) | غياب حصص موزعة متخصصة لكل متجر ولكل مستخدم ولكل endpoint بحسب كلفة العملية |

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
   - **تم اعتماد Redis في الكود كآلية Distributed Rate Limiting للتطبيق** (مفروضة خارج `Development` في `AccountRateLimitingOptionsValidator` و`GlobalLimiter`).
   - يُعد **API Gateway مُدار / خدمة تحديد معدل مشتركة** بديلاً معمارياً مكافئاً مستقبلاً على مستوى الشبكة.
   - **قرار تشغيلي منفصل لا يزال مفتوحاً:** اختيار مزود Redis المُدار وبنية استضافته وتكلفته ومستوى توافره في بيئة `Production` الفعلية.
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
- **منفذ في الكود (`REDIS-WP-01`):** `RedisAccountRateLimiter` (`StackExchange.Redis` `3.5.0`، سكربت Lua ذري لنافذة منزلقة مع TTL، مفاتيح `HMAC-SHA256`، `Retry-After`، فشل مغلق `503`، `AbortOnConnectFail=false` لإعادة الاتصال التلقائي)، وفرض Redis و`HmacKeyBase64` ومنع `UseRedis=false` في `Staging`/`Production`/غير `Development` عبر `AccountRateLimitingOptionsValidator`، و`RedisRateLimiterHealthCheck` ضمن `/health/ready` (`/health/live` معفى)؛ و`InMemoryAccountRateLimiter` محصور بـ `Development` (وبالاختبارات المعزولة عبر `UseInMemoryRateLimiterForTestOnly` في مشروع الاختبارات فقط).
- **معلق للتحقق التشغيلي والقيود المتبقية:** (1) التحقق في نشر فعلي متعدد العمليات/العُقد (عمليتين/حاويتين منفصلتين)، إذ إن اختبارات `LiveRedisGlobalRateLimiterTests` نُفذت داخل عملية الاختبار نفسها؛ (2) حصص موزعة متخصصة لكل متجر/مستخدم/عملية مكلفة (حاليًا التوزيع عبر Redis يشمل `auth:ip` و`catalog:ip` و`global:ip` و`AccountRateLimiter`)؛ (3) ضبط `KnownProxies`/`KnownNetworks` في بيئة الاستضافة؛ (4) طبقة Edge/CDN/WAF؛ (5) اختبارات الحمل `P95`/`P99` و`GAP-018` وتدوير مفاتيح `HMAC`.

---

## 7. سجل الإغلاق والاعتماد الرسمي — REDIS-WP-01 (Formal Closure & Approval Record)

> **ملاحظة سجل تاريخي:** يعكس القسمان 7 و8 حالة الإغلاق السابقة لدمج `WP-SEC-C`. لاحقًا تم تحديث `GlobalLimiter` في `ProductHostExtensions.cs` لاستخدام `RedisHttpPartitionRateLimiter` (`auth:ip` و`catalog:ip` و`global:ip`) خارج `Development`؛ راجع المصالحة في أعلى الوثيقة والقسمَين 1 و2 للحالة الحالية.

### أ. حالة الاعتماد (Approval Status)
- **Work Package:** `REDIS-WP-01 — Distributed Rate Limiting Enforcement & Production Readiness`
- **Implementation Status:** `COMPLETE`
- **Independent Review:** `APPROVED` *(لا توجد أي ملاحظات Critical أو High أو Medium أو Low متبقية)*
- **Final Decision:** `APPROVED — IMPLEMENTATION AND INDEPENDENT REVIEW COMPLETE` (`REDIS-WP-01: CLOSED — APPROVED`)
- **Branch:** `feature/redis-wp-01-distributed-rate-limiting`
- **Base SHA (`origin/main`):** `2bb6129b15a85c220e0bc3cd4b3b55456c7e43e9`

### ب. أدلة التحقق النهائية (Verification Evidence)
1. **اختبارات نُفذت مباشرة أثناء المراجعة المستقلة النهائية:**
   - `SecurityBaselineRemediationTests`: **`4/4`** passed.
   - `SecCode03RateLimitingTests`: **`27/27`** passed.
   - المجموع المشترك للتحقق المباشر: **`31/31`** passed (`dotnet test ... --no-build --filter "FullyQualifiedName~SecurityBaselineRemediationTests|FullyQualifiedName~SecCode03RateLimitingTests"`).
   - بناء Release (`src/RetailFlow.Api/RetailFlow.Api.csproj`): **`0` warnings, `0` errors**.
   - `git diff --check`: **Passed** (`Exit Code 0`).
2. **نتائج مسجلة من جولة التحقق السابقة (لم يُعد تشغيلها في المراجعة المستقلة النهائية):**
   - حزمة التراجع المحددة لـ `REDIS-WP-01` (15 مجموعة عبر `(localdb)\MSSQLLocalDB`): **`115/115`** passed *(ولا تمثل تشغيل كامل مشروع اختبارات التكامل).*

### ج. ملخص النطاق المكتمل والقرارات التقنية (Completed Scope & Technical Decisions)
1. إلزامية Redis في كل بيئة خارج `Development`.
2. السماح بـ `InMemoryAccountRateLimiter` في `Development` فقط (ومحصوراً في الاختبارات المعزولة عبر `TestRedisConfigurationHelper.UseInMemoryRateLimiterForTestOnly` غير المرجع من كود الإنتاج).
3. فشل الإقلاع (`ValidateOnStart()`) خارج `Development` عند غياب أو عدم صلاحية إعدادات Redis أو تعطيل `RateLimiting:UseRedis`.
4. إدراج فحص اتصال Redis (`RedisRateLimiterHealthCheck`) ضمن فحوصات الجاهزية (`/health/ready` و`/health/ready/details`).
5. إبقاء فحص الحيوية (`/health/live`) مستقلاً عن Redis.
6. الحفاظ على سلوك الفشل المغلق (`Fail-Closed` -> `503 rate_limit_unavailable`) عند تعذر Redis.
7. فصل إعدادات Redis الاختبارية (`TestRedisConfigurationHelper`) عن إعدادات شهادة Data Protection (`TestDataProtectionCertHelper`).
8. إبقاء `GlobalLimiter` في `ProductHostExtensions.cs` محلياً لكل Instance (`per-instance`) دون تعديل.

### د. القيود المتبقية كأعمال تحقق مستقبلية (Explicit Remaining Limitations)
- تم التحقق من خادم Redis حي محليًا، ومن مشاركة الحصة بين مضيفي اختبار مستقلين يستخدمان Redis مشتركًا. لم يُثبت ذلك نشرًا متعدد العمليات/العُقد أو بيئة إنتاجية.
- يظل `GlobalLimiter` محليًا على مستوى العملية/النسخة (`process-local / per-instance`).
- تبقى `KnownProxies`/`KnownNetworks` وEdge/CDN/WAF واختبارات الحمل وقياس `P95`/`P99` وتدوير مفاتيح HMAC ضمن الأعمال التشغيلية المنفصلة.

### هـ. حدود الإغلاق (Closure Boundaries)
- أُنشئت commits ودُفعت إلى الفرع `feature/redis-wp-01-distributed-rate-limiting`؛ ويُجهز Pull Request للمراجعة مقابل `main`.
- لا يعني الإغلاق تنفيذ `merge` أو نشر (`deployment`)؛ كلاهما خارج النطاق ويحتاج موافقة مستقلة.
- يُغلق `REDIS-WP-01` و`WP-02` ضمن نطاق التنفيذ والاختبارات وCI الموثق فقط؛ ولا يمثل ذلك اعتمادًا تشغيليًا للإنتاج أو إغلاق القيود المذكورة أعلاه.


---

## 8. سجل إغلاق WP-02 — Live Redis Integration & CI Verification

### أ. النطاق والحالة
- **Work Package:** `WP-02 — Live Redis Integration, Multi-Host Verification, Outage/Recovery & CI`
- **Status:** `CLOSED — CI VERIFIED`
- **Branch:** `feature/redis-wp-01-distributed-rate-limiting`
- **Final implementation commit at CI verification:** `7a21a93775da5c1f35bfcb7c1296b89a8aa1cee3`
- **GitHub Actions:** [RetailFlow CI — Run #292](https://github.com/ayhm325/RetailFlow/actions/runs/49183298568)
- **Workflow result:** `completed / success` (2026-12-14).

### ب. مراحل التنفيذ والتحقق
1. **Phase 2.1 — Live Redis integration:** اختبارات فعلية ضد Redis 8 للتحقق من اتصال Redis وLua/key TTL وسلوك الحصص و429/Retry-After ومسار Login.
2. **Phase 2.2 — Two independent hosts:** مضيفان مستقلان عبر `WebApplicationFactory`، مع DI providers وRedis multiplexers منفصلة وRedis مشترك؛ تم التحقق من مشاركة الحصة في الاتجاهين. القيد: المضيفان داخل عملية اختبار واحدة، وليس عمليتين/حاويتين منفصلتين.
3. **Phase 2.3 — Outage/recovery/readiness:** إيقاف وإعادة تشغيل حاوية Redis نفسها، والتحقق من `/health/ready` و`/health/live` وسلوك Login أثناء الانقطاع وبعد التعافي، دون InMemory fallback خارج Development.
4. **Phase 2.4 — CI integration:** إضافة وظيفة CI مخصصة لـ Live Redis مع Redis 8 مثبت بالـ digest وSQL Server، وتشغيل اختبارات Redis الحية السبعة وجمع diagnostics.

### ج. أدلة CI النهائية — Run #292
- **Commit:** `7a21a93775da5c1f35bfcb7c1296b89a8aa1cee3`
- **SQL Integration Shard 1:** Success.
- **SQL Integration Shard 2:** Success.
- **SQL Integration Shard 3:** Success — يتضمن إصلاح إعداد Redis في `EmailHardeningTests.CreateProductionEmailFactory`.
- **Redis Integration (Redis 8 & SQL Server 2022):** Success — LiveRedis tests.
- **Build, SQL Integration & Playwright E2E:** Success.
- **Frontend Quality Gates (React / TypeScript):** Success.
- **Windows PowerShell 5.1 publish compatibility:** Success.
- **Assemble and verify Product Host publish artifact:** Success.
- **Frontend Browser E2E & Axe-Core:** Skipped by workflow; not counted as a successful executed job.
- **Overall workflow conclusion:** `success`.

### د. إصلاح اختبار Production factory
- **Root cause:** `EmailHardeningTests.CreateProductionEmailFactory` كان يضبط بيئة Production وشهادة الاختبار لكنه لا يمرر إعداد Redis المطلوب من `ValidateOnStart()`.
- **Minimal fix:** استدعاء `TestRedisConfigurationHelper.ApplyTestRedisConfig(values)` بعد `TestDataProtectionCertHelper.ApplyTestCertificate(values)`.
- **Changed file:** `tests/RetailFlow.Api.IntegrationTests/EmailHardeningTests.cs` فقط في commit الإصلاح.
- **Local evidence:** `TestB` و`TestI` نجحا منفصلين؛ `LiveRedis` = `7/7`؛ WP-01 regression = `31/31`; Release build = `0 warnings / 0 errors`.
- **Local-only caveat:** تشغيل Shard 3 محليًا أعطى `199/200` بسبب `TestC_DevelopmentWithoutSmtp_StartsAndSkipsSafely` وتأثير `Email:SmtpHost` الموجود في user-secrets على جهاز المطور. لم يُخفَ هذا الفشل أو يُعطل الاختبار؛ CI Shard 3 نجح بالكامل في Run #292.

### هـ. حدود هذا الإغلاق
- لا يثبت Run #292 نشرًا إنتاجيًا أو توزيعًا عبر عمليات/عُقد فعلية.
- لا يحول `GlobalLimiter` المحلي إلى limiter موزع.
- لا يغلق أعمال Edge/CDN/WAF أو `KnownProxies` أو اختبارات الأداء والحمل.
- لا يوجد Merge أو Deployment ضمن هذا السجل.
