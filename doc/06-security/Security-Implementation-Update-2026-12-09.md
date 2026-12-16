# تحديث التنفيذ الأمني للمصدر — 2026-12-09

> **Historical record (superseded by `2026-12-16` updates):** هذه الوثيقة توثق حزمة `2026-12-09` التاريخية. للاطلاع على الوضع الحالي بعد تنفيذ `MerchantOwner` MFA و`WP-SEC-A..E` ونتائج الاختبارات الفعلية على `.NET 10.0.404` وSQL Server، راجع [Security-Assessment-and-Remediation-Plan.md](./Security-Assessment-and-Remediation-Plan.md) و[Security-Sign-Off.md](./Security-Sign-Off.md) و[Security-Test-Matrix.md](./Security-Test-Matrix.md).

**الحالة:** Source hardening applied; automated execution is pending a compatible .NET/Node toolchain.  
**المصدر:** أرشيف `RetailFlow-Audit.zip` المرفوع في هذه المحادثة؛ لا يحتوي الأرشيف على `.git`، لذلك لا يمكن إثبات الفرع أو commit SHA.  
**النطاق:** `src/`, `tests/`, `web/`, `.github/workflows/`، والوثائق المرتبطة مباشرةً بالأمن والجودة والتشغيل.

> تسجل هذه الوثيقة تغييرات المصدر الفعلية في هذه الحزمة، ولا تدّعي أن جميع بوابات Production أُغلقت. لا يمكن من ZIP وحده إنشاء شهادات أو إدارة Redis/SQL/SMTP أو إثبات سلوك WAF/Proxy أو إتمام اختبار اختراق خارجي. كذلك لم تُشغّل الاختبارات في بيئة التنفيذ الحالية بسبب عدم توفر .NET SDK وكون Node المثبت أقدم من الحد الذي يطلبه المشروع.

## 1. التغييرات المنفذة في المصدر

