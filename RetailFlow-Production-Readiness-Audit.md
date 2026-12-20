# تدقيق الجاهزية للإنتاج والاعتمادية — RetailFlow

> **نطاق وتاريخ الوثيقة:** بدأت هذه الوثيقة كتدقيق قراءة فقط على `main` @ `f638eff` (2026-12-20)، ثم حُدّثت تدريجياً أثناء تنفيذ ومراجعة المرحلة الأولى على فرع `feature/phase1-data-integrity-idempotency` لتعكس الأدلة الفعلية والنتائج الموثّقة. لا تمثّل هذه الوثيقة شهادة جاهزية للإنتاج.  
> **المرجع الحالي:** فرع `feature/phase1-data-integrity-idempotency` عند `4214d7a09ac10a0c43b370ec5da8b64958bd9634` (فوق `f8f241d` و`579dfde`، مبني على `main` @ `f638eff54cf0a2f2f4f6cc1dc6e93c79029f8a59`) + تعديلات محلية غير ملتزمة لتنفيذ **WP-01F/G/H**.  
> **تنبيه منهجي:** التمييز هنا صارم بين ما هو **منفّذ في الكود (`Implemented`)**، وما هو **مطبق جزئياً (`Partially implemented`)**، وما هو **ناقص (`Missing`)**، وما هو **خطر أو معطوب (`Risk/Broken`)**. نجاح الاختبارات المحلية أو CI لا يُعدّ شهادة جاهزية إطلاق إنتاجي دون استيفاء بوابات التشغيل والبيئة الحية.

---

## أولاً: الملخص التنفيذي للفئات الـ 12

