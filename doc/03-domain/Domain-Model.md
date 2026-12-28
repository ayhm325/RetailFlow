# نموذج المجال (Domain Model)

> [!NOTE]
> **الحالة الموثقة:** Current / Implemented — مستخرج من الكود الفعلي في `src/RetailFlow.Domain/**`  
> **التاريخ:** `2026-12-22` | **الفرع:** `main` | **Commit:** `ce338fb0049fae4b23415cc2e7b98248319735b8`

---

> **حدود النموذج:** هذا وصف للـ Domain Model المنفذ في Product Host على baseline أعلاه. لا يحتوي بعد `CommerceVertical` أو `StoreVerticalProfile` أو `StoreAttributeDefinition` أو `ProductOptionValue` أو Variant Media. هذه عناصر Proposed في [ADR-018](../02-architecture/adr/ADR-018-Multi-Vertical-Commerce-Core-and-Catalog.md) و[Target ERD](../05-data/Target-Data-Model-and-ERD.md)، وليست كيانات حالية.

> **Target specification pointer (`2026-12-28`):** This document describes the **currently implemented** Product Host domain model only (selective core inventory, not exhaustive). Revalidated against `main` @ `dcedfe40c5f0656a5e61fe27f29702c6c612fb42` (and unchanged in `src/RetailFlow.Domain/` at `e33f3a7ac3bc2100b136216d0733454b8426e1d3`): **no Catalog, Product, Variant, Inventory, Cart, or Order domain entities changed** since `ce338fb`; the 4 changed files are `Stores/Store.cs`, `Stores/StoreSuspensionKind.cs`, `Stores/PlatformAuditLog.cs`, and `Identity/AppUser.cs` (added scoped platform RBAC role constants in `IdentityRoleNames`: `PlatformSuperAdmin`, `PlatformOperations`, `PlatformSupport`, `PlatformSecurity`). For the **accepted Model C target (`ADR-018` + `ADR-019`)** and Phase 1.4 **proposed** Commerce Domain Specification v1 extensions (`CatalogProductType`, hybrid typed relational attributes, `FacetConfiguration`, UoM/quantity precision, Default Catalog amendment option, and `F-02`/`F-03`/`F-04`), see the canonical [ADR-018-Target-Domain-Model.md](../00-governance/ADR-018-Target-Domain-Model.md) (Section 5). No Model C entities are implemented in `src/`.

## 1. مخطط الكيانات وحدود الـ Aggregates

