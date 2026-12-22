# نظرة عامة على المنتج

> **قرار المالك الاستراتيجي (`2026-12-22`):** **RetailFlow منصة تجارة إلكترونية متعددة القطاعات (Mini-Shopify)** تخدم **جميع أنواع التجارة** لتجار مستقلين ومعزولين (`StoreId` per tenant). **NexaCore** (متجر الإلكترونيات) هو **المستأجر التجاري الأول فقط**، وليس قيداً على هوية المنصة. أي ميزات أساسية جديدة (بما فيها نظام الألوان والمتغيرات `ADR-018`) **يجب أن تبقى عامة ومحايدة قطاعياً** (إلكترونيات، أزياء، أحذية، تجارة عامة). قالب الإلكترونيات الموصوف في [`ADR-011`](../02-architecture/adr/ADR-011-Electronics-Storefront-Template.md) هو **قالب ابتدائي فقط** وليس حصراً للقطاع.

## 1. ما هو RetailFlow حسب التنفيذ الحالي؟

RetailFlow هو Product Host لإدارة متاجر متعددة (multi-store / tenant-scoped commerce) من خلال ASP.NET Core Minimal APIs. يوفر الكود الأساسي وظائف إدارة المتجر والكتالوج والمخزون، تسجيل ودخول المستخدمين، سلة العميل، Checkout، إدارة دورة الطلب، وتجهيز الطلبات بنمط Delivery أو Pickup مع تحصيل نقدي عند الاستلام/التسليم (COD).

هذه الصياغة تصف الموجود في الكود عند baseline، ولا تعني اكتمال كل ما يحتاجه متجر تجاري قابل للإنتاج.

## 2. المستخدمون والأدوار

| الدور | الغرض الظاهر في النظام | Authorization Policy |
|---|---|---|
| Customer | يتصفح متجره، يسجل/يدخل، يدير السلة، ينشئ ويتابع ويلغي طلبه ضمن السياسة | `Customer` |
| MerchantOwner | يدير إعدادات المتجر والكتالوج والمخزون والطلبات | `MerchantOwner` |
| PlatformAdmin | ينشئ المتاجر ويوافق/يرفض/يعلق المتاجر وينشئ حساب مالك متجر | `PlatformAdmin` |

**CODE:** `src/RetailFlow.Domain/Identity/AppRole.cs`, `src/RetailFlow.Infrastructure/Identity/RetailFlowIdentityUser.cs`, `src/RetailFlow.Api/Hosting/ProductHostExtensions.cs`, `src/RetailFlow.Api/Auth/AuthEndpoints.cs`, `src/RetailFlow.Api/Merchant/MerchantEndpoints.cs`, `src/RetailFlow.Api/Platform/PlatformAdminEndpoints.cs`.

## 3. الحدود الحالية والقرارات المعتمدة

- **نطاق MVP التجاري (`ADR-007`):** الهدف بناء MVP تجاري قابل للإنتاج (ليس Demo)، مع قصر الدفع على `COD` في هذه المرحلة دون بناء بوابة دفع إلكتروني، مع الحفاظ على فصل محاور الدفع والطلب للتوسع مستقبلاً.
- **الواجهة الأمامية المنفذة (`ADR-007`, `ADR-FE-001`):** تطبيق `React 19 / TypeScript / Vite` منفذ فعلياً تحت `web/` (`297` ملفاً في `web/src/` منها `72` ملف اختبار، و`8` ملفات في `web/e2e/`) ويُبنى ويُقدَّم بنمط Same-Origin داخل `wwwroot` في Product Host عبر `scripts/publish-product.ps1` و`Dockerfile`.
- **البريد الإلكتروني (`ADR-008`, `ADR-009`, `ADR-010`, `ADR-011`):** تم تنفيذ `EmailOutbox` الموثوق في SQL (`EmailOutboxProcessor`, `EmailOutboxRetentionProcessor`, `EmailOutboxHealthCheck`) مع `SqlEmailCooldownStore` وكل من `SmtpEmailSender` و`BrevoEmailSender` + نقطة نهاية `POST /api/webhooks/email/brevo` وجدول `EmailSuppressions`؛ بينما يظل تزويد مفاتيح الإنتاج وإعدادات النطاق (`SPF/DKIM/DMARC`) معلقاً لوقت النشر.
- **الضوابط الأمنية المنفذة (`Stage 2 D-01..D-04`):** يشمل التنفيذ الحالي تأكيد البريد الإلزامي (`RequireConfirmedEmail = true`)، وMFA إلزامياً لـ `PlatformAdmin` و`MerchantOwner` خارج `Development`، والتسجيل غير الكاشف (`200 OK`)، وسياسة كلمات المرور (`15` محرفاً فأكثر + `NFC` + فحص HIBP k-anonymity)، وتحديد المعدل الموزع عبر Redis بنمط fail-closed في الإنتاج.
- **القدرات التجارية المتقدمة المنفذة في Product Host:** العلامات التجارية (`Brands`)، المتغيرات (`ProductVariants`)، سجل حركات المخزون وجلسات الجرد الدورية (`StockCountSessions`) مع أقفال كل بند، لوحة الطلبات وعروض الحفظ (`MerchantSavedOrderViews`)، مركز الإشعارات (`MerchantNotifications`)، التقارير التشغيلية، الدفتر المالي للـ COD وجلسات المطابقة النقدية (`CashReconciliationSessions`)، والمرتجعات والاسترداد النقدي (`CustomerReturns`)، وقائمة المنتجات المحفوظة للعميل (`CustomerSavedProducts`).
- لا يوجد دليل على تكامل بوابة دفع إلكتروني أو شحن مع شركات خارجية أو SMS أو تعدد مستودعات أو Passkeys/FIDO2.
- `IdentitySpike` و`SessionTransportSpike` مشاريع مستقلة للتجارب؛ لا تخلطها مع مسار Product Host.