| ID | الملف/المكوّن | التغيير | الأثر الأمني |
|---|---|---|---|
| SRC-SEC-01 | `ProductHostExtensions.cs`, `RetailFlowIdentityScopeMiddleware.cs` | `/health/live` وحده يبقى probe عاماً بلا dependency checks. `/health/ready` يبقى عاماً ويعرض حالة مختصرة. `/health/ready/details` يحمل `IdentityScopeMetadata(Platform)` ثم يتطلب سياسة `PlatformAdmin` التي تتطلب `mfa_enrolled=true` و`amr=mfa` خارج Development. تعيين Platform scope ضروري حتى يمر Cookie validation عبر `ScopedUserStore` قبل Authorization. | منع المستخدمين العاديين والمجهولين من قراءة أسماء فحوص SQL/Outbox ومددها وأوصافها وبياناتها التفصيلية مع الحفاظ على قابلية وصول PlatformAdmin. |
| SRC-SEC-02 | `ProductHostExtensions.cs` | أضيف Fixed Window rate limit مستقل لـ `/health/*` باستثناء `/health/live`، مقسّم حسب IP، افتراضياً `30` طلباً لكل `60` ثانية، مع التحقق عند startup. | تقليل إساءة استخدام readiness checks دون إبطاء liveness probe أو جعله تابعاً لقاعدة البيانات. المحدد ما زال In-Memory لكل App Instance. |
| SRC-SEC-03 | `IfMatchHeaderParser.cs`, `IfMatchPrecondition.cs`, `MerchantEndpoints.cs`, `CustomerOrderEndpoints.cs`, `CartService.cs`, `MerchantCatalogService.cs`, `MerchantStoreService.cs` | توحيد معالجة `If-Match` عبر Cart وCustomer/Merchant Orders وMerchant Category/Product/Inventory/Delivery-Zone mutations: Strong ETags فقط، دعم قوائم ETags، دعم wildcard كصيغة مستقلة، واستخدام `TryParseStrictList` لمنع إسقاط عناصر القائمة غير الصالحة؛ الرأس المشوّه يُرفض بـ `400`. تمت المحافظة على مورد السلة الافتراضي الفارغ الذي يعيد ETag `"empty"`؛ وهو تمثيل منطقي قائم حتى قبل إنشاء صف `Carts`. | منع Weak ETag من اجتياز المقارنة القوية، ومنع تجاهل الرأس المشوّه أو اختيار أول Tag فقط، وتطبيق عقد precondition متسق عبر الموارد القابلة للتعديل. |
| SRC-SEC-04 | `.github/workflows/security-supply-chain.yml` | أضيف `npm audit --audit-level=high` وWeb CycloneDX SBOM مقيد إلى `@cyclonedx/cyclonedx-npm@7.0.1` ورفعه كـ artifact مستقل. تقرأ `npm audit` وCycloneDX ملف `package-lock.json` دون تثبيت dependencies الخاصة بالتطبيق. أداة CycloneDX نفسها تُجلب بإصدار مثبت عبر `npx` مع تعطيل npm lifecycle scripts (`npm_config_ignore_scripts=true`). | توسيع فحص الاعتماديات إلى `web/package-lock.json` بدلاً من الاكتفاء بمجلد `src/` الخاص بـ .NET، وتقليل تنفيذ كود طرف ثالث في job تدقيق لا يحتاج إلى تثبيت الحزم. |
| SRC-SEC-05 | `.github/workflows/security-supply-chain.yml` | أضيف CodeQL مستقل بلغة `javascript-typescript` مع `build-mode: none`، وأُبقي CodeQL C# منفصلاً؛ تم تحديث CodeQL Action إلى `v4.39.5` المثبت على SHA كامل `915412ff23e8b7659517e607487dbeae018f2934`. | توسيع SAST إلى React/TypeScript دون خلط build requirements بين C# وJavaScript/TypeScript، واستخدام إصدار CodeQL Action الحالي بتاريخ 2026-12-09. |
| SRC-SEC-06 | `MerchantEndpoints.cs`, `CustomerOrderEndpoints.cs`, `IOrderService`, `OrderService.cs` | توحيد عمليات تعديل الطلبات على `IfMatchPrecondition` بعد إزالة parser النصي القديم: Strong comparison، قائمة ETags، wildcard مستقل، `400` للرأس غير الصالح، و`412` عند عدم وجود مطابقة. بقيت المسارات التي كان If-Match فيها اختيارياً اختيارية، والمسارات التي تشترطه تستمر بإرجاع `428` عند غيابه. تظل عمليات Idempotency replay تُفحص قبل ETag عندما يقتضي عقد إعادة المحاولة ذلك. | منع تعديل الطلبات برأس ضعيف/مشوّه أو تجاهل عناصر قائمة ETags، مع المحافظة على replay الآمن. |
| SRC-SEC-07 | `.github/workflows/security-supply-chain.yml` | تمت ترقية Actions التي كانت تعمل بـ Node 20 إلى runtimes Node 24 بعد إزالة Node 20 من GitHub-hosted runners في 23 سبتمبر 2026 وفق إعلان GitHub النهائي: Gitleaks `v3.0.0`، Anchore SBOM `v0.24.4`، checkout `v7.0.1`، setup-dotnet `v6.1.0`، setup-node `v7.2.0`، upload-artifact `v7.0.2`. تم تعطيل upload/release upload الداخلي في Anchore واستخدام artifact action المستقل مع الإبقاء على `contents: read`. جميع الـ Actions مثبتة على commit SHA كامل. | منع فشل الفحوص الأمنية بسبب runtime منتهي الدعم، مع تقليل صلاحيات job الخاصة بتوليد SBOM. لا تزال نتيجة GitHub Actions الفعلية مطلوبة لإثبات النجاح. |

### ملاحظة مهمة حول `If-Match`

وفق RFC 9110 §13.1.1، المقارنة في `If-Match` قوية؛ Weak ETags لا تُطابق. `*` قيمة wildcard صحيحة بحد ذاتها وتتحقق من وجود المورد، ولا تعني مطابقة نسخة بعينها. سلة RetailFlow تمثل مورداً منطقياً حتى لو لم يكن لها صف محفوظ بعد، لأن `GET /cart` يعيد تمثيل السلة الفارغة وETag `"empty"`. لذلك يدعم التنفيذ `"empty"` و`*` لهذا المورد بدلاً من اعتباره غير موجود لمجرد غياب صف SQL.

## 2. الاختبارات المضافة أو المعدلة

