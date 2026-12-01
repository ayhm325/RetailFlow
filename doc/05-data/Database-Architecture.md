# معمارية قاعدة البيانات

## 1. التقنية والسياق

Product Host يستخدم EF Core SQL Server provider من package version `10.0.15` مع `RetailFlowDbContext`. جميع الجداول الأساسية موجودة في قاعدة بيانات واحدة يختارها `ConnectionStringResolver`، والاتصال runtime يعتمد على `RETAILFLOW_CONNECTION` أو `ConnectionStrings:RetailFlow`، مع fallback محلي في Development فقط.

## 2. الكيانات والجداول

```mermaid
erDiagram
  %% Physical Foreign Keys (29 enforced in SQL Server)
  Currencies ||--o{ StoreSettings : "FK_StoreSettings_Currencies_CurrencyCode"
  Currencies ||--o{ Orders : "FK_Orders_Currencies_CurrencyCode"
  Stores ||--o| StoreSettings : "FK_StoreSettings_Stores_StoreId"
  Stores ||--o{ Categories : "FK_Categories_Stores_StoreId"
  Stores ||--o{ Products : "FK_Products_Stores_StoreId"
  Stores ||--o{ DeliveryZones : "FK_DeliveryZones_Stores_StoreId"
  Stores ||--o{ Carts : "FK_Carts_Stores_StoreId"
  Stores ||--o{ CheckoutRequests : "FK_CheckoutRequests_Stores_StoreId"
  Stores ||--o{ Orders : "FK_Orders_Stores_StoreId"
  Categories ||--o{ Products : "FK_Products_Categories_StoreId_CategoryId"
  Products ||--o| InventoryItems : "FK_InventoryItems_Products_StoreId_ProductId"
  Products ||--o{ ProductImages : "FK_ProductImages_Products_StoreId_ProductId"
  Products ||--o{ CartItems : "FK_CartItems_Products_StoreId_ProductId"
  Products ||--o{ InventoryAdjustments : "FK_InventoryAdjustments_Products_StoreId_ProductId"
  Carts ||--o{ CartItems : "FK_CartItems_Carts_StoreId_CartId (Cascade)"
  Orders ||--o{ OrderItems : "FK_OrderItems_Orders_StoreId_OrderId"
  Orders ||--o{ OrderStatusHistories : "FK_OrderStatusHistories_Orders_StoreId_OrderId"
  Orders ||--o{ FulfillmentAttempts : "FK_FulfillmentAttempts_Orders_StoreId_OrderId"
  Orders ||--o{ InventoryAdjustments : "FK_InventoryAdjustments_Orders_StoreId_OrderId"
  OrderItems ||--o{ FulfillmentAttemptItems : "FK_FulfillmentAttemptItems_OrderItems"
  OrderItems ||--o{ InventoryAdjustments : "FK_InventoryAdjustments_OrderItems"
  FulfillmentAttempts ||--o{ FulfillmentAttemptItems : "FK_FulfillmentAttemptItems_FulfillmentAttempts"
  FulfillmentAttemptItems |o--o{ InventoryAdjustments : "FK_InventoryAdjustments_FulfillmentAttemptItems (nullable)"
  AspNetUsers ||--o{ AspNetUserRoles : "FK_AspNetUserRoles_AspNetUsers_UserId (Cascade)"
  AspNetRoles ||--o{ AspNetUserRoles : "FK_AspNetUserRoles_AspNetRoles_RoleId (Cascade)"
  AspNetUsers ||--o{ AspNetUserClaims : "FK_AspNetUserClaims_AspNetUsers_UserId (Cascade)"
  AspNetUsers ||--o{ AspNetUserLogins : "FK_AspNetUserLogins_AspNetUsers_UserId (Cascade)"
  AspNetUsers ||--o{ AspNetUserTokens : "FK_AspNetUserTokens_AspNetUsers_UserId (Cascade)"
  AspNetRoles ||--o{ AspNetRoleClaims : "FK_AspNetRoleClaims_AspNetRoles_RoleId (Cascade)"

  %% Selected Logical & Historical References (no physical FK; not exhaustive — see Relationship-Integrity-Audit.md)
  Stores |o..o{ AspNetUsers : "logical StoreId (nullable: PlatformAdmin)"
  Stores |o..o{ SessionTickets : "logical StoreId (nullable: PlatformAdmin)"
  AspNetUsers ||..o{ SessionTickets : "logical UserId"
  AspNetUsers ||..o{ Carts : "logical CustomerId"
  AspNetUsers ||..o{ CheckoutRequests : "logical CustomerId"
  Orders |o..o{ CheckoutRequests : "logical (StoreId, OrderId) (nullable)"
  AspNetUsers ||..o{ Orders : "historical CustomerId"
  DeliveryZones |o..o{ Orders : "historical DeliveryZoneId (nullable)"

  %% Standalone Infrastructure Tables (no FKs)
  DataProtectionKeys {
    int Id PK
    nvarchar FriendlyName
    nvarchar Xml
  }
  EmailCooldownReservations {
    tinyint Scope PK
    tinyint Purpose PK
    binary KeyHash PK
    datetimeoffset NextAllowedAtUtc
  }
  EmailOutboxMessages {
    uniqueidentifier Id PK
    uniqueidentifier UserId
    uniqueidentifier StoreId
    tinyint Purpose
    binary SecurityStampHash
    tinyint Status
    datetimeoffset CreatedAtUtc
    datetimeoffset NextAttemptAtUtc
    int AttemptCount
    uniqueidentifier ClaimToken
    datetimeoffset LeaseExpiresAtUtc
    datetimeoffset CompletedAtUtc
    datetimeoffset DeadLetteredAtUtc
    datetimeoffset TerminalAtUtc
    nvarchar LastFailureCode
  }
```