### 3.1 فصل قرار المنتج عن حالة التنفيذ

اتجاه Multi-Vertical معتمد على مستوى المنتج، لكن نموذج قاعدة البيانات المستهدف في [ADR-018](../02-architecture/adr/ADR-018-Multi-Vertical-Commerce-Core-and-Catalog.md) و[Target Data Model](../05-data/Target-Data-Model-and-ERD.md) ما زال Proposed في هذا الفرع. في كود baseline الحالي:
- `StoreType` هو `Physical/OnlineOnly` وليس قطاع التجارة.
- إنشاء متجر جديد لا يزرع Electronics categories/brands تلقائياً. `ElectronicsCatalogDefaults.AddMissing` مساعد اختياري Additive-only يمكن استدعاؤه عند اختيار القالب؛ لا يغير تخصيصات التاجر الموجودة.
- لا توجد `PrimaryVertical` أو Store capability profiles.
- `Product.CategoryId` هو التصنيف الأساسي الإلزامي، وخصائص `ProductSpecification` نصية.
- خيارات المتغيرات الحالية موجودة، لكن قيمها النصية ليست بعد `ProductOptionValue` ذات هوية ثابتة.
- لا توجد Variant media أو Variant compare-at override مستقل.

لذلك يجب عدم تقديم محرك Attributes، أو Theme Engine متعدد القوالب، أو تصنيف ديناميكي متعدد القطاعات على أنه منفذ قبل اجتياز مراحل M0–M4 والاختبارات المحددة في مراجعة نموذج البيانات.
## 4. خصائص المنتج الملحوظة

1. Store identity والـ slug هما مدخل تحديد المتجر.
2. المتجر له نوع `Physical` أو `OnlineOnly` وحالة Lifecycle.
3. StoreSettings تحتوي العملة والمنطقة الزمنية وخيارات Delivery/Pickup وعناوين عامة وداخلية.
4. المنتجات مرتبطة بمتجر وفئة وسعر وعملة المتجر وحالة نشر وصور ومخزون.
5. العميل يضيف منتجات إلى Cart خاصة به داخل متجر معين.
6. Checkout يحاول منع تكرار العملية بواسطة `Idempotency-Key` وسجل `CheckoutRequests`.
7. الطلب ينسخ بيانات المنتج الأساسية وقت الإنشاء إلى `OrderItem`، ويحتفظ ببيانات حالة الطلب والتجهيز.
8. المخزون يستخدم `OnHand`, `Reserved`, `Available` وSQL `rowversion`.

## 5. ما الذي لا يثبته هذا الوصف؟

لا يثبت ملاءمة المنتج التجارية أو صحة الأسعار والضرائب أو القدرة على تحمل أحمال الإنتاج أو اكتمال إدارة الطلبات/التسويات أو امتثال الأمان. هذه قرارات واختبارات منفصلة موثقة في `10-open-items`.