| الاختبار | ما يغطيه | الحالة في هذه الحزمة |
|---|---|---|
| `CartConcurrencyTests.CartIfMatch_UsesStrongComparisonAndVirtualEmptyCartEtag` | ETag السلة الفارغة، رفض Weak ETag بـ `412`, قبول قائمة Strong ETags، قبول wildcard، رفض header مشوّه أو mixed malformed list بـ `400` دون تنفيذ التعديل. | أُضيف/عُدّل؛ لم يُنفّذ بسبب غياب .NET SDK. |
| `ProductHostIntegrationTests.DevelopmentHost_StartsAndServesLiveReadyAndOpenApi` | المجهول لا يستطيع قراءة تفاصيل Health في Development (`401`). | عُدّل؛ لم يُنفّذ بسبب غياب .NET SDK. |
| `BackendGapCompletionTests.MerchantCatalog_ReadDraftZoneFulfillment_AndIfMatchPreconditions_AndProblemDetailsWork` | مستخدم التاجر لا يستطيع قراءة Health details (`403`). | عُدّل؛ لم يُنفّذ بسبب غياب .NET SDK. |
| `MerchantCatalogConcurrencyTests.Category_IfMatch_Missing_Weak_Invalid_Stale_Multiple_And_Valid_Semantics` | Missing/weak/malformed/stale/multiple/valid tags على Category mutation؛ تغطية مماثلة لإصدارات Product/Inventory/Delivery Zone موجودة ضمن اختبارات الملف. | موجود/مُحدّث؛ لم يُنفّذ بسبب غياب .NET SDK. |
| `FailedDeliveryApiAndServiceTests.EndToEndGate_Fail_CancelPostDispatch_MixedDisposition_NoDoubleWriteOff_AndRetryIdempotency` | Weak/malformed/stale/list/wildcard If-Match على Merchant Order mutations مع missing precondition وIdempotency replay. | عُدّل؛ لم يُنفّذ بسبب غياب .NET SDK. |
| `PlatformAdminMfaHardeningTests.TestD_E_F_G_PlatformAdminMfa_Login_Totp_Recovery_Replay_And_ConcurrentRecovery` | جلسة PlatformAdmin بعد نجاح MFA تستطيع الوصول إلى Health details. | عُدّل؛ لم يُنفّذ بسبب غياب .NET SDK. |
| `SecCode03RateLimitingTests.HealthReadiness_IsRateLimitedPerIp_WhileLivenessRemainsExempt` | readiness محدود لكل IP، بينما liveness يبقى مستثنى ويعيد `200`. | أُضيف؛ لم يُنفّذ بسبب غياب .NET SDK. |

## 3. ما بقي مفتوحاً — لا يمكن إغلاقه من ZIP وحده

| المجال | الحالة | متطلبات الإغلاق |
|---|---|---|
| `D-05` MFA لجميع الأدوار وPasskeys | **Partially implemented / Stage 3 deferred**: TOTP MFA مفروض حالياً لـ `PlatformAdmin`؛ MFA الخاص بـ `Customer` و`MerchantOwner` لا يزال اختيارياً، وPasskeys غير موجودة في Product Host. لا يُفرض هذا التغيير في هذه الحزمة دون إتمام مسار التسجيل/الاسترداد والـ step-up واعتماد توافق WebAuthn المطلوب في D-05، لأن الإنفاذ الجزئي قد يقفل حسابات قائمة أو يضعف الاسترداد. | تنفيذ PoC WebAuthn على .NET 10 وReact، وتكامل `ScopedUserStore` و`SqlSessionTicketStore` وClaims/Recovery/Step-up، ثم ترحيل/إنفاذ سياسة جميع الأدوار. لا يتم فرضها جزئياً دون تدفق Enrollment/Recovery صالح. |
| SQL Server Production TLS/identity/at-rest | **Not verified operationally**. | إعداد Server certificate موثوق، `Encrypt=True;TrustServerCertificate=False`, حساب Runtime محدود، حسابات Migration/Backup/DBA منفصلة، TDE/backup encryption، SQL Audit، وRestore Drill مع RPO/RTO معتمدين. لا يمكن إثباتها دون إعداد الخادم والشهادات الفعلية. |
| Data Protection Production keys/certificate recovery | **Implemented in code / Production provisioning not verified**. | إيداع شهادة X.509 الفعلية والسابقة في Secret/Certificate Store، اختبار التدوير واستعادة المفاتيح على instance ثانية، وتوثيق الوصول والنسخ الاحتياطي. |
| Redis distributed/global rate limit | **Partially implemented**: Account limits تدعم Redis؛ Global HTTP IP limit وHealth limit محليان لكل instance. | اختيار معتمد بين Redis موزع أو WAF/API Gateway، ثم اختبار عدة instances مع proxy topology حقيقي. |
| Reverse proxy / WAF | **Not verified**. | توثيق `KnownProxies`/`KnownNetworks`، عزل Kestrel عن الإنترنت المباشر، اختبار spoofed `X-Forwarded-*` وHost، وضبط WAF/edge limits. |
| Email delivery | **Implemented adapter/outbox; Production provider unverified**. | اختيار D-06، تهيئة DNS SPF/DKIM/DMARC، signatures/Webhooks، bounce/complaint suppression واختبارات التسليم. |
| Telemetry / SIEM / alerts | **Partially implemented**: Structured ILogger, correlation, ActivitySource/Meter؛ لا يوجد دليل على OTLP exporter/SIEM live. | إضافة exporter مع secrets وTLS، dashboards/alerts، retention/redaction واختبار end-to-end. |
| Browser E2E + Axe on Product Host | **Conditional** عبر `PLAYWRIGHT_E2E_ENABLED`; لا توجد بيئة/credentials مرفقة تسمح بتحويله إلى gate إلزامي آمن. | تجهيز staging environment مع بيانات اختبار غير إنتاجية وSecret handling، ثم تفعيل المتغير واشتراط job في Branch Protection. |
| API BOLA/BFLA/BOPLA matrix | **Partially verified** في بعض مسارات tenant isolation؛ لم يتم استكمال تدقيق كل route وnested object/overposting. | إكمال actor × endpoint × resource matrix وإضافة negative tests لكل route. |
| Privacy / Jordan PDPL | **Not legally verified**. | Data inventory, retention, processors, cross-border transfer, rights/incident handling ومراجعة قانونية مؤهلة. |
| Load / concurrency performance | **Not verified under load**. | k6/NBomber على topology قريب من Production مع نتائج P95/P99 وSQL/Redis saturation. |