```mermaid
flowchart TB
  subgraph Global["نطاق عام (Global / Non-Tenant)"]
    Currency["Currency\n(Code, NumericCode, MinorUnit, IsActive)"]
    AppRole["AppRole\n(Customer, MerchantOwner, PlatformAdmin)"]
  end

  subgraph StoreAggregate["Store Aggregate"]
    Store["Store (Root)\nId, Slug, StoreType, Status, RowVersion"]
    StoreSettings["StoreSettings\nStoreId, CurrencyCode, DeliveryEnabled, PickupEnabled, RowVersion"]
    Store -->|1:1| StoreSettings
  end

  StoreSettings -.->|CurrencyCode| Currency

  subgraph CatalogAndInventory["Catalog & Inventory (Store-Scoped)"]
    Category["Category\nId, StoreId, Slug, IsActive, SortOrder, RowVersion"]
    Product["Product (Root)\nId, StoreId, CategoryId, Price, Status, RowVersion"]
    ProductImage["ProductImage\nId, StoreId, ProductId, ImageUrl, SortOrder"]
    InventoryItem["InventoryItem (Root)\nId, StoreId, ProductId, OnHand, Reserved, Available, RowVersion"]
    InventoryAdjustment["InventoryAdjustment (Audit)\nId, StoreId, ProductId, OrderId, OrderItemId, OperationType"]

    Product -->|StoreId, CategoryId| Category
    Product -->|1:N| ProductImage
    Product -->|1:1| InventoryItem
  end

  subgraph FulfillmentConfig["Fulfillment Config (Store-Scoped)"]
    DeliveryZone["DeliveryZone\nId, StoreId, NormalizedName, FlatFee, IsEnabled, RowVersion"]
  end

  subgraph IdentitySession["Identity & Session"]
    SessionTicket["SessionTicket\nKey, UserId, StoreId?, ExpiresAtUtc, AbsoluteExpiresAtUtc"]
  end

  subgraph CartAndCheckout["Cart & Checkout (Store + Customer Scoped)"]
    Cart["Cart (Root)\nId, StoreId, CustomerId, RowVersion"]
    CartItem["CartItem\nId, StoreId, CartId, ProductId, Quantity, RowVersion"]
    CheckoutRequest["CheckoutRequest\nId, StoreId, CustomerId, IdempotencyKey, Status, ClaimToken, LeaseExpiresAtUtc, OrderId?"]

    Cart -->|1:N| CartItem
    CartItem -.->|StoreId, ProductId| Product
  end

  subgraph OrderAggregate["Order Aggregate (Store + Customer Scoped)"]
    Order["Order (Root)\nId, StoreId, CustomerId, OrderNumber, OrderStatus, FulfillmentStatus, PaymentStatus, Version, RowVersion"]
    OrderItem["OrderItem\nId, StoreId, OrderId, ProductId, UnitPrice, Quantity, LineTotal, ReservationStatus"]
    OrderStatusHistory["OrderStatusHistory\nId, StoreId, OrderId, From/To Status, ActorRole, OccurredAtUtc"]
    FulfillmentAttempt["FulfillmentAttempt\nId, StoreId, OrderId, AttemptNumber, Status, IsActive, FailureReasonCode?, FailureCategory?"]
    FulfillmentAttemptItem["FulfillmentAttemptItem\nId, StoreId, OrderId, FulfillmentAttemptId, OrderItemId, ReturnDisposition"]

    Order -->|1:N| OrderItem
    Order -->|1:N| OrderStatusHistory
    Order -->|1:N| FulfillmentAttempt
    FulfillmentAttempt -->|1:N| FulfillmentAttemptItem
  end

  CheckoutRequest -.->|StoreId, OrderId?| Order
  InventoryAdjustment -.->|OrderId / OrderItemId / FulfillmentAttemptItemId?| Order
```

---

## 2. الكيانات الأساسية في `src/RetailFlow.Domain/`

### 2.1 العملات (`Currencies/`)

| الكيان / الأداة | أهم الحقول | السلوك والقيود (Invariants) |
|---|---|---|
| `Currency` | `Code`, `NumericCode`, `MinorUnit`, `IsActive` | كيان عام غير مملوك لمتجر. `Code` من 3 أحرف ASCII كبيرة، `NumericCode` من 3 أرقام، و`MinorUnit` بين `0` و`4` (`MaxSupportedMinorUnit`). |
| `MoneyPrecision` | `EnsureValidAmount`, `HasValidPrecision` | يتحقق من عدم سلبية المبلغ ومطابقته لعدد الخانات العشرية (`MinorUnit`) دون تقريب ضمني. |

### 2.2 المتاجر (`Stores/`)