| # | الفئة | الحالة العامة | أبرز دليل إيجابي | أهم فجوة أو خلل مكتشف | الأولوية |
|---|---|---|---|---|---|
| 1 | بيئة الإنتاج (`Production Environment`) | مطبق جزئياً | تحقق صارم من `AllowedHosts` و`DataProtection` X.509 و`__Host-` cookies وCSP بـ nonce | غياب `Cache-Control: immutable` للأصول المهجّأة؛ عدم توثيق `ForwardedHeaders__*` عند وجود Proxy | **P1** |
| 2 | النشر والإصدار (`Deployment & Release`) | **خطر / معطوب** | `Dockerfile` متعدد المراحل بمستخدم غير جذري + ترحيلات خارج وقت التشغيل | تعارض أسماء متغيرات `PlatformBootstrap` في `deploy/README.md:21`؛ وسم `sqlserver:2022-latest` غير مثبت؛ غياب دليل Rollback | **P1** |
| 3 | الأداء وتحمل الضغط (`Performance & Scalability`) | **خطر / ناقص** | لا يوجد sync blocking؛ استخدام `AsSplitQuery` في استعلامات `OrderService` و`MerchantCatalogService` | `/sitemap.xml` غير مقيّد (`ToListAsync` لكل المتاجر والمنتجات)؛ لا `CommandTimeout`؛ حذف غير مجزأ لـ `SessionTickets`/`MfaChallenges`؛ لا ضغط استجابات | **P1** |
| 4 | النقر المزدوج ومنع التكرار (`Idempotency`) | **Verified Locally / Partially Verified (CI pending)** | `CheckoutService` + `checkout-operation.ts` (storage-authoritative، read-back، `401`/`403` retention) + `CartCheckoutPage` (قفل كامل السلة والنموذج) + Playwright `page.reload()` + `MerchantOrderRecoveryPanel` + `CustomerReturnService` | التعديلات المحلية على `f8f241d` لم تُرفع بعد لـ CI؛ غياب endpoint خادم للاستعلام عن مصير `CheckoutRequest` بعد `ExpiresAtUtc` | **P0 → Mitigated (Open Decision: Server Expiry Resolution)** |
| 5 | التزامن وسلامة البيانات (`Concurrency & Data Integrity`) | مطبق (تم إغلاق قيود `CustomerReturns`) | قيود `CHECK` الخمسة على `CustomerReturns`/`CustomerReturnItems` + `RowVersion` + Ledger append-only | `FulfillmentAttempt` بلا `RowVersion`؛ معالجة `1205` محصورة في `CartService` و`RetryDeliveryAsync` | **P1** |
| 6 | موثوقية قاعدة البيانات (`Database Reliability`) | مطبق جزئياً | `45` ترحيل EF Core + فهارس مركبة مسبوقة بـ `StoreId` + قيود FK مركبة | لا `EnableRetryOnFailure` ولا `CommandTimeout`؛ لا تنظيف احتفاظ لجدول `CartAddOperations` | **P1** |
| 7 | الخدمات الخارجية (`External Dependencies`) | مطبق جزئياً | `RedisAccountRateLimiter` بـ circuit breaker + `BrevoEmailSender` بمهلة و`idempotencyKey` وoutbox | غياب `Microsoft.Extensions.Http.Resilience`/Polly؛ `HibpCompromisedPasswordChecker` بلا circuit breaker (ينتظر حتى `5s` عند العطل) | **P2** |
| 8 | الواجهة الأمامية والمتصفح (`Frontend & Browser`) | **خطر / مطبق جزئياً** | `apiRequest` يفرض `X-CSRF: 1` ويعالج `401` و`ProblemDetails` | `exportProductsCsv` يستدعي `fetch()` الخام؛ `GuestCartCheckoutPage.tsx:85` يواجه تصادم React keys؛ لا `vite:preloadError` ولا timeout/retry في `client.ts` | **P1** |
| 9 | الأمن والصلاحيات (`Security & Authorization`) | قوي جداً | `EndpointAuthorizationInventoryTests` (PR #80) + عزل `StoreId` + `RedisHttpPartitionRateLimiter` (PR #79) + CSP/CSRF | `RetailFlowExceptionHandler.cs:278-289` يعيد `argEx.Message` الخام لأي `ArgumentException` غير ملتقط؛ `img-src https:` إذا لم يُثبت `Security:CspImageOrigins` | **P1** |
| 10 | منطق الأعمال وتجربة المستخدم (`Business Logic & UX`) | **خطر / مطبق جزئياً** | توحيد تسميات الحالات + إعادة احتساب الإجمالي من الخادم | `CartCheckoutPage.tsx:82-84` لا يتحقق من `deliveryEnabled === false` عند وجود مناطق؛ `CustomerOrderDetailPage.tsx:394-398` يعرض نصاً مضللاً لحالة `PaymentStatus.Voided` | **P1** |
| 11 | المراقبة والتشغيل (`Observability & Operations`) | مطبق (كود) / **ناقص (Alerts)** | OpenTelemetry OTLP + `CorrelationIdMiddleware` + تصفية allowlisted audit logs | غياب قواعد التنبيه (Alerting rules) واللوحات؛ `EmailDeliveryFailures` لا يُزاد عند dead-letter في `EmailOutboxProcessor`؛ خدمات الخلفية لا تصدّر عدادات فشل | **P2** |
| 12 | الاستعادة والتعافي (`Recovery & DR`) | **خطر (إعداد Compose)** / قوي (سكربتات) | `backup-sql.sh` و`retention-sql.sh` و`Invoke-SqlRestoreDrill.ps1` + تشفير DataProtection | `docker-compose.prod.yml` يفرض TLS وتشفير النسخ وoff-site دون تهيئة شهادات SQL TLS أو شهادة تشفير النسخ أو `BACKUP_OFFSITE_COMMAND` افتراضي | **P1** |

---

## ثانياً: قائمة التدقيق التفصيلية لكل فئة

### 1. بيئة الإنتاج (`Production Environment`)
- **`Implemented`** — لا يوجد `appsettings.Production.json`؛ `appsettings.json` يقتصر على Logging وتُحقن الإعدادات عبر متغيرات البيئة (`deploy/docker-compose.prod.yml`).
- **`Implemented`** — تحقق `HostFilteringAllowedHostsValidator` يرفض `*` والقيم الفارغة و`0.0.0.0` خارج Development (`src/RetailFlow.Api/Hosting/ProductHostExtensions.cs:391-396, 813-855`).
- **`Implemented`** — `DataProtectionSetup.cs:32, 64-66, 325-387` يفرض شهادة X.509 RSA PKCS#12 في Production دون إمكانية التعطيل، ويخزّن المفاتيح في SQL مع دعم `PreviousCertificates`.
- **`Implemented`** — HTTPS/HSTS، كوكيز `__Host-` مع `HttpOnly` و`SecurePolicy.Always`، وعدم وجود CORS واسع (Same-Origin عبر Product Host).
- **`Partially implemented`** — `ForwardedHeaders` (`ProductHostExtensions.cs:163-195, 409, 1125-1178`): آمن ومقيد بـ `KnownProxies`/`KnownNetworks` عند التفعيل، لكن `docker-compose.prod.yml` لا يوثّق أو يضبط `ForwardedHeaders__*` عند النشر خلف Reverse Proxy.
- **`Partially implemented`** — `app.UseStaticFiles()` (`ProductHostExtensions.cs:610-611`) بلا `OnPrepareResponse` لضبط `Cache-Control: public, max-age=31536000, immutable` لأصول Vite المهجّأة في `wwwroot/assets/*`. (`index.html` يرسل `no-store` بشكل صحيح.)
- **`Partially implemented`** — `Dockerfile:31-46` يعمل بـ `USER app` و`read_only: true` و`tmpfs: [/tmp]`، لكن التشغيل الحي للتحقق من عدم وجود محاولات كتابة خارج `/tmp` غير منفّذ هنا.

### 2. النشر والإصدار (`Deployment & Release`)
- **`Risk/Broken` (P1)** — **تعارض أسماء متغيرات البيئة:** [deploy/README.md](file:///c:/Users/ayhm3/source/RetailFlow/deploy/README.md#L21) يوجّه لتعيين `PlatformAdmin__SeedEmail` و`PlatformAdmin__SeedPassword`، بينما [PlatformBootstrapHostedService.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Api/Hosting/PlatformBootstrapHostedService.cs#L30-L33) يقرأ فعلياً `PlatformBootstrap:AdminEmail` و`PlatformBootstrap:AdminPassword`.
- **`Risk/Broken` (P1)** — **صورة SQL Server غير مثبتة:** [docker-compose.prod.yml](file:///c:/Users/ayhm3/source/RetailFlow/deploy/docker-compose.prod.yml#L53) و`:71` يستخدمان الوسم المتغير `mcr.microsoft.com/mssql/server:2022-latest`.
- **`Partially implemented`** — فحص صحة `retailflow-api` في Compose يستخدم `/health/live` مع `curl -fk` بدلاً من `/health/ready` لبوابات التوجيه؛ كما أن `otel-collector` يفعّل المنفذ `:13133` دون تعريف healthcheck في Compose.
- **`Partially implemented`** — `deploy/.env.example:19-20` يوثق `abortConnect=true` بينما [DependencyInjection.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Infrastructure/DependencyInjection.cs#L159) يفرض `AbortOnConnectFail = false` (سلوك متعمد يحتاج توثيقاً).
- **`Missing` (P1)** — لا يوجد دليل موثق ومختبر لآلية **Rollback** للتطبيق أو الترحيلات (expand/contract) في `deploy/README.md` أو `doc/08-operations/`.

### 3. الأداء وتحمل الضغط (`Performance & Scalability`)
- **`Implemented`** — لا توجد أي استدعاءات blocking متزامنة (`.Result` / `.Wait()` / `.GetAwaiter().GetResult()`) في `src/`.
- **`Implemented`** — استعلامات `OrderService` (10 مواضع) و`MerchantCatalogService` (4 مواضع) تستخدم `.AsSplitQuery()`.
- **`Risk/Broken` (P1)** — **استعلام غير مقيّد في `/sitemap.xml`:** [StorefrontSeoEndpoints.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Api/Catalog/StorefrontSeoEndpoints.cs#L84-L136) يحمّل **جميع** المتاجر والتصنيفات والمنتجات المنشورة دفعة واحدة إلى الذاكرة بلا `Take()` أو sitemap index أو كاش خادم.
- **`Partially implemented`** — [MaintenanceBackgroundService.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Api/Hosting/MaintenanceBackgroundService.cs#L70-L91) ينفّذ `ExecuteDeleteAsync` غير مجزأ على `SessionTickets` و`MfaChallenges` (مخاطر أقفال وتضخم transaction log عند التراكم)، بعكس تنظيف `CheckoutRequests` المجزأ `500×10`.
- **`Missing`** — لا يوجد `CommandTimeout` صريح ولا `EnableRetryOnFailure` في `DependencyInjection.cs:47-55`، ولا `ResponseCompression` أو `OutputCache` في Product Host.

### 4. النقر المزدوج ومنع التكرار (`Duplicate Submission & Idempotency`)
- **`Implemented` (Backend)** — `CheckoutService.cs` + `UX_CheckoutRequests_StoreId_CustomerId_IdempotencyKey` (SHA-256 `RequestHash`، processing lease `60s`، احتفاظ `24h`، استرداد ذري ومصالحة).
- **`Implemented` (Backend)** — `RetryDeliveryAsync` (`UX_FulfillmentAttempts_StoreId_OrderId_RetryIdempotencyKey` + `UX_FulfillmentAttempts_StoreId_OrderId_Active`).
- **`Implemented` (Backend)** — `CartService.AddItemAsync` (`PK_CartAddOperations`).
- **`Implemented` (Backend)** — `RecordManualCodRefundAsync` محمي عبر `UX_CodCollectionLedger_StoreId_IdempotencyKey` + `CustomerReturn.RowVersion` (ملاحظة: يعيد `409` عند التنافس بدل Replay للـ DTO).
- **`Risk/Broken` (P0 — Frontend)** — [CartCheckoutPage.tsx](file:///c:/Users/ayhm3/source/RetailFlow/web/src/features/cart/pages/CartCheckoutPage.tsx#L172) و`:191`: يعتمد على React state `submitting` (ليس `useRef` متزامناً) ويولّد **`crypto.randomUUID()` جديداً مع كل محاولة إرسال**. عند انقطاع الشبكة أو `5xx` بعد وصول الطلب للخادم، تؤدي إعادة المحاولة لإرسال مفتاح جديد واحتمال **إنشاء طلب مكرر**! نفس النمط موجود في [MerchantOrderRecoveryPanel.tsx](file:///c:/Users/ayhm3/source/RetailFlow/web/src/features/merchant/components/MerchantOrderRecoveryPanel.tsx#L622). *(قارن بالنمط الصحيح في `cart-add-operation.ts:6-24` الذي يخزّن المفتاح في `sessionStorage`.)*
- **`Partially implemented` (P1 — Backend)** — [CustomerReturnService.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Infrastructure/Returns/CustomerReturnService.cs#L92-L220) يمنع تجاوز الكمية عبر `UPDLOCK, HOLDLOCK`، لكنه **بلا `Idempotency-Key`**؛ إذا كانت الكمية المتبقية ≥ ضعف الكمية المطلوبة، فإن طلبَي مرتجع متطابقَين ينجحان معاً.

### 5. التزامن وسلامة البيانات (`Concurrency & Data Integrity`)
- **`Implemented`** — قيود `CHECK` للمخزون (`OnHand >= 0`، `Reserved >= 0`، `Reserved <= OnHand`) + `RowVersion` على معظم الكيانات + trigger `TR_CodCollectionLedgerEntries_AppendOnly` يمنع الحذف وتعديل الحقول الثابتة.
- **`Partially implemented`** — [FulfillmentAttemptConfiguration.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Infrastructure/Persistence/Configurations/FulfillmentAttemptConfiguration.cs#L8-L64) بلا `RowVersion` (يعتمد على `Order.RowVersion` والـ filtered unique indexes).
- **`Partially implemented`** — [CustomerReturnConfiguration.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Infrastructure/Persistence/Configurations/CustomerReturnConfiguration.cs#L14) بلا SQL `CHECK` constraints لـ `Status` و`RefundStatus` و`EligibleRefundAmount >= 0`.
- **`Partially implemented`** — إعادة المحاولة عند SQL deadlock `1205` مطبّقة بالكامل فقط في `CartService.cs:468-495` (6 محاولات بـ backoff + jitter) وبقراءة replay واحدة في `OrderService.RetryDeliveryAsync`؛ بقية الخدمات (`CheckoutService`، `CustomerReturnService`، `StockCountService`، `MerchantCatalogService`) لا تعيد المحاولة عند `1205`.

### 6. موثوقية قاعدة البيانات (`Database Reliability`)
- **`Implemented`** — `45` ترحيل EF Core (الأحدث: `20261219110047_AddCustomerReturnItemRestockedVariantId.cs`) + فهارس مركبة مسبوقة بـ `StoreId` للطلبات والمنتجات والمخزون والسلات + قيود FK مركبة لعزل المستأجر.
- **`Missing` (P1)** — لا يوجد `EnableRetryOnFailure` ولا `CommandTimeout` صريح في `src/` (مع ملاحظة أن تفعيل `EnableRetryOnFailure` يتطلب تغليف معاملات `BeginTransactionAsync` بـ `CreateExecutionStrategy`).
- **`Partially implemented`** — جدول `CartAddOperations` لا يملك وظيفة احتفاظ/تنظيف في `MaintenanceBackgroundService.cs`، وسينمو بلا حد.

### 7. الخدمات الخارجية (`External Dependencies`)
- **`Implemented`** — `RedisAccountRateLimiter` مزوّد بـ circuit breaker مخصص (`3` أخطاء، `15s` كسر، مهلة `1500ms`)؛ يغلق بفشل آمن (`503`) لمسارات المصادقة ويهبط لحد محلي لقراءات الكتالوج العامة عند توقف Redis.
- **`Partially implemented`** — `BrevoEmailSender` (`TimeoutSeconds`, default `15s`) يرسل `idempotencyKey` ويعالج `duplicate_parameter` كقبول، لكن بلا HTTP retry/circuit breaker (يعتمد على `EmailOutboxProcessor`).
- **`Partially implemented`** — `HibpCompromisedPasswordChecker` (`TimeoutMilliseconds`, default `5000ms`) يغلق بفشل آمن (`503`) دون circuit breaker — عند تعطل HIBP ينتظر كل تسجيل/تغيير كلمة مرور حتى 5 ثوانٍ.
- **`Missing`** — لا وجود لحزم `Microsoft.Extensions.Http.Resilience` أو Polly.

### 8. الواجهة الأمامية والمتصفح (`Frontend & Browser Issues`)
- **`Implemented`** — `web/src/api/client.ts:44-88` يضيف `X-CSRF: 1`، ويستخدم `credentials: 'same-origin'`، ويعالج `401` و`ProblemDetails`.
- **`Risk/Broken` (P1)** — [merchant.api.ts](file:///c:/Users/ayhm3/source/RetailFlow/web/src/api/endpoints/merchant.api.ts#L824-L848): الدالة `exportProductsCsv` تستدعي `fetch()` الخام مع `credentials: 'include'` متجاوزةً `apiRequest` و`assertFirstPartyApiPath` ومعالج `401` و`ApiError`.
- **`Risk/Broken` (P1)** — [GuestCartCheckoutPage.tsx](file:///c:/Users/ayhm3/source/RetailFlow/web/src/features/cart/pages/GuestCartCheckoutPage.tsx#L85): يستخدم `key={item.productId}` بدلاً من `${item.productId}:${item.variantId ?? 'simple'}` مما يسبب تصادم React keys عند وجود متغيرين لنفس المنتج.
- **`Partially implemented` / `Risk`** — `RouteErrorBoundary.tsx:38-44`: زر `handleRetry` يكتفي بـ `hasError: false` ولا يعيد تحميل dynamic `import()` فاشل بعد النشر؛ ولا يوجد معالج `vite:preloadError`؛ ولا يوجد ErrorBoundary علوي يغطي `AppHeader` و`PortalPage` و`StoreFooter`.
- **`Missing`** — `web/src/api/client.ts:56-62`: لا توجد مهلة افتراضية (`AbortSignal.timeout`) ولا قراءة لـ `Retry-After` عند `429`/`503`.

### 9. الأمن والصلاحيات (`Security & Authorization`)
- **`Implemented`** — `EndpointAuthorizationInventoryTests.cs` (PR `#80`) يتحقق آلياً من كل `RouteEndpoint` وقائمة السماح المجهولة (`26` مساراً) وسياسات الوصول.
- **`Implemented`** — عزل المستأجر في `RetailFlowIdentityScopeMiddleware.cs`، CSRF (`X-CSRF: 1` + Fetch Metadata/Origin)، كوكيز `__Host-`، `SecurityStampValidator` بـ `ValidationInterval = TimeSpan.Zero`، و`LiveRedisGlobalRateLimiterTests.cs` (PR `#79`).
- **`Partially implemented` / `Risk` (P1)** — [RetailFlowExceptionHandler.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Api/Hosting/RetailFlowExceptionHandler.cs#L278-L289) يعيد `argEx.Message` الخام لأي `ArgumentException` غير ملتقط؛ و`img-src` يسمح بـ `https:` إن لم يُضبط `Security:CspImageOrigins` (`ProductHostExtensions.cs:518-520`).

### 10. منطق الأعمال وتجربة المستخدم (`Business Logic & UX`)
- **`Implemented`** — تطابق تسميات `OrderStatus`/`FulfillmentStatus`/`PaymentStatus` في `web/src/lib/order-labels.ts`، وإعادة احتساب الإجمالي من الخادم عند إنشاء الطلب.
- **`Risk/Broken` (P1)** — [CartCheckoutPage.tsx](file:///c:/Users/ayhm3/source/RetailFlow/web/src/features/cart/pages/CartCheckoutPage.tsx#L82-L84): لا ينتقل تلقائياً إلى وضع `Pickup` عندما يكون `store?.deliveryEnabled === false` مع وجود مناطق توصيل.
- **`Risk/Broken` (P1)** — [CustomerOrderDetailPage.tsx](file:///c:/Users/ayhm3/source/RetailFlow/web/src/features/orders/pages/CustomerOrderDetailPage.tsx#L394-L398): عند `PaymentStatus.Voided` يعرض النص المضلل `"Cash on Delivery (COD) — collected upon fulfillment."` بدل `getPaymentStatusLabel`.
- **`Missing` (قرار منتج)** — لا يوجد مسار `/returns` أو واجهة طلب مرتجع للعميل (المرتجعات حالياً يديرها التاجر فقط).

### 11. المراقبة والتشغيل (`Observability & Operations`)
- **`Implemented`** — `ObservabilitySetup.cs` + `deploy/otel-collector-config.yaml` لتصدير traces/metrics/allowlisted audit logs عبر OTLP مع فرض HTTPS في Production؛ `CorrelationIdMiddleware.cs` يعقّم `X-Correlation-ID`.
- **`Partially implemented`** — `RetailFlowTelemetry.EmailDeliveryFailures` يُزاد فقط في `EmailWebhookEndpoints.cs:92` وليس في `EmailOutboxProcessor` عند dead-lettering؛ خدمات الخلفية الأربع لا تصدّر عدادات فشل؛ `MaintenanceBackgroundService.cs:106` يغفل تسجيل `deletedMfaChallenges`.
- **`Missing` (P2)** — لا توجد قواعد تنبيه (Prometheus Alerts / Grafana Dashboards / SLO alerts) في `deploy/` أو `doc/08-operations/`.

### 12. الاستعادة والتعافي (`Recovery & Disaster Recovery`)
- **`Implemented` (سكربتات)** — `backup-sql.sh` و`retention-sql.sh` و`Invoke-SqlRestoreDrill.ps1` (Full→Diff→Log، `CHECKSUM`، `RESTORE VERIFYONLY`، SHA-256 manifest، `backup.lock`، `SQLCMDPASSWORD`).
- **`Risk/Broken` (P1 — عند النشر الفوري)** — `deploy/docker-compose.prod.yml` يفرض `Encrypt=True;TrustServerCertificate=False` و`REQUIRE_BACKUP_ENCRYPTION=true` و`REQUIRE_OFFSITE_BACKUP=true`، دون تهيئة شهادات SQL TLS أو شهادة تشفير النسخ في `init-least-privilege.sql` أو أمر `BACKUP_OFFSITE_COMMAND` افتراضي.
- **`Partially implemented`** — تضارب بسيط في توثيق `BACKUP_LOG_RETENTION_DAYS` بين `retention-sql.sh:10` و`Deployment-Runbook.md:14`؛ والمجلد المشترك `sql-backups` يحتاج عزل/توثيق مصادقة المانيفست.

---

## ثالثاً: جرد مستويات الاختبار الـ 9 وملاحظة السكربت المعطوب

| # | مستوى الاختبار | الحالة | الأدلة الموجودة | الفجوة |
|---|---|---|---|---|
| 1 | Unit | مطبق | `tests/RetailFlow.Domain.UnitTests` + Vitest في `web/src/` | يعمل في CI |
| 2 | Integration | مطبق | `tests/RetailFlow.Api.IntegrationTests` (3 Matrix Shards على SQL Server 2022 + `redis-integration` على Redis 8) | قوي جداً |
| 3 | Concurrency | مطبق (Backend) | `CartConcurrencyTests`, `CartLockOrderAndDeadlockTests`, `CartEtagCheckoutTests`, `OrderLifecycleConflictTests` | يغيب اختبار نقر مزدوج متزامن في الواجهة |
| 4 | Duplicate Submission | مطبق جزئياً | اختبارات Backend كاملة للـ Checkout/Delivery/Cart | يغيب اختبار إعادة المحاولة بنفس المفتاح في `CartCheckoutPage` و`MerchantOrderRecoveryPanel` (الخلل مؤكد أعلاه) |
| 5 | Load | **مطبق جزئياً (مسار معطوب)** | `scripts/load-tests/retailflow-load-test.js` (k6، قراءات عامة فقط `52 req/min`) | **[retailflow-load-baseline.ps1](file:///c:/Users/ayhm3/source/RetailFlow/scripts/perf/retailflow-load-baseline.ps1#L23) و`:44` يستدعي `/api/stores/$StoreSlug/products` (`404`) بدل `/api/stores/$StoreSlug/catalog/products`!** |
| 6 | Stress | ناقص | غير موجود في المستودع | مطلوب سيناريو stress/soak على staging لاكتشاف نقطة التشبع |
| 7 | E2E | مطبق | `web/e2e/*.spec.ts` (3 Playwright Shards + Axe-Core ضد Product Host في CI) | قوي جداً |
| 8 | Production Smoke | ناقص | `PublishedArtifactIntegrationTests` يختبر الـ publish محلياً/CI | لا يوجد سكربت smoke بعد النشر على بيئة حية |
| 9 | Recovery | مطبق جزئياً | `ApplicationRestoreDrillIntegrationTests`, `LiveRedisOutageAndRecoveryTests`, `test-backup-ops.sh`, `Invoke-SqlRestoreDrill.ps1` | لم يُنفذ Restore Drill حي على staging بعد |

---

## رابعاً: تقييم بوابة الجاهزية للإنتاج (12 بنداً)

| # | شرط القبول | التقييم الحالي | الدليل / الملاحظة |
|---|---|---|---|
| 1 | يبدأ الموقع بنجاح بإعدادات Production | **Not evidenced (live)** | `Dockerfile` و`PublishedArtifactIntegrationTests` و`frontend-e2e` تنجح بوضع `Production`، لكن `docker-compose.prod.yml` يفتقر لشهادات TLS/Backup وتعارض `PlatformBootstrap` في README |
| 2 | تعمل عمليات التسجيل والدخول والصلاحيات | **Pass (CI/Code)** | `EndpointAuthorizationInventoryTests`، `MerchantMfaEndToEndTests`، `RouteAuthorizationMatrixTests`، Playwright E2E |
| 3 | لا يؤدي إرسال Checkout مرتين إلى إنشاء طلبين | **Partially Verified (Local + Real Browser Reload; CI pending on local diff)** | تخزين `sessionStorage` إلزامي مع read-back verification (بلا `Map` مرجعي)، قفل كامل السلة والنموذج، احتفاظ بالمفتاح عند `401`/`403`/`5xx`/network/`checkout_concurrent_in_flight`، واختبار Chromium حقيقي `await page.reload()` (`checkout-recovery.spec.ts` `1/1`) |
| 4 | لا يحدث بيع زائد للمخزون عند التزامن | **Pass (SQL Tests)** | قيود `CK_InventoryItems_Reserved_NotExceed_OnHand` + `RowVersion` + اختبارات `CartEtagCheckoutTests` |
| 5 | لا تتكرر عملية الدفع أو الاسترداد | **Pass (COD scope)** | `UX_CodCollectionLedger_StoreId_IdempotencyKey` + `CustomerReturn.RowVersion` (ملاحظة: إنشاء المرتجع نفسه بلا `Idempotency-Key`) |
| 6 | تظل قاعدة البيانات متناسقة عند فشل منتصف العملية | **Pass (Tests)** | معاملات `ReadCommitted` + مصالحة ما بعد الخطأ في `CheckoutService` + `TR_CodCollectionLedgerEntries_AppendOnly` |
| 7 | يتحمل النظام حمل المستخدمين المستهدف | **Not evidenced** | لا يوجد Load/Stress test منفّذ على staging أو أهداف SLO/سعة معتمدة من المالك |
| 8 | تعمل Rate Limiting وTimeouts بصورة مناسبة | **Partially evidenced** | Redis Rate Limiting متحقق منه (PR #79)؛ ينقص `CommandTimeout` ومهلة `client.ts` وcircuit breaker لـ HIBP |
| 9 | يتعامل النظام مع توقف Redis والخدمات الخارجية دون إفساد البيانات | **Pass (Tests)** | `LiveRedisOutageAndRecoveryTests` + outbox للبريد (`EmailOutboxProcessor`) |
| 10 | توجد Logs وMetrics وAlerts قابلة للاستخدام | **Fail (Alerts missing)** | OpenTelemetry منفّذ بالكود، لكن لا توجد Alerts ولا SIEM حي ولا عدادات فشل لخدمات الخلفية/dead-letter |
| 11 | تنجح اختبارات Backup وRestore | **Partially evidenced** | السكربتات واختبار `test-backup-ops.sh` موجودة؛ تمرين الاستعادة الحي واعتماد `RPO/RTO` وتشفير النسخ ما زالت معلقة |
| 12 | توجد آلية نشر واستعادة إصدار موثقة ومختبرة | **Fail (Rollback missing)** | غياب دليل Rollback للتطبيق والترحيلات في `deploy/` |

---

## خامساً: خطة المعالجة المقترحة (مرتبة حسب أولويتك الهندسية)

1. **الشريحة 1 — سلامة البيانات ومنع التكرار (`P0`/`P1`):**
   - حفظ `Idempotency-Key` في `sessionStorage` + حارس `useRef` في `CartCheckoutPage.tsx` و`MerchantOrderRecoveryPanel.tsx` مع اختبارات إعادة المحاولة بعد `503`/timeout.
   - إضافة `Idempotency-Key` لإنشاء المرتجع (`CustomerReturnService.CreateReturnAsync`) أو توثيق قرار عدم الحاجة، وإضافة `CHECK` constraints لـ `CustomerReturns`.
   - إصلاح `CustomerOrderDetailPage.tsx` لحالة `PaymentStatus.Voided` و`CartCheckoutPage.tsx` لشرط `deliveryEnabled === false` و`GuestCartCheckoutPage.tsx` لمفتاح React.
2. **الشريحة 2 — الأداء والضغط (`P1`):**
   - تقييد `/sitemap.xml` (sitemap index أو حدود/كاش خادم) وتجزئة حذف `SessionTickets`/`MfaChallenges` وإضافة احتفاظ لـ `CartAddOperations`.
   - إصلاح المسار المعطوب في `scripts/perf/retailflow-load-baseline.ps1` وإضافة سيناريو k6 للعمليات الموثّقة واختبار Stress على staging.
3. **الشريحة 3 — بيئة الإنتاج والنشر (`P1`):**
   - توحيد أسماء متغيرات `PlatformBootstrap` في `deploy/README.md`، تثبيت وسم صورة SQL Server (أو digest)، إضافة `Cache-Control: immutable` للأصول المهجّأة، وتوثيق Rollback و`ForwardedHeaders__*` و`abortConnect`.
   - استكمال تهيئة TLS وBackup Encryption Certificate و`BACKUP_OFFSITE_COMMAND` (أو قرار تشغيل خارجي موثق).
4. **الشريحة 4 — المرونة والمراقبة (`P1`/`P2`):**
   - توحيد `exportProductsCsv` عبر `apiRequest` وإضافة timeout/`Retry-After` في `client.ts` ومعالجة `vite:preloadError`.
   - تعقيم `ArgumentException` في `RetailFlowExceptionHandler.cs:278-289`.
   - إضافة عدادات فشل `EmailOutbox` وخدمات الخلفية وإصلاح `deletedMfaChallenges` في السجل، ثم تعريف Alert rules.

---

## سادساً: سجل تنفيذ المرحلة الأولى — Phase 1 (مُحدّث 2026-12-20)

- **الفرع الفعلي:** `feature/phase1-data-integrity-idempotency` (مبني على `main` @ `f638eff54cf0a2f2f4f6cc1dc6e93c79029f8a59`).
- **الـ Commits المرفوعة على GitHub:** `579dfded343d33645f34a9f6af621c3b4c139213` ثم `f8f241dadb6b4d6a28025532ab7a7bda8736965d` (مطابق لـ `origin/feature/phase1-data-integrity-idempotency`).
- **التعديلات المحلية الحالية فوق `4214d7a` (غير ملتزمة وغير مدفوعة):** **WP-01F** (`Order.CheckoutIdempotencyKey`, `Order.CheckoutRequestHash`, فهرس `UX_Orders_StoreId_CustomerId_CheckoutIdempotencyKey`, ترحيل `20261220134235_AddOrderDurableCheckoutIdempotency`, `CheckoutService.ResolveCheckoutAsync`, `POST /api/stores/{slug}/checkout/resolve`, `DurableCheckoutResolutionTests.cs`) + **WP-01G/H** (`hasStorageUnavailable` يقفل السلة والنموذج مع زر `Re-check Storage`، والتحقق من إعادة قراءة الحذف في `completeCheckoutOperation`، واستدعاء `resolveCheckout` عند تجاوز `23h`).
- **تعارض عقد معماري مكتشف (Stop Condition — يتطلب قرار مالك المشروع):**
  - **العقد الحالي المعتمد (`ADR-005`/`AUD-004`)**: يختبر `CheckoutIdempotencyExpirationTests.CoreRetention_CompletedBeginsAtCompletion_ExactBoundaryReclaims_AndPreservesPersistedId` (أسطر `260–278`) و`HttpPostCheckout_ExpiredKey_ReclaimsAtomically_Returns201_AndPreservesRowId` (أسطر `591–614`) أن إعادة استخدام نفس `Idempotency-Key` بعد مرور `24h` مع سلة جديدة **تُسترد ذرياً وتنشئ طلباً ثانياً (`201 Created`)**.
  - **متطلب WP-01F الجديد**: يُلزم أن يبقى `Idempotency-Key` للطلب المكتمل مرتبطاً دائماً بنفس `Order` حتى بعد انتهاء `24h` وحذف `CheckoutRequest`.
  - **النتيجة الفعلية (`task-541` على LocalDB):** اجتاز **`57/59`** اختباراً (شاملة `DurableCheckoutResolutionTests` و`EndpointAuthorizationInventoryTests` وجميع اختبارات WP-03/WP-04) وفشل فقط هذان الاختباران المعتمدان سابقاً؛ لم يتم إضعافهما أو تعديلهما التزاماً بسياسة الحوكمة (`AGENTS.md`).
- **نتائج GitHub Actions على `4214d7a`:**
  - `RetailFlow Security and Supply Chain` (`50631944837`): **Success** (`Dependency Review (PR)` و`Security Gate` `skipped` لأنه push وليس PR).
  - `RetailFlow CI` (`50631944814`): كان `in_progress` — `Frontend Quality Gates` فشل مجدداً في الاختبار المتقلب الموجود أصلاً على `main` (`MerchantMfaFlow.test.tsx:87-88`، `313/314` ناجح)؛ `SQL Shards 1/2/3` قيد التشغيل وقت الفحص؛ `Redis 8` و`Backup Ops` و`Product Host Build/Unit/Spike` ناجحة.
- **حالة المرحلة الأولى:** **`Blocked — Contract Conflict (ADR-005/AUD-004 vs WP-01F) & CI Failure`** حتى يحسم مالك المشروع الخيار بين تعديل `ADR-005`/`AUD-004` لربط المفتاح المكتمل بالطلب للأبد (الموصى به) أو الإبقاء على إعادة استخدام المفتاح بعد `24h`.

| WP | الحالة | السبب الجذري | الملفات المتغيرة | التحقق (RED → GREEN + مراجعة مستقلة) | التراجع |
|---|---|---|---|---|---|
| **WP-01** (Checkout Idempotency & Reload Recovery — P0) | **Verified Locally (Pending Push/CI; Server Expiry Open)** | (1) `579dfde` مسح العملية المعلقة عند فراغ السلة؛ (2) `f8f241d` احتفظ بـ `Map` مرجعي وتجاهل أخطاء `sessionStorage` ولم يقفل السلة أو النموذج ولم يثبت `page.reload()` حقيقي أو `401`/`403` | `checkout-operation.ts`، `checkout-operation.test.ts` (جديد)، `CheckoutPanel.tsx`، `CartCheckoutPage.tsx`، `CartCheckoutPage.test.tsx`، `web/e2e/checkout-recovery.spec.ts` (جديد) | RED: `checkout-operation.test.ts` (`9` failed / `1` passed). GREEN: `10/10` unit، `13/13` `CartCheckoutPage.test.tsx`، `71/71` ملف / `314/314` Vitest، `vite build` (`2.36s`)، وPlaywright Chromium الحقيقي `page.reload()` (`1/1` ضد `dist/` بتوجيه route-intercepted محاكى لضياع الاستجابة). المراجع المستقل: `Critical: 0, Important: 0, Minor: 3`. | تغيير واجهة فقط؛ تراجع فوري |
| **WP-02** (Merchant Delivery Retry Idempotency — P0) | **Verified (`579dfde` + CI `50629608571`)** | `MerchantOrderRecoveryPanel.tsx` اعتمد على state `busyAction` وولّد UUID جديداً لكل نقرة Confirm Retry | `MerchantOrderRecoveryPanel.tsx`، `MerchantOrderRecoveryPanel.test.tsx` | RED: `expected length 1 got 2`. GREEN: `4/4` (الاحتفاظ بالمفتاح عند `order_concurrency_conflict` ونقل الإنشاء داخل `runAction`) | تغيير واجهة فقط؛ تراجع فوري |
| **WP-03** (Customer Return Creation Idempotency — P1) | **Verified (LocalDB + CI Shards)** | `CustomerReturnService.CreateReturnAsync` كان بلا `Idempotency-Key` رغم قفل `UPDLOCK, HOLDLOCK` | `ReturnContracts.cs`، `CustomerReturn.cs`، `CustomerReturnConfiguration.cs`، `CustomerReturnService.cs`، `MerchantEndpoints.cs`، ترحيل `20261220122746_AddCustomerReturnIdempotencyAndConstraints.cs`، الاختبارات | LocalDB (`16/16`) + `SQL Integration Shard 1/2/3` ناجحة في CI `50627830222` و`50629608571` | أعمدة `NULL` وفهرس مفلتر؛ `Down()` يعكس التغيير بأمان |
| **WP-04** (`CustomerReturns` SQL Constraints — P1) | **Verified (LocalDB + CI Shards)** | غياب قيود `CHECK` على `CustomerReturns` و`CustomerReturnItems` | `CustomerReturnConfiguration.cs`، `20261220122746_AddCustomerReturnIdempotencyAndConstraints.cs`، `CustomerReturnIntegrityAndIdempotencyTests.cs` | RED على LocalDB (`Status = 99`). GREEN: القيود الخمسة + `Quantity >= 1` (`547`) + `SQL Integration Shard 1/2/3` ناجحة | `Down()` يسقط القيود الخمسة فقط |
| **WP-05** (Frontend Business Logic — P1) | **Verified (`579dfde` + CI `50629608571`)** | (A) `PaymentStatus.Voided`؛ (B) `deliveryEnabled === false`؛ (C) `key={item.productId}` في `GuestCartCheckoutPage` | `CustomerOrderDetailPage.tsx`، `CartCheckoutPage.tsx`، `GuestCartCheckoutPage.tsx` + الاختبارات | RED ثم GREEN؛ ناجحة ضمن `Frontend Quality Gates` في CI `50629608571` | تغيير واجهة فقط؛ تراجع فوري |

### نتائج GitHub Actions الفعلية
- **`579dfde` — `RetailFlow Security and Supply Chain` (`50627830193`):** **Success**
- **`579dfde` — `RetailFlow CI` (`50627830222`):** **Failure** — `Frontend Quality Gates` فشل في `MerchantMfaFlow.test.tsx:87-88` (غير ناتج عن المرحلة الأولى؛ `git diff main` فارغ)، وحجب E2E وPublish.
- **`f8f241d` — `RetailFlow Security and Supply Chain` (`50629608623`):** **Success**
- **`f8f241d` — `RetailFlow CI` (`50629608571`):** **Failure**
  - **Success:** `Frontend Quality Gates`, `Product Host Build, Unit & Spike Tests`, `SQL Integration Shard 1/2/3`, `Redis Integration (Redis 8 & SQL Server 2022)`, `Backup Operations Security & Integrity Tests`, `Playwright Shard 2/3 & 3/3`, `Windows PowerShell 5.1 publish compatibility`, `Assemble and verify Product Host publish artifact`.
  - **Failure:** `Frontend Browser E2E & Axe-Core (Playwright Shard 1/3)` — `40 passed, 1 flaky, 1 failed, 2 did not run`; الفشل في `e2e/merchant-operations.spec.ts:270:5` (`audits public Storefront with axe-core in RTL & LTR`, timeout عند `#btnLang` بعد `90s`).

### ملخص أوامر التحقق المحلية (التعديلات الحالية فوق `f8f241d`)
- `npm run typecheck` (`tsc -b`) → **Exit 0**
- `npm run lint` (`eslint .`) → **Exit 0**
- `npx vitest run` (المجموعة الكاملة) → **71/71 files, 314/314 Passed** (`checkout-operation.test.ts` `10/10`, `CartCheckoutPage.test.tsx` `13/13`)
- `npm run build` (`tsc -b && vite build`) → **Exit 0** (`2.36s`)
- `npx playwright test e2e/checkout-recovery.spec.ts --reporter=list` (Chromium حقيقي ضد `vite preview` + `dist/` + route-intercepted simulation) → **1/1 Passed** (`17.6s`)
- `git diff --check` → **Exit 0**