## 4. أوامر التحقق المطلوبة في بيئة المطور/CI

```powershell
# Backend (بعد تثبيت .NET SDK المحدد في global.json وSQL Server test fixture)
dotnet restore RetailFlow.slnx --locked-mode
dotnet build RetailFlow.slnx -c Release --no-restore
dotnet test tests/RetailFlow.Api.IntegrationTests/RetailFlow.Api.IntegrationTests.csproj -c Release --no-build --filter "FullyQualifiedName~CartIfMatch_UsesStrongComparisonAndVirtualEmptyCartEtag|FullyQualifiedName~DevelopmentHost_StartsAndServesLiveReadyAndOpenApi|FullyQualifiedName~PlatformAdminMfa_Login_Totp"

# Frontend / dependency supply chain (باستخدام Node يطابق web/package.json)
cd web
npm ci
npm audit --audit-level=high
npm run typecheck
npm run lint
npm test -- --run
```

يجب تشغيل `ci.yml` و`security-supply-chain.yml` عبر GitHub Actions للتحقق من Build/Tests، وCodeQL C# وJavaScript/TypeScript، وGitleaks، ورفع ملفي SBOM. تحديث Actions إلى Node 24 يعالج توافق الـ runtime في المصدر لكنه لا يثبت نجاح workflow حتى تظهر نتيجة Run فعلية.

## 5. المراجع الرسمية المستخدمة

- OWASP ASVS 5.0.0: https://owasp.org/www-project-application-security-verification-standard/
- RFC 9110 §13.1.1 (If-Match): https://www.rfc-editor.org/rfc/rfc9110.html#section-13.1.1
- Microsoft `EntityTagHeaderValue.TryParseStrictList`: https://learn.microsoft.com/en-us/dotnet/api/microsoft.net.http.headers.entitytagheadervalue.tryparsestrictlist?view=aspnetcore-10.0
- ASP.NET Core Health Checks (.NET 10): https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/health-checks?view=aspnetcore-10.0
- ASP.NET Core Rate Limiting (.NET 10): https://learn.microsoft.com/en-us/aspnet/core/performance/rate-limit?view=aspnetcore-10.0
- GitHub CodeQL workflow configuration (including `javascript-typescript`): https://docs.github.com/en/code-security/reference/code-scanning/workflow-configuration-options
- GitHub final Node 20 runner removal announcement (2026-09-23): https://github.blog/changelog/2026-09-23-node-20-is-no-longer-available-in-github-actions/
- Gitleaks Action v3 release (Node 24 migration): https://github.com/gitleaks/gitleaks-action/releases/tag/v3.0.0
- Anchore SBOM Action release (Node 24 runtime): https://github.com/anchore/sbom-action/releases/tag/v0.24.4
- GitHub Actions metadata/runtime syntax: https://docs.github.com/en/actions/reference/workflows-and-actions/metadata-syntax
- GitHub CodeQL Action changelog (`v4.39.5`, 2026-11-24): https://github.com/github/codeql-action/blob/main/CHANGELOG.md
- npm audit: https://docs.npmjs.com/cli/v10/commands/npm-audit/
- CycloneDX npm CLI: https://github.com/CycloneDX/cyclonedx-node-npm
- NIST SP 800-63B-4: https://csrc.nist.gov/pubs/sp/800/63/B/4/final
- Microsoft SqlClient `TrustServerCertificate`: https://learn.microsoft.com/en-us/dotnet/api/microsoft.data.sqlclient.sqlconnectionstringbuilder.trustservercertificate

## 6. قرار الإغلاق

**النتيجة:** Source hardening changes are ready for human review; **not ready for Production Security Sign-off** until tests execute in compatible CI and the operational gates above have evidence. لا يوجد commit SHA أو branch يمكن إثباتهما لأن ملف ZIP لا يتضمن `.git`.