| الكيان / Enum | أهم الحقول / القيم | السلوك والقيود (Invariants) |
|---|---|---|
| `Store` | `Id`, `Name`, `Slug`, `StoreType`, `Status`, `SuspensionKind`, `StatusReason?`, `StatusChangedAtUtc?`, `LogoUrl?`, `PrimaryColor?`, `ContactEmail?`, `ContactPhone?`, `CreatedAtUtc`, `RowVersion`, `Settings?`, `IsPubliclyAccessible` | `Create`, `NormalizeSlug` (lower-case), `UpdateBranding`, `ChangeStoreType`, `Approve` (from `PendingApproval`), `Reactivate` (from `Suspended`), `Reject` (from `PendingApproval`, validated reason `5..500`), `Suspend` (from `Active`, explicit `Temporary` or `Security`, validated reason `5..500`). |
| `StoreSuspensionKind` (`short`) | `None = 0`, `Temporary = 1`, `Security = 2`, `LegacyUnknown = 3` | Distinguishes new explicit suspension types (`Temporary` / `Security`) from legacy suspended rows (`LegacyUnknown`). |
| `PlatformAuditLog` | `Id`, `ActorUserId?`, `ActorEmail?`, `Action`, `TargetStoreId?`, `TargetStoreSlug?`, `Summary`, `Reason?`, `CorrelationId?`, `IpAddress?`, `TargetType?`, `TargetId?`, `Outcome`, `MetadataJson?`, `CreatedAtUtc` | Immutable factory `Create(...)` with trimmed bounded fields. Outcomes: `Succeeded`, `Rejected`, `Failed`. Target types: `Store`, `MerchantUser`, `PlatformUser`, `Invitation`. |
| `StoreSettings` | `Id`, `StoreId`, `CurrencyCode`, `TimeZoneId`, `DeliveryEnabled`, `PickupEnabled`, `PublicAddress?`, `FulfillmentAddress?`, `RowVersion`, `Currency?` | علاقة 1:1 مع `Store`. يمنع `PickupEnabled` و`PublicAddress` لمتاجر `OnlineOnly`؛ يتطلب `Currency` نشطة. |
| `StoreType` (`short`) | `Physical = 1`, `OnlineOnly = 2` | يحدد أهلية الاستلام الميداني وعنوان الزيارة العام. |
| `StoreStatus` (`short`) | `PendingApproval = 1`, `Active = 2`, `Suspended = 3`, `Rejected = 4` | يتحكم في `IsPubliclyAccessible` (`Status == Active`). |

### 2.3 الكتالوج (`Catalog/`)

| الكيان / Enum | أهم الحقول / القيم | السلوك والقيود (Invariants) |
|---|---|---|
| `Category` | `Id`, `StoreId`, `Name`, `Slug`, `IsActive`, `SortOrder`, `RowVersion` | `Create`, `Update`؛ يُطبع `Slug` إلى lower-case. |
| `Product` | `Id`, `StoreId`, `CategoryId`, `Name`, `Description?`, `Sku?`, `Price`, `Status`, `HasVariants`, `CreatedAtUtc`, `RowVersion`, `Images` | `Create`, `UpdateDetails`, `Publish`, `Archive`, `MoveToDraft`. يتطلب تطابق `StoreSettings.StoreId` و`Currency.Code` ودقة السعر غير السالب. تحويل النوع يحافظ على إجمالي `OnHand`، ويتطلب تخصيصاً صريحاً مساوياً للمخزون البسيط عند تفعيل المتغيرات؛ التحويل يرفض الحجوزات أو المراجع التي تمنع حذف هوية المتغير بأمان. |
| `ProductOption` / `ProductVariant` / `ProductVariantOptionValue` | `ProductOption` (`Id`, `Name`, `NormalizedName`, `SortOrder`)، `ProductVariant` (`Id`, `Sku?`, `CombinationKey` `<=400`, `OptionSummary` `<=400`, `Price?`, `IsActive`, `SortOrder`, `RowVersion`)، `ProductVariantOptionValue` (`OptionId`, `VariantId`, `Value`, `NormalizedValue`) | مفتاح التركيبة `v2:{len}:{OPT}{len}:{VAL}` يمنع تصادم الفواصل؛ لا توجد حالياً حقول ألوان/Swatches أو صور مرتبطة بالمتغير أو `CompareAtPrice` على المتغير؛ القيد `UX_ProductVariants_StoreId_ProductId_CombinationKey` يمنع تكرار التركيبة. |
| `Brand` / `ProductSpecification` / `CustomerSavedProduct` | `Brand` (`Name`, `Slug`, `LogoUrl?`, `IsActive`), `ProductSpecification` (`GroupName`, `Name`, `Value`, `SortOrder`), `CustomerSavedProduct` (`StoreId`, `CustomerId`, `ProductId`) | كيانات مملوكة للمتجر (`StoreId`). `ProductSpecification` يغذي تفاصيل المنتج وفلاتر الكتالوج الحالية. |
| `ProductImage` | `Id`, `StoreId`, `ProductId`, `ImageUrl`, `AltText?`, `SortOrder` | على مستوى المنتج فقط؛ `ImageUrl` رابط HTTPS مطلق بحد أقصى `1000` حرف عبر `CatalogImageUrl.Validate`؛ `AltText` بحد أقصى `250` حرفاً؛ `SortOrder >= 0`. |
| `ProductStatus` (`short`) | `Draft = 1`, `Published = 2`, `Archived = 3` | حالة نشر المنتج في الكتالوج. |

