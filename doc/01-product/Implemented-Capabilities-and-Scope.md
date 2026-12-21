# النطاق والقدرات المنفذة

> المعرفات التالية `OBS-*` معرفات توثيقية جديدة لوصف ما لوحظ في التنفيذ. ليست متطلبات أصلية معتمدة من مالك المنتج.

| ID | القدرة الملحوظة | الحالة | دليل التنفيذ الأساسي |
|---|---|---|---|
| OBS-001 | إنشاء متجر بحالة PendingApproval مع StoreSettings | Implemented | `PlatformStoreService.CreateStoreAsync` |
| OBS-002 | اعتماد/رفض/تعليق متجر مع قيود انتقال | Implemented | `Store.cs`, `PlatformStoreService` |
| OBS-003 | حل متجر Active من route slug لكل طلب متجر | Implemented | `StoreResolutionEndpointFilter`, `StoreDirectoryResolver` |
| OBS-004 | عرض هوية المتجر العامة ومعلومات Branding | Implemented | `PublicCatalogEndpoints`, `PublicCatalogQueryService` |
| OBS-005 | عرض delivery zones المفعّلة فقط | Implemented | `GetEnabledDeliveryZonesAsync` |
| OBS-006 | عرض فئات فعّالة ومنتجات Published فقط | Implemented | `PublicCatalogQueryService` |
| OBS-007 | البحث والفرز والترقيم للمنتجات | Implemented | `CatalogProductsQuery`, `PublicCatalogEndpoints` |
| OBS-008 | قراءة تفاصيل منتج وصوره | Implemented | `GetProductDetailsAsync` |
| OBS-009 | تعديل Branding والعناوين وخيارات التوصيل ومناطق التوصيل مع تسجيل تدقيق التاجر (`Audit:`) | Implemented | `MerchantEndpoints`, `MerchantStoreService` |
| OBS-010 | CRUD محدود للفئات والمنتجات والصور والمخزون مع تسجيل تدقيق التاجر (`Audit:`) | Implemented | `MerchantEndpoints`, `MerchantCatalogService` |
| OBS-011 | مصادقة ASP.NET Core Identity (`Store` و`PlatformAdmin`)، وMFA/TOTP إلزامي لـ `PlatformAdmin` و`MerchantOwner` (قائم على `MfaChallenges` لـ `MerchantOwner` مع `/auth/mfa/enroll/*` و`/auth/mfa/verify`)، وتأكيد بريد إلزامي `RequireConfirmedEmail = true`، ودعوات التجار (`MerchantInvitations`)، وسياسة كلمات مرور `15..128` + HIBP k-anonymity | Implemented | `AuthEndpoints`, `AuthService`, `MfaChallenge`, `MerchantInvitation`, `PlatformSecurityOptions` |
| OBS-012 | Cookie authentication مع SQL-backed ticket store (idle/absolute timeout) وData Protection بشهادة X.509 | Implemented | `ProductHostExtensions`, `SqlSessionTicketStore`, `DataProtectionSetup` |
| OBS-013 | Cart per store/customer مع ETag/`If-Match` و`RowVersion` | Implemented | `Cart`, `CartService`, customer endpoints |
| OBS-014 | Checkout مع Idempotency-Key، cart snapshot hash، processing lease، واسترداد الأعطال | Implemented | `CheckoutService`, `CheckoutRequest` |
| OBS-015 | حجز مخزون للطلب وتحريره/تثبيته حسب الحالة + تحرير الحجوزات المنتهية دورياً | Implemented | `InventoryItem`, `CheckoutService`, `OrderService`, `MaintenanceBackgroundService` |
| OBS-016 | Customer order history/details/cancel | Implemented | `CustomerOrderEndpoints`, `OrderService` |
| OBS-017 | Merchant order confirm/reject/fulfillment/COD collect مع تسجيل تدقيق التاجر (`Audit:`) | Implemented | `MerchantEndpoints`, `OrderService` |
| OBS-018 | Health live/ready/details؛ `/health/live` dependency-free، `/health/ready` coarse status، `/health/ready/details` PlatformAdmin + MFA بعد تعيين Platform Identity Scope؛ حدود IP محلية لفحوص readiness/details. يشمل تتبع `CorrelationIdMiddleware` (`X-Correlation-ID`) وOpenAPI في Development | Implemented in source; production proxy/WAF limits remain unverified | `ProductHostExtensions`, `RetailFlowIdentityScopeMiddleware`, `CorrelationIdMiddleware`, `EmailOutboxHealthCheck` |
| OBS-019 | Rate limiting (محلي + موزع بـ Redis fail-closed `503` في الإنتاج عبر Lua script ومفاتيح HMAC)، Security response headers، وCSRF (`X-CSRF: 1` + `Origin`) | Implemented | `ProductHostExtensions`, `RedisAccountRateLimiter`, `RetailFlowExceptionHandler` |
| OBS-020 | Email Outbox موثوق في SQL Server مع معالجة خلفية، احتفاظ (`Retention`)، وCooldown ذري في SQL | Implemented | `EmailOutboxProcessor`, `EmailOutboxRetentionProcessor`, `SqlEmailCooldownStore` |
| OBS-021 | تتبع الطلبات العامة (`POST /api/stores/{slug}/orders/track`) برقم الطلب ورقم الهاتف (`FixedTimeEquals`) مع Rate Limiting لكل رقم طلب | Implemented | `CustomerOrderEndpoints`, `OrderService.TrackPublicOrderAsync` |
| OBS-022 | واجهة React/TypeScript SPA تحت `web/` (المتجر، السلة، الدفع، طلبات العميل، لوحة التاجر، تدفق MFA للتاجر، وإدارة المنصة) | Implemented & Quality-Gated | `web/src/features/*`, `web/src/app/*`, `web/e2e/*` |
| OBS-023 | العلامات التجارية (`Brands`)، متغيرات المنتجات (`ProductVariants`)، سجل SKU، العمليات الجماعية، وتصدير CSV مع حماية Formula Injection | Implemented | `MerchantEndpoints`, `MerchantCatalogService`, `CsvExportSanitizer` |
| OBS-024 | المنتجات المحفوظة للعميل (`CustomerSavedProducts`) ومزامنة السلة/المحفوظات | Implemented | `CustomerSavedProductsEndpoints`, `CustomerSavedProductService` |
| OBS-025 | دليل العملاء للتاجر، مركز الإشعارات الدائم (`MerchantNotificationOutbox`)، وتقارير المبيعات والطلبات والمخزون | Implemented | `MerchantEndpoints`, `MerchantOverviewService`, `MerchantNotificationInboxService`, `MerchantReportsService` |
| OBS-026 | الدفتر المالي للـ COD (`CodCollectionLedgerEntries` append-only) وجلسات المطابقة النقدية (`CashReconciliationSessions`) | Implemented | `MerchantEndpoints`, `FinancialOperationsService` |
| OBS-027 | المرتجعات والاسترداد النقدي (`CustomerReturns`) وجلسات الجرد الدوري للمخزون (`StockCountSessions`) مع أقفال كل بند | Implemented | `MerchantEndpoints`, `CustomerReturnService`, `StockCountService` |
| OBS-028 | مزود البريد `BrevoEmailSender` وWebhook حظر البريد `POST /api/webhooks/email/brevo` (`EmailSuppressions`) | Implemented | `BrevoEmailSender`, `EmailWebhookEndpoints`, `SqlEmailSuppressionStore` |
| OBS-029 | قوالب النشر الحاوي والمراقبة (`Dockerfile`, `deploy/docker-compose.prod.yml`, `ObservabilitySetup` OTLP) | Implemented in Repo (Live Provisioning Pending) | `Dockerfile`, `deploy/docker-compose.prod.yml`, `ObservabilitySetup` |