> **ملاحظة التدقيق (Phase 7.0 / 7.0.1 / WP-04):** الخطوط المتصلة (`||--o{`, `||--o|`, `|o--o{`) تمثل **Physical Foreign Keys** الفعلية في SQL Server (`29` قيداً بعد إضافة `FK_CartItems_Products_StoreId_ProductId` في `WP-04`)، بينما الخطوط المتقطعة (`||..o{`, `|o..o{`) تمثل **Selected Logical & Historical References** بدون FK في قاعدة البيانات (وليست قائمة شاملة لكل المراجع التاريخية مثل `ActorUserId` و`ResolvedByUserId` و`OrderItem.ProductId`). جدول `DataProtectionKeys` مستقل تماماً ولا يحتوي على أي self-referencing FK. راجع [Relationship-Integrity-Audit.md](./Relationship-Integrity-Audit.md) للتصنيف الكامل لكل علاقة.

## 3. Tenant isolation في البيانات

تستخدم عدة كيانات Alternate Key مركباً مثل `(StoreId, Id)`، وتستخدم العلاقات من النوع `(StoreId, ProductId)` أو `(StoreId, OrderId)` لضمان أن child record لا يرتبط بكيان من متجر آخر. كما توجد unique indexes مثل:

- `UX_Stores_Slug`
- `UX_StoreSettings_StoreId`
- `UX_Categories_StoreId_Slug`
- `UX_Products_StoreId_Sku` (filtered على SKU غير null)
- `UX_InventoryItems_StoreId_ProductId`
- `UX_DeliveryZones_StoreId_NormalizedName`
- `UX_Carts_StoreId_CustomerId`
- `UX_CartItems_StoreId_CartId_ProductId`
- `UX_CheckoutRequests_StoreId_CustomerId_IdempotencyKey`
- `UX_Orders_StoreId_OrderNumber`

## 4. أنواع الضبط في SQL

- Check constraints لحالة Store/Order/Product وبعض القيم غير السالبة والكميات.
- `decimal(19,4)` للأسعار والإجماليات ورسوم التوصيل.
- `datetimeoffset(3)` أو precision 3 للتواريخ الزمنية في أغلب الجداول.
- SQL Server `rowversion` على `InventoryItem`, `Order`, `Cart`, `CartItem`, و`FulfillmentAttemptItem` (Shadow Property في EF configurations).
- `Restrict` delete behavior في علاقات أساسية لتجنب الحذف المتسلسل غير المقصود.

## 5. Concurrency

`InventoryItem.RowVersion` و`Order.RowVersion` معرفان كـ rowversion tokens. EF Core يستخدم optimistic concurrency؛ عند تحديث متزامن قد يظهر `DbUpdateConcurrencyException`. على التطبيق تحديد سياسة إعادة محاولة/إرجاع Conflict واضحة. مجرد إعداد RowVersion لا يثبت أن كل مسار يلتقط التعارض ويعالجه بشكل صحيح.

## 6. Transaction boundaries

EF Core يلف التغييرات داخل SaveChanges واحدة بtransaction عند استخدام provider علائقي. لكن العمليات التي تنفذ عدة SaveChanges أو عدة contexts ليست تلقائياً معاملة واحدة.

في `CheckoutService`:
- claim الأول (`CheckoutRequest`) يُحفظ في `SaveChangesAsync` أولى مع `ClaimToken` و`LeaseExpiresAtUtc` (`60s`).
- ثم تُفتح معاملة `ReadCommitted` صريحة تُقرأ فيها البيانات وتُنفذ تغييرات المخزون والطلب والسلة واكتمال claim (مع التحقق من `ClaimToken` و`LeaseExpiresAtUtc`)، وتُحفظ وتُعتمد (`CommitAsync`) معاً.

العملية الثانية تُحفظ وتُعتمد ذرياً داخل `BeginTransactionAsync(IsolationLevel.ReadCommitted)`، لكن سجل claim الأول خارجها. لا تكتب في وصف النظام أن كامل checkout (من claim إلى order) transaction واحدة.

## 7. النسخ الاحتياطي والاستعادة

لا يوجد في شجرة الكود أو CI runbook مثبت للنسخ الاحتياطي/الاستعادة أو RPO/RTO. هذه مسؤولية تشغيلية مفتوحة، وليست وظيفة يثبتها EF migrations.