### 2.4 المخزون (`Inventory/`)

| الكيان / Enum | أهم الحقول / القيم | السلوك والقيود (Invariants) |
|---|---|---|
| `InventoryItem` | `Id`, `StoreId`, `ProductId`, `VariantId?`, `OnHand`, `Reserved`, `RowVersion`, `Available` (`OnHand - Reserved`), `IsAvailable` | سجل واحد للمنتج البسيط أو لكل Variant؛ لا يوجد حقل موقع مخزون في النموذج الحالي. `OnHand >= 0`، `Reserved >= 0`، `Reserved <= OnHand`. العمليات: `SetOnHand` (يرمي `InventoryOnHandBelowReservedException` إذا قلّ عن `Reserved`)، `AdjustOnHand`، `Reserve`، `ReleaseReservation`، `CommitReservation`، `WriteOffReservation`. |
| `InventoryAdjustment` | `Id`, `StoreId`, `ProductId`, `OrderId`, `OrderItemId`, `FulfillmentAttemptItemId?`, `OperationType`, `OnHandDelta`, `ReservedDelta`, `ReasonCode?`, `ActorUserId`, `OccurredAtUtc`, `Note?` | سجل تدقيق غير قابل للتعديل لعمليات الشطب (`CreateWriteOff`: ينقص `OnHandDelta` و`ReservedDelta` بمقدار `-quantity`). |
| `InventoryAdjustmentOperationType` | `WriteOffDamaged = 1`, `WriteOffLost = 2` | نوع تسوية الشطب عند التلف أو الفقد أثناء التوصيل. |

### 2.5 التوصيل (`Fulfillment/`)

| الكيان | أهم الحقول | السلوك والقيود (Invariants) |
|---|---|---|
| `DeliveryZone` | `Id`, `StoreId`, `Name`, `NormalizedName`, `FlatFee`, `IsEnabled`, `CreatedAtUtc`, `RowVersion` | `Create`, `UpdateFee`, `SetEnabled`, `Rename`. `NormalizedName` بأحرف كبيرة؛ `FlatFee >= 0` ومتوافق مع عملة `StoreSettings`. |

### 2.6 الهوية والجلسات (`Identity/`)

| الكيان / Enum | أهم الحقول / القيم | السلوك والقيود (Invariants) |
|---|---|---|
| `AppRole` | `Customer = 1`, `MerchantOwner = 2`, `PlatformAdmin = 3` | أدوار النظام المعرّفة في `IdentityRoleNames`. (المستخدمون الفعليون `RetailFlowIdentityUser` و`IdentityRole<Guid>` في طبقة Infrastructure عبر ASP.NET Core Identity). |
| `SessionTicket` | `Key`, `UserId`, `StoreId?`, `Value`, `ExpiresAtUtc`, `LastSeenAtUtc`, `CreatedAtUtc`, `AbsoluteExpiresAtUtc` | تذكرة جلسة مخزنة في الخادم مع مهلة خمول ومهلة مطلقة؛ تدعم `Create`, `Renew`, `RenewWithCanonicalAbsoluteExpiration`. |

### 2.7 السلة وCheckout والطلبات (`Orders/`)