## خارج النطاق المثبت (Post-MVP / Future)

لم يظهر في Product Host عند baseline الحالي (`main` @ `ce338fb0049fae4b23415cc2e7b98248319735b8`): بوابة دفع إلكتروني، رسوم/ضرائب معقدة، كوبونات، شحن مع شركات خارجية، SMS، تعدد مستودعات، Passkeys/FIDO2، أو نشر Production حي مُدار على خوادم إنتاجية.

وجود مفاهيم في Roadmap أو في `experiments/` لا يغير حالة هذه القائمة. يجب إضافة كل قدرة جديدة إلى هذا الجدول بعد ربطها بـ endpoint وخدمة واختبار.

### حدود Multi-Vertical غير المنفذة عند هذا baseline

قرار المنتج متعدد القطاعات معتمد، لكن قدرات التصميم التالية **ليست Implemented** في Product Host عند `main` @ `ce338fb0049fae4b23415cc2e7b98248319735b8`:
- لا يوجد `CommerceVertical` أو `StoreVerticalProfile`؛ `StoreType` ما زال `Physical/OnlineOnly`.
- `ElectronicsCatalogDefaults.AddMissing` موجود كمساعد اختياري يزرع العناصر المفقودة فقط؛ `PlatformStoreService.CreateStoreAsync` لا يستدعيه، والمتجر الجديد يبدأ بلا Categories/Brands/Products. هذا ليس Vertical Template Engine عاماً.
- لا يوجد Attribute Template/typed attribute engine؛ `ProductSpecification` ما زال Group/Name/Value نصياً.
- `Product.CategoryId` تصنيف أساسي واحد مطلوب؛ لا يوجد Product-to-many-categories mapping.
- `ProductOption` لا يملك جدول قيم مسموحة منفصلاً؛ `ProductVariantOptionValue` يحتفظ بالقيمة كنص.
- لا توجد صور مرتبطة بالـ Variant أو swatches.
- لا يوجد Variant-level CompareAtPrice مستقل؛ فالسعر المرجعي الحالي على Product.
- لا يوجد InventoryLocation/InventoryLevel لتعدد المواقع.

هذه عناصر تصميم مستهدف موثقة في PR #110، وليست قدرات حالية أو متطلبات تشغيلية منجزة. لا تُغيّر حالة أي بند إلى Implemented حتى يظهر التنفيذ في endpoint/service/persistence والاختبارات.
