# معمارية قاعدة البيانات (Database Architecture)

> [!NOTE]
> **الحالة الموثقة:** Current / Implemented — مستخرج من `RetailFlowDbContext.cs` (`41` خاصية `DbSet<T>`)، و`29` ملف Fluent API في `Configurations/`، و`49` Migration  
> **التاريخ:** `2026-12-22` | **الفرع:** `main` | **Commit:** `ce338fb0049fae4b23415cc2e7b98248319735b8`

> **حدود المخطط الحالي:** هذا الملف يصف SQL Server schema المنفذ. لا توجد بعد جداول Vertical/Capability أو Attribute Template/Typed Attributes أو Variant Media؛ تصميمها المقترح منفصل في [Target Data Model](./Target-Data-Model-and-ERD.md). 

## 1. التقنية والسياق

يستخدم Product Host موفر EF Core SQL Server (`10.0.16`) مع `RetailFlowDbContext` الذي يضم **`41` `DbSet`** بالإضافة إلى جداول ASP.NET Core Identity القياسية (`AspNetUsers`, `AspNetRoles`, `AspNetUserRoles`, `AspNetUserClaims`, `AspNetUserLogins`, `AspNetUserTokens`, `AspNetRoleClaims`).  
تتواجد جميع الجداول في قاعدة بيانات واحدة يختارها `ConnectionStringResolver` عبر `RETAILFLOW_CONNECTION` أو `ConnectionStrings:RetailFlow` (مع fallback محلي في Development فقط، ومنع `TrustServerCertificate=True` مع `Mandatory` encryption خارج Development).
تم توسيع النطاق في الترحيلات `28..49` ليشمل: `MerchantSavedOrderViews`, `MerchantNotifications`, `MerchantNotificationOutboxMessages`, `CodCollectionLedgerEntries` (append-only), `CashReconciliationSessions`, `CustomerReturns`, `CustomerReturnItems`, `StockCountSessions`, `StockCountLines`, `CustomerSavedProducts`, `ProductVariants`, `ProductOptions`, `ProductVariantOptionValues`, `ProductSkuRegistryEntries`, `CartAddOperations`, `EmailSuppressions` (انظر [`EF-Migrations.md`](./EF-Migrations.md)). أضيفت بعد `44`: `CustomerReturnItem.RestockedVariantId`, قيود وIdempotency المرتجعات، durable checkout idempotency على Orders، Binary collation لمفاتيح Checkout، و`CartAddOperation.CreatedAtUtc`.

---

## 2. مخطط العلاقات والكيانات (`erDiagram`)