| الكيان | أهم الحقول | السلوك والقيود (Invariants) |
|---|---|---|
| `Cart` | `Id`, `StoreId`, `CustomerId`, `UpdatedAtUtc`, `RowVersion`, `Items` | سلة واحدة لكل `(StoreId, CustomerId)` مع `RowVersion` للتزامن التفاؤلي. |
| `CartItem` | `Id`, `StoreId`, `CartId`, `ProductId`, `VariantId?`, `Quantity`, `RowVersion` | `Quantity > 0` مع `RowVersion`؛ فهارس تفرد مفلترة للمنتج البسيط (`VariantId IS NULL`) والمتغير (`VariantId IS NOT NULL`). |
| `CheckoutRequest` | `Id`, `StoreId`, `CustomerId`, `IdempotencyKey`, `RequestHash`, `Status`, `ClaimToken`, `OrderId?`, `ResponseStatusCode?`, `CreatedAtUtc`, `LastAttemptAtUtc`, `LeaseExpiresAtUtc`, `CompletedAtUtc?`, `ExpiresAtUtc` | سجل Idempotency ذري (ADR-0006): `DefaultLeaseDuration = 60s`، `DefaultRetentionDuration = 24h`، `LeaseRecoveryRetentionGrace = 5m`. الدوال: `Claim`, `MarkCompleted`, `MarkFailed`. |
| `Order` | `Id`, `StoreId`, `CustomerId`, `OrderNumber`, `FulfillmentMode`, `OrderStatus`, `FulfillmentStatus`, `PaymentStatus`, `CurrencyCode`, `Subtotal`, `DeliveryFee`, `Total`, `DeliveryZoneId?`, `DeliveryZoneName?`, `DeliveryAddress?`, `CancellationReason?`, `CreatedAtUtc`, `ReservationExpiresAtUtc`, `Version`, `RowVersion`, `Items`, `History`, `FulfillmentAttempts`, `ReservationSummary` | مهلة حجز المخزون `ReservationTimeoutMinutes = 1440` (24 ساعة، OD-001). إجمالي محاولات التوصيل الفيزيائية بحد أقصى `3`. يرمي `OrderStateConflictException` عند الانتقالات غير الصالحة. |
| `OrderItem` | `Id`, `StoreId`, `OrderId`, `ProductId`, `VariantId?`, `ProductName`, `Sku?`, `VariantSummary?`, `UnitPrice`, `Quantity`, `LineTotal`, `ReservationStatus` | لقطة تاريخية للمنتج والمتغير (`VariantSummary`) و`Sku` والسعر وقت الطلب (`Quantity > 0`) مع تتبع حالة حجز المخزون لكل سطر. |
| `OrderStatusHistory` | `Id`, `StoreId`, `OrderId`, `ActorUserId?`, `ActorRole`, `FromOrderStatus?`, `ToOrderStatus`, `FromFulfillmentStatus?`, `ToFulfillmentStatus`, `Note?`, `OccurredAtUtc` | سجل تاريخي غير قابل للتعديل لكل انتقال في حالة الطلب أو التنفيذ. |
| `FulfillmentAttempt` | `Id`, `StoreId`, `OrderId`, `AttemptNumber?`, `Status`, `IsActive`, `PreparedAtUtc`, `DispatchedAtUtc?`, `DeliveredAtUtc?`, `FailedAtUtc?`, `CancelledAtUtc?`, `FailureReasonCode?`, `FailureCategory?`, `FailureNote?`, `ResolvedAtUtc?`, `ResolvedByUserId?`, `ResolutionNote?`, `RetryIdempotencyKey?`, `RetryRequestHash?`, `Items` | يتتبع محاولات التوصيل الفردية وتصنيف الفشل (`ClassifyFailureReason`) ومعالجة التصحيح (`RecordCorrection`). |
| `FulfillmentAttemptItem` | `Id`, `StoreId`, `OrderId`, `FulfillmentAttemptId`, `OrderItemId`, `ProductId`, `Quantity`, `ReturnDisposition`, `ReturnedAtUtc?`, `ResolvedAtUtc?`, `ResolvedByUserId?`, `ResolutionNote?` | يتتبع تصرف الإرجاع (`ApplyDisposition`) لكل عنصر في محاولة التوصيل الفاشلة أو الملغاة. |

