# نظرة المعمارية

## 1. النمط العام

التطبيق الأساسي يتبع Layered Architecture ضمن توزيع مشاريع .NET، مع ASP.NET Core Minimal API كـ HTTP Host، وDomain Model يحتوي قواعد وسلوكاً، وApplication يحتوي العقود والواجهات، وInfrastructure ينفذ الخدمات ويصل إلى SQL Server باستخدام EF Core.

هذا ليس Microservices architecture: الحل الأساسي يشغّل Product Host واحداً ويتشارك `RetailFlowDbContext` وقاعدة SQL Server واحدة. الأنسب وصفه كتطبيق Modular/Layered Host بحدود Modules حسب المجالات، وليس إعلان Modular Monolith مكتمل دون اتفاق على حدود الوحدات والاستقلالية.

## 2. اتجاه الاعتماد

```text
RetailFlow.Api  ───────────────► RetailFlow.Application
      │                                │
      └────────► RetailFlow.Infrastructure
                                       │
RetailFlow.Infrastructure ────────────► Application contracts
RetailFlow.Infrastructure ────────────► RetailFlow.Domain
RetailFlow.Application ───────────────► RetailFlow.Domain
```

- `Domain` لا يعتمد على بقية مشاريع المنتج.
- `Application` يعتمد على `Domain` ويعرّف interfaces/contracts.
- `Infrastructure` يعتمد على `Application` و`Domain` ويحتوي EF Core/services/DI.
- `Api` يعتمد على `Application` و`Infrastructure` لربط الطلبات بالخدمات والـ middleware.

**CODE:** ملفات `*.csproj` الأربعة و`RetailFlow.slnx`.

## 3. المكونات

| المشروع | المسؤولية | أمثلة |
|---|---|---|
| API | Routes, middleware, authentication integration, hosting | `Program.cs`, `ProductHostExtensions`, endpoint groups |
| Application | Commands/DTOs/service interfaces | `OrderContracts`, `CatalogContracts`, `IAuthService` |
| Domain | Entities, enums, invariants, lifecycle methods | `Store`, `Product`, `InventoryItem`, `Order` |
| Infrastructure | Persistence, implementations, DI | `RetailFlowDbContext`, services, configurations, migrations |

## 4. تنظيم المجال داخل التنفيذ

- **Stores:** `Store` lifecycle, `StoreSettings`, `DeliveryZone`, `StoreResolutionEndpointFilter`, tenancy context.
- **Catalog & Merchandising:** `Category`, `Brand`, `Product`, `ProductOption`, `ProductVariant`, `ProductVariantOptionValue`, `ProductSpecification`, `ProductImage`, `ProductSkuRegistryEntry`, `CustomerSavedProduct`, public/merchant catalog services.
- **Inventory & Stock Counts:** `InventoryItem` (reservations & `RowVersion`), `InventoryAdjustment`, `StockCountSession`, `StockCountLine` (per-item locks & observations).
- **Identity, Auth & Email:** ASP.NET Core Identity (`RetailFlowIdentityUser`, `RetailFlowIdentityRole`, `ScopedUserStore`, `ScopedRoleStore`), `SessionTicket`, `MfaChallenge`, `MerchantInvitation`, `EmailCooldownReservation`, `EmailOutboxMessage`, `EmailSuppression`.
- **Orders, Returns & Finance:** `Cart`, `CartItem`, `CartAddOperation`, `CheckoutRequest`, `Order`, `OrderItem`, `OrderStatusHistory`, `FulfillmentAttempt`, `FulfillmentAttemptItem`, `MerchantSavedOrderView`, `CustomerReturn`, `CustomerReturnItem`, `CodCollectionLedgerEntry` (append-only), `CashReconciliationSession`.
- **Notifications & Reports:** `MerchantNotificationOutboxMessage`, `MerchantNotification`, `MerchantOverviewService`, `MerchantReportsService`.
- **Currencies:** `Currency` code and money precision rules.

## 5. دورة الطلب

`Program.cs` يسجل Product Host infrastructure (`AddProductHostInfrastructure`) ثم Infrastructure services (`AddRetailFlowInfrastructure`)، يبني التطبيق، يطبق `UseProductHostPipeline`، ثم يربط مجموعات `MapAuthEndpoints`, `MapEmailWebhookEndpoints`, `MapPublicCatalogEndpoints`, `MapMerchantEndpoints`, `MapCustomerOrderEndpoints`, `MapCustomerSavedProductsEndpoints`, `MapPlatformAdminEndpoints`, و`MapProductHostEndpoints` (`/health/*` وSPA fallback).

## 6. قاعدة البيانات

