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
| OBS-011 | مصادقة ASP.NET Core Identity (`Store` و`PlatformAdmin` و`PlatformAdmin` MFA/TOTP، تأكيد بريد إلزامي `RequireConfirmedEmail = true`، تسجيل عام غير كاشف `200 OK`، وسياسة كلمات مرور `15..128` Unicode code points + `NFC` + HIBP k-anonymity بمهلة 5s) | Implemented | `AuthEndpoints`, `AuthService`, `RetailFlowPasswordValidator`, `HibpCompromisedPasswordChecker`, `DependencyInjection` |
| OBS-012 | Cookie authentication مع SQL-backed ticket store (idle/absolute timeout) وData Protection بشهادة X.509 | Implemented | `ProductHostExtensions`, `SqlSessionTicketStore`, `DataProtectionSetup` |
| OBS-013 | Cart per store/customer مع ETag/`If-Match` و`RowVersion` | Implemented | `Cart`, `CartService`, customer endpoints |
| OBS-014 | Checkout مع Idempotency-Key، cart snapshot hash، processing lease، واسترداد الأعطال | Implemented | `CheckoutService`, `CheckoutRequest` |
| OBS-015 | حجز مخزون للطلب وتحريره/تثبيته حسب الحالة + تحرير الحجوزات المنتهية دورياً | Implemented | `InventoryItem`, `CheckoutService`, `OrderService`, `MaintenanceBackgroundService` |
| OBS-016 | Customer order history/details/cancel | Implemented | `CustomerOrderEndpoints`, `OrderService` |
| OBS-017 | Merchant order confirm/reject/fulfillment/COD collect مع تسجيل تدقيق التاجر (`Audit:`) | Implemented | `MerchantEndpoints`, `OrderService` |
| OBS-018 | Health live/ready/details؛ `/health/live` dependency-free، `/health/ready` coarse status، `/health/ready/details` PlatformAdmin + MFA بعد تعيين Platform Identity Scope؛ حدود IP محلية لفحوص readiness/details. يشمل تتبع `CorrelationIdMiddleware` (`X-Correlation-ID`) وOpenAPI في Development | Implemented in source; production proxy/WAF limits remain unverified | `ProductHostExtensions`, `RetailFlowIdentityScopeMiddleware`, `CorrelationIdMiddleware`, `EmailOutboxHealthCheck` |
| OBS-019 | Rate limiting (محلي + موزع بـ Redis fail-closed `503` في الإنتاج عبر Lua script ومفاتيح HMAC)، Security response headers، وCSRF (`X-CSRF: 1` + `Origin`) | Implemented | `ProductHostExtensions`, `RedisAccountRateLimiter`, `RetailFlowExceptionHandler` |
| OBS-020 | Email Outbox موثوق في SQL Server مع معالجة خلفية، احتفاظ (`Retention`)، وCooldown ذري في SQL | Implemented | `EmailOutboxProcessor`, `EmailOutboxRetentionProcessor`, `SqlEmailCooldownStore` |

## خارج النطاق المثبت (Post-MVP / Future)

> **تصحيح مصدر 2026-12-09:** يوجد React/TypeScript client فعلي تحت `web/` في الأرشيف. لا يعني ذلك أن إنتاج الأصول إلى `src/RetailFlow.Api/wwwroot` أو نشر الـ Product Host معها قد تم إثباته في هذا الأرشيف؛ تحقق من build/deploy pipeline قبل وصف الواجهة بأنها live.

لم يظهر في Product Host عند baseline الحالي: بوابة دفع إلكتروني، استرجاع/Refund، رسوم/ضرائب، كوبونات، شحن مع شركات خارجية، إدارة إرجاع، تعدد مستودعات، تقارير محاسبية، تكامل React SPA منشور ومثبت في بيئة Product Host (المصدر الأمامي موجود في `web/` لكن النشر الحي غير مثبت)، أو Passkeys/FIDO2.

وجود مفاهيم في Roadmap أو في `experiments/` لا يغير حالة هذه القائمة. يجب إضافة كل قدرة جديدة إلى هذا الجدول بعد ربطها بـ endpoint وخدمة واختبار.