### 2.8 تعدادات الطلبات والتنفيذ (`Orders/OrderEnums.cs`)

- **`OrderStatus`**: `Pending = 1`, `Confirmed = 2`, `Completed = 3`, `Rejected = 4`, `Cancelled = 5`
- **`FulfillmentMode`**: `Delivery = 1`, `Pickup = 2`
- **`FulfillmentStatus`**: `Unfulfilled = 1`, `Preparing = 2`, `OutForDelivery = 3`, `ReadyForPickup = 4`, `Delivered = 5`, `PickedUp = 6`, `Failed = 7`, `Cancelled = 8`
- **`PaymentStatus`**: `Pending = 1`, `Collected = 2`, `Voided = 3`
- **`CheckoutRequestStatus`**: `InProgress = 1`, `Completed = 2`, `Failed = 3`
- **`InventoryReservationStatus`**: `Active = 1`, `ReturnPending = 2`, `Released = 3`, `Committed = 4`, `WrittenOff = 5`
- **`OrderReservationSummary`**: `Active = 1`, `ReturnPending = 2`, `PartiallyResolved = 3`, `Settled = 4`
- **`FulfillmentAttemptStatus`**: `Prepared = 1`, `Dispatched = 2`, `Delivered = 3`, `Failed = 4`, `Abandoned = 5`, `Cancelled = 6`
- **`ReturnDisposition`**: `NotRequired = 0`, `Pending = 1`, `Restockable = 2`, `Damaged = 3`, `Lost = 4`
- **`DeliveryFailureCategory`**: `Temporary = 1`, `RequiresCorrection = 2`, `NonRecoverable = 3`
- **`DeliveryFailureReasonCode`**: `CustomerUnavailable = 1`, `NoAnswer = 2`, `RescheduleRequested = 3` (`Temporary`), `IncompleteAddress = 4`, `WrongPhoneNumber = 5`, `AccessRestricted = 6`, `LegacyUnknown = 99` (`RequiresCorrection`), `CustomerRefused = 7`, `FraudSuspected = 8`, `RestrictedArea = 9`, `DamagedInTransit = 10`, `LostInTransit = 11` (`NonRecoverable`).

---

## 3. ملاحظات تصميمية

1. `OrderStatus` و`FulfillmentStatus` و`PaymentStatus` و`InventoryReservationStatus` محاور مستقلة تتحقق من اتساقها طرق `Order` Domain aggregate.
2. `OrderItem` يحتفظ بنسخة تاريخية من اسم المنتج و`Sku` و`UnitPrice` وقت الطلب، فلا يتأثر بتعديلات المنتج اللاحقة.
3. توجد كيانات بنية تحتية مستقلة في `src/RetailFlow.Infrastructure/Persistence/` (`ProductSkuRegistryEntry`, `CartAddOperation`, `EmailCooldownReservation`, `EmailOutboxMessage`, `EmailSuppression`) لدعم توحيد تفرد الـ SKU وعدم تكرار إضافة السلة والبريد وحجب الارتداد.
4. **كيانات مجال إضافية منفّذة بعد لقطة `2026-12-04`:** `StockCountSession` / `StockCountLine` (`Inventory/` — قفل الجرد لكل عنصر)، `CustomerReturn` / `CustomerReturnItem` (`Returns/` — المرتجعات)، `CodCollectionLedgerEntry` / `CashReconciliationSession` (`Finance/` — دفتر التحصيل)، `MerchantNotification` / `MerchantNotificationOutboxMessage` (`Notifications/`)، `MerchantSavedOrderView` (`Orders/`)، و`MerchantInvitation` / `MfaChallenge` (`Identity/`).
5. بعض القواعد مفروضة في Domain وبعضها في SQL constraints وfiltered unique indexes؛ يجب الحفاظ على المستويين معاً.