`RetailFlowDbContext` يضم **`41` خاصية `DbSet<T>`** (بما فيها `DataProtectionKeys` وجداول Identity) ويحمّل **`29` ملف إعداد Fluent API** تلقائياً من assembly عبر **`49`** ترحيل EF Core (`Persistence/Migrations/`).

## 7. ما لا يدخل في Product Host

مشروعا `IdentitySpike` و`SessionTransportSpike` لهما solutions وDbContexts/مشاريع مستقلة. CI يبنيهما ويختبرهما منفصلين. لا تعتمد على أي class في هذين المسارين باعتباره مستخدماً في Product Host ما لم يثبت ذلك من `Program.cs` وDI في المنتج.

## 8. حدود المعمارية الحالية والهدف المستقبلي

- **الواجهة الأمامية (`web/`):** تطبيق React `19.3.1` / TypeScript / Vite SPA تحت `web/` (`297` ملفاً في `web/src/`، منها `72` ملف اختبار) يُبنى ويُنسخ إلى `wwwroot` في Product Host عبر `scripts/publish-product.ps1` و`Dockerfile` بنمط Same-Origin (`ADR-007`, `ADR-FE-001`)، مع SPA fallback في `ProductHostExtensions`.
- **العوامل الخلفية (`6` Hosted Services):** يسجّل `ProductHostExtensions` كلاً من `MaintenanceBackgroundService`، `EmailOutboxBackgroundService`، `EmailOutboxRetentionBackgroundService`، `MerchantNotificationOutboxBackgroundService`، `PlatformBootstrapHostedService`، و`DataProtectionDiagnosticsHostedService` (عبر `DataProtectionSetup`).
- **تحديد المعدل الموزع (`Redis`):** يدعم `DependencyInjection.cs` و`RedisAccountRateLimiter` و`RedisHttpPartitionRateLimiter` تحديد المعدل الموزع للحسابات ومسارات HTTP عبر `StackExchange.Redis` (`3.5.0`) وسكربت Lua ذري بمفاتيح HMAC-SHA256، مع سياسة fail-closed (`503 Service Unavailable`) عند تعذر الاتصال بـ Redis خارج `Development`.
- **التكاملات الخارجية والمرصادية:** تكامل البريد عبر `SmtpEmailSender` أو `BrevoEmailSender` (`POST /api/webhooks/email/brevo`)، وفحص كلمات المرور عبر HIBP k-Anonymity، وتصدير OTLP (traces/metrics/security audit logs) عبر `ObservabilitySetup.cs`.
- **البنية الحاوية (`Dockerfile` و`deploy/`):** تتوفر قوالب `Dockerfile` و`deploy/docker-compose.prod.yml` و`deploy/otel-collector-config.yaml` و`deploy/.env.example` في المستودع؛ لكنها قوالب غير مُزودة على بيئة إنتاج حية بعد.
- **حدود المعاملات:** في `CheckoutService` يُحفظ الـ claim (`CheckoutRequest`) أولاً في `SaveChangesAsync` مستقل (مع Lease 60s)، ثم تنفذ بقية العملية (Order + Inventory + Cart + Claim completion) داخل معاملة `ReadCommitted` صريحة.
- لا يظهر message broker خارجي أو بوابة دفع إلكتروني أو object storage خارجي للصور.

## 9. اتجاه Multi-Vertical — تصميم مقترح وليس مكوناً حالياً

قرار المنتج هو منصة متعددة القطاعات، لكن التنفيذ الحالي لا يملك Vertical/Profile/Capability tables أو Typed Attribute Engine. يبقى `StoreType` خاصاً بنمط المتجر الفيزيائي/الرقمي، و`Product.CategoryId` فئة أساسية واحدة، و`ProductSpecification` نصياً، ومرشحات الكتالوج الحالية تشمل CPU/GPU/RAM/SSD بشكل صريح.

التوسع المقترح يحافظ على Product Host الحالي ويضيف حدوداً واضحة:
- Platform configuration: `CommerceVertical`, `CapabilityDefinition`, taxonomy وattribute templates.
- Store-scoped catalog metadata: `StoreAttributeDefinition`, allowed values, category rules, product/variant typed values.
- Sellable variant configuration: stable ProductOptionValue references, per-variant pricing/media.
- Vertical-specific operational capabilities تبقى داخل وحدات ذات عقود مستقلة.

هذه ليست جداول أو Modules منفذة بعد. المرجع التصميمي هو [Commerce Reference Architecture Study](./Commerce-Reference-Architecture-Study.md) و[Target Data Model and ERD](../05-data/Target-Data-Model-and-ERD.md)، والقرارات والمخاطر في [Commerce Data Model Review](../05-data/Commerce-Data-Model-Review-and-Decision-Register.md).

هذه ملاحظات وصفية وليست توصية بأن النظام يجب أن يتبنى الخدمات الموزعة.