```mermaid
erDiagram
  %% Physical Foreign Keys (35 enforced in SQL Server)
  Currencies ||--o{ StoreSettings : "FK_StoreSettings_Currencies_CurrencyCode"
  Currencies ||--o{ Orders : "FK_Orders_Currencies_CurrencyCode"
  Stores ||--o| StoreSettings : "FK_StoreSettings_Stores_StoreId"
  Stores ||--o{ Categories : "FK_Categories_Stores_StoreId"
  Stores ||--o{ Products : "FK_Products_Stores_StoreId"
  Stores ||--o{ DeliveryZones : "FK_DeliveryZones_Stores_StoreId"
  Stores ||--o{ Carts : "FK_Carts_Stores_StoreId"
  Stores ||--o{ CheckoutRequests : "FK_CheckoutRequests_Stores_StoreId"
  Stores ||--o{ Orders : "FK_Orders_Stores_StoreId"
  Stores |o--o{ AspNetUsers : "FK_AspNetUsers_Stores_StoreId (nullable)"
  Stores |o--o{ SessionTickets : "FK_SessionTickets_Stores_StoreId (nullable)"
  Categories ||--o{ Products : "FK_Products_Categories_StoreId_CategoryId"
  Products ||--o| InventoryItems : "FK_InventoryItems_Products_StoreId_ProductId"
  Products ||--o{ ProductImages : "FK_ProductImages_Products_StoreId_ProductId"
  Products ||--o{ CartItems : "FK_CartItems_Products_StoreId_ProductId"
  Products ||--o{ OrderItems : "FK_OrderItems_Products_StoreId_ProductId"
  Products ||--o{ InventoryAdjustments : "FK_InventoryAdjustments_Products_StoreId_ProductId"
  DeliveryZones |o--o{ Orders : "FK_Orders_DeliveryZones_StoreId_DeliveryZoneId (nullable)"
  Carts ||--o{ CartItems : "FK_CartItems_Carts_StoreId_CartId (Cascade)"
  Orders ||--o{ OrderItems : "FK_OrderItems_Orders_StoreId_OrderId"
  Orders ||--o{ OrderStatusHistories : "FK_OrderStatusHistories_Orders_StoreId_OrderId"
  Orders ||--o{ FulfillmentAttempts : "FK_FulfillmentAttempts_Orders_StoreId_OrderId"
  Orders ||--o{ InventoryAdjustments : "FK_InventoryAdjustments_Orders_StoreId_OrderId"
  Orders |o--o{ CheckoutRequests : "FK_CheckoutRequests_Orders_StoreId_OrderId (nullable)"
  OrderItems ||--o{ FulfillmentAttemptItems : "FK_FulfillmentAttemptItems_OrderItems"
  OrderItems ||--o{ InventoryAdjustments : "FK_InventoryAdjustments_OrderItems"
  FulfillmentAttempts ||--o{ FulfillmentAttemptItems : "FK_FulfillmentAttemptItems_FulfillmentAttempts"
  FulfillmentAttemptItems |o--o{ InventoryAdjustments : "FK_InventoryAdjustments_FulfillmentAttemptItems (nullable)"
  AspNetUsers ||--o{ SessionTickets : "FK_SessionTickets_AspNetUsers_UserId (Cascade)"
  AspNetUsers ||--o{ AspNetUserRoles : "FK_AspNetUserRoles_AspNetUsers_UserId (Cascade)"
  AspNetRoles ||--o{ AspNetUserRoles : "FK_AspNetUserRoles_AspNetRoles_RoleId (Cascade)"
  AspNetUsers ||--o{ AspNetUserClaims : "FK_AspNetUserClaims_AspNetUsers_UserId (Cascade)"
  AspNetUsers ||--o{ AspNetUserLogins : "FK_AspNetUserLogins_AspNetUsers_UserId (Cascade)"
  AspNetUsers ||--o{ AspNetUserTokens : "FK_AspNetUserTokens_AspNetUsers_UserId (Cascade)"
  AspNetRoles ||--o{ AspNetRoleClaims : "FK_AspNetRoleClaims_AspNetRoles_RoleId (Cascade)"

  %% Historical / Audit User References (intentionally no physical FK)
  AspNetUsers ||..o{ Carts : "CustomerId"
  AspNetUsers ||..o{ CheckoutRequests : "CustomerId"
  AspNetUsers ||..o{ Orders : "historical CustomerId"
  AspNetUsers |o..o{ OrderStatusHistories : "audit ActorUserId"
  AspNetUsers |o..o{ FulfillmentAttempts : "audit ResolvedByUserId"
  AspNetUsers |o..o{ FulfillmentAttemptItems : "audit ResolvedByUserId"
  AspNetUsers ||..o{ InventoryAdjustments : "audit ActorUserId"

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

> **ملاحظة التوافق (2026-12-04):** الخطوط المتصلة تمثل **35 Physical Foreign Key** مفروضة فعلياً في SQL Server (بعد إضافات `WP-04`, `WP-03`, `WP-05M`, و`AddBackendIntegrityAndIndexes`). الخطوط المتقطعة تمثل مراجع تدقيقية/تاريخية بدون FK مادي (مثل `CustomerId` و`ActorUserId`). الجداول الثلاثة المستقلة (`DataProtectionKeys`, `EmailCooldownReservations`, `EmailOutboxMessages`) لا ترتبط بمفاتيح أجنبية.

---

## 3. عزل المستأجرين (Tenant Isolation) والفهارس

تستخدم الكيانات المملوكة للمتاجر Alternate Keys مركبة مثل `(StoreId, Id)` و`(StoreId, OrderId, Id)`، وترتبط العلاقات الفرعية بمفاتيح أجنبية مركبة من قبيل `(StoreId, ProductId)` و`(StoreId, OrderId)` و`(StoreId, DeliveryZoneId)` لمنع أي ربط عابر للمستأجرين على مستوى SQL Server.

### الفهارس الفريدة الرئيسية (Unique & Filtered Unique Indexes)
- `UX_Stores_Slug` على `Stores(Slug)`
- `UX_StoreSettings_StoreId` على `StoreSettings(StoreId)`
- `UX_Categories_StoreId_Slug` على `Categories(StoreId, Slug)`
- `UX_Products_StoreId_Sku` (Filtered: `[Sku] IS NOT NULL`)
- `UX_InventoryItems_StoreId_ProductId` على `InventoryItems(StoreId, ProductId)`
- `UX_DeliveryZones_StoreId_NormalizedName` على `DeliveryZones(StoreId, NormalizedName)`
- `UX_Carts_StoreId_CustomerId` على `Carts(StoreId, CustomerId)`
- `UX_CartItems_StoreId_CartId_ProductId` على `CartItems(StoreId, CartId, ProductId)`
- `UX_CheckoutRequests_StoreId_CustomerId_IdempotencyKey` على `CheckoutRequests(StoreId, CustomerId, IdempotencyKey)`
- `UX_Orders_StoreId_OrderNumber` على `Orders(StoreId, OrderNumber)`
- `UX_FulfillmentAttempts_StoreId_OrderId_Active` (Filtered: `[IsActive] = 1`)
- `UX_FulfillmentAttempts_StoreId_OrderId_AttemptNumber` (Filtered: `[AttemptNumber] IS NOT NULL`)
- `UX_FulfillmentAttempts_StoreId_OrderId_RetryIdempotencyKey` (Filtered: `[RetryIdempotencyKey] IS NOT NULL`)
- `UX_FulfillmentAttemptItems_Attempt_OrderItem` على `FulfillmentAttemptItems(FulfillmentAttemptId, OrderItemId)`
- `UX_InventoryAdjustments_OrderItem_WriteOff` (Filtered: `[OperationType] IN (1, 2)`)

### فهارس الأداء والعمليات الدورية المضافة حديثاً (`AddBackendIntegrityAndIndexes`)
- `IX_Orders_Pending_ReservationExpiresAtUtc_Id` (Filtered: `[OrderStatus] = 1`) — لتسريع كنس الطلبات المنتهية عبر `MaintenanceBackgroundService`.
- `IX_Orders_StoreId_CreatedAtUtc_Id` (`StoreId` ASC, `CreatedAtUtc` DESC, `Id` ASC) — لترقيم صفحات طلبات المتجر.
- `IX_Orders_StoreId_DeliveryZoneId` و`IX_OrderItems_StoreId_ProductId` — لدعم الفهارس المركبة للمفاتيح الأجنبية الجديدة.
- `IX_CheckoutRequests_ExpiresAtUtc_Id` — لتنظيف سجلات Idempotency المنتهية.

---

## 4. التزامن التفاؤلي (Concurrency) وضبط SQL

- **أعمدة `RowVersion` (`rowversion`) على 11 جدولاً:** `Stores`, `StoreSettings`, `Categories`, `Products`, `DeliveryZones`, `InventoryItems`, `Carts`, `CartItems`, `Orders`, `FulfillmentAttemptItems` (Shadow Property), `SessionTickets` (Shadow Property).
- **الأنواع الرقمية والزمنية:** `decimal(19,4)` للمبالغ المالية، و`datetimeoffset(3)` للتواريخ الزمنية.
- **Check Constraints:** مفروضة على حالات `Stores`, `Products`, `Orders`, `OrderItems`, `OrderStatusHistories` (`FromOrderStatus`, `ToOrderStatus`, `FromFulfillmentStatus`, `ToFulfillmentStatus`), `FulfillmentAttempts`, `InventoryItems`, `InventoryAdjustments`, `EmailCooldownReservations`, و`EmailOutboxMessages`.
- **Delete Behavior:** `Restrict` / `NoAction` في جميع علاقات الأعمال لمنع الحذف المتسلسل غير المقصود (مع `Cascade` فقط في `Carts -> CartItems` وفي روابط Identity/SessionTickets للمستخدم).

---

## 5. حدود المعاملات (Transaction Boundaries)

- في `CheckoutService`: يُحفظ سجل `CheckoutRequest` الأول (`InProgress` مع `ClaimToken` و`LeaseExpiresAtUtc = 60s`) في `SaveChangesAsync` أولى، ثم تُفتح معاملة `ReadCommitted` صريحة لتحديث `InventoryItems` وإنشاء `Order` وإفراغ `CartItems` وإكمال `CheckoutRequest` مع التحقق من `ClaimToken` و`LeaseExpiresAtUtc` في عملية واحدة ذرية.
