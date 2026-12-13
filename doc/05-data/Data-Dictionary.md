# قاموس البيانات (Data Dictionary)

> [!NOTE]
> **الحالة الموثقة:** Current / Implemented — يغطي جميع الـ `21 DbSet` في `RetailFlowDbContext.cs` + جداول ASP.NET Core Identity  
> **التاريخ:** `2026-12-04` | **الفرع:** `feature/wp-b-supply-chain` | **Commit:** `1a20b7a6d95e46837a7afdd270742c3213be1dcd`

هذا قاموس منطقي (Logical Summary) للكيانات والأعمدة والقيود الفعلية في Configurations وMigrations.

---

## 1. الجداول الأساسية (21 `DbSet` في `RetailFlowDbContext`)

| # | DbSet / Table | الأعمدة الأساسية | القيود والفهارس والملاحظات |
|---|---|---|---|
| 1 | `Currencies` | `Code` (PK, char 3), `NumericCode` (char 3), `MinorUnit` (`0..4`), `IsActive` | كيان عام غير مملوك لمتجر؛ `Code` A-Z و`NumericCode` أرقام. |
| 2 | `Stores` | `Id` (PK), `Name`, `Slug`, `StoreType`, `Status`, `LogoUrl?`, `PrimaryColor?`, `ContactEmail?`, `ContactPhone?`, `CreatedAtUtc`, `RowVersion` | `UX_Stores_Slug`؛ قيود CHECK على `StoreType` و`Status`؛ `RowVersion` مضاف في `20261204191035`. |
| 3 | `StoreSettings` | `Id` (PK), `StoreId`, `CurrencyCode`, `TimeZoneId`, `DeliveryEnabled`, `PickupEnabled`, `PublicAddress?`, `FulfillmentAddress?`, `RowVersion` | `UX_StoreSettings_StoreId`؛ FKs إلى `Stores` و`Currencies`؛ `RowVersion` مضاف في `20261204191035`. |
| 4 | `Categories` | `Id` (PK), `StoreId`, `ParentCategoryId?`, `Name`, `NameAr?`, `Slug`, `Description?`, `ImageUrl?`, `IconKey?`, `IsActive`, `SortOrder`, `RowVersion` | `AK_Categories_StoreId_Id`؛ `UX_Categories_StoreId_Slug`؛ `RowVersion` مضاف في `20261204191035`. |
| 5 | `Products` | `Id` (PK), `StoreId`, `CategoryId`, `Name`, `Description?`, `Sku?`, `Price`, `Status`, `CreatedAtUtc`, `RowVersion` | `AK_Products_StoreId_Id`؛ `Price >= 0`؛ `UX_Products_StoreId_Sku` (filtered)؛ FK إلى `Categories(StoreId, CategoryId)`؛ `RowVersion` مضاف في `20261204191035`. |
| 6 | `ProductImages` | `Id` (PK), `StoreId`, `ProductId`, `ImageUrl` (`<= 1000`), `AltText?` (`<= 250`), `SortOrder` | FK مركب `Products(StoreId, ProductId)`. |
| 7 | `InventoryItems` | `Id` (PK), `StoreId`, `ProductId`, `OnHand`, `Reserved`, `RowVersion` | `OnHand >= 0`, `Reserved >= 0`, `Reserved <= OnHand`؛ `UX_InventoryItems_StoreId_ProductId`؛ `rowversion`. |
| 8 | `DeliveryZones` | `Id` (PK), `StoreId`, `Name`, `NormalizedName`, `FlatFee`, `IsEnabled`, `CreatedAtUtc`, `RowVersion` | `FlatFee >= 0`؛ `UX_DeliveryZones_StoreId_NormalizedName`؛ `AK_DeliveryZones_StoreId_Id` و`RowVersion` مضافان في `20261204191035`. |
| 9 | `Carts` | `Id` (PK), `StoreId`, `CustomerId`, `UpdatedAtUtc`, `RowVersion` | `UX_Carts_StoreId_CustomerId`؛ `AK_Carts_StoreId_Id`؛ `rowversion`. |
| 10 | `CartItems` | `Id` (PK), `StoreId`, `CartId`, `ProductId`, `Quantity`, `RowVersion` | `Quantity > 0`؛ `UX_CartItems_StoreId_CartId_ProductId`؛ `FK_CartItems_Products_StoreId_ProductId` (`Restrict`) + `IX_CartItems_StoreId_ProductId`؛ `FK_CartItems_Carts_StoreId_CartId` (`Cascade`)؛ `rowversion`. |
| 11 | `Orders` | `Id` (PK), `StoreId`, `CustomerId`, `OrderNumber`, `FulfillmentMode`, `OrderStatus`, `FulfillmentStatus`, `PaymentStatus`, `CurrencyCode`, `Subtotal`, `DeliveryFee`, `Total`, `DeliveryZoneId?`, `DeliveryZoneName?` (`nvarchar(200)`), `DeliveryAddress?`, `CancellationReason?`, `CreatedAtUtc`, `ReservationExpiresAtUtc`, `Version`, `RowVersion` | `AK_Orders_StoreId_Id`؛ `UX_Orders_StoreId_OrderNumber`؛ `FK_Orders_DeliveryZones_StoreId_DeliveryZoneId` (`Restrict`)؛ فهارس `IX_Orders_Pending_ReservationExpiresAtUtc_Id` و`IX_Orders_StoreId_CreatedAtUtc_Id` و`IX_Orders_StoreId_DeliveryZoneId`؛ `rowversion`. |
| 12 | `OrderItems` | `Id` (PK), `StoreId`, `OrderId`, `ProductId`, `ProductName`, `Sku?`, `UnitPrice`, `Quantity`, `LineTotal`, `ReservationStatus` | `AK_OrderItems_StoreId_Id` و`AK_OrderItems_StoreId_OrderId_Id`؛ `FK_OrderItems_Products_StoreId_ProductId` (`Restrict`) + `IX_OrderItems_StoreId_ProductId`؛ `ReservationStatus` IN (1..5). |
| 13 | `OrderStatusHistories` | `Id` (PK), `StoreId`, `OrderId`, `ActorUserId?`, `ActorRole`, `FromOrderStatus?`, `ToOrderStatus`, `FromFulfillmentStatus?`, `ToFulfillmentStatus`, `Note?`, `OccurredAtUtc` | FK `Orders(StoreId, OrderId)`؛ 4 قيود CHECK على `From/To OrderStatus` و`From/To FulfillmentStatus` مضافة في `20261204191035`. |
| 14 | `FulfillmentAttempts` | `Id` (PK), `StoreId`, `OrderId`, `AttemptNumber?`, `Status`, `IsActive`, `PreparedAtUtc`, `DispatchedAtUtc?`, `DeliveredAtUtc?`, `FailedAtUtc?`, `CancelledAtUtc?`, `FailureReasonCode?`, `FailureCategory?`, `FailureNote?`, `ResolvedAtUtc?`, `ResolvedByUserId?`, `ResolutionNote?`, `RetryIdempotencyKey?`, `RetryRequestHash?` | `AK_FulfillmentAttempts_StoreId_OrderId_Id`؛ Filtered Unique Indexes: `UX_FulfillmentAttempts_StoreId_OrderId_Active`, `UX_FulfillmentAttempts_StoreId_OrderId_AttemptNumber`, `UX_FulfillmentAttempts_StoreId_OrderId_RetryIdempotencyKey`. |
| 15 | `FulfillmentAttemptItems` | `Id` (PK), `StoreId`, `OrderId`, `FulfillmentAttemptId`, `OrderItemId`, `ProductId`, `Quantity`, `ReturnDisposition`, `ReturnedAtUtc?`, `ResolvedAtUtc?`, `ResolvedByUserId?`, `ResolutionNote?`, `RowVersion` | `AK_FulfillmentAttemptItems_StoreId_Id`؛ `UX_FulfillmentAttemptItems_Attempt_OrderItem`؛ Shadow `RowVersion` (`rowversion`). |
| 16 | `InventoryAdjustments` | `Id` (PK), `StoreId`, `ProductId`, `OrderId`, `OrderItemId`, `FulfillmentAttemptItemId?`, `OperationType`, `OnHandDelta`, `ReservedDelta`, `ReasonCode?`, `ActorUserId`, `OccurredAtUtc`, `Note?` | `OperationType` IN (1, 2)؛ `OnHandDelta < 0 AND ReservedDelta < 0 AND OnHandDelta = ReservedDelta`؛ `UX_InventoryAdjustments_OrderItem_WriteOff`؛ FKs إلى `Products`, `Orders`, `OrderItems`, `FulfillmentAttemptItems?`. |
| 17 | `CheckoutRequests` | `Id` (PK), `StoreId`, `CustomerId`, `IdempotencyKey` (`<= 128`), `RequestHash` (`char(64)`), `Status`, `ClaimToken`, `OrderId?`, `ResponseStatusCode?`, `CreatedAtUtc`, `LastAttemptAtUtc`, `LeaseExpiresAtUtc`, `CompletedAtUtc?`, `ExpiresAtUtc` | `UX_CheckoutRequests_StoreId_CustomerId_IdempotencyKey`؛ `FK_CheckoutRequests_Orders_StoreId_OrderId` (`Restrict`, nullable) + `IX_CheckoutRequests_StoreId_OrderId`؛ `IX_CheckoutRequests_ExpiresAtUtc_Id`. |
| 18 | `SessionTickets` | `Key` (PK), `UserId`, `StoreId?`, `Value` (`varbinary(max)`), `ExpiresAtUtc`, `LastSeenAtUtc`, `CreatedAtUtc`, `AbsoluteExpiresAtUtc`, `RowVersion` | `FK_SessionTickets_AspNetUsers_UserId` (`Cascade`)؛ `FK_SessionTickets_Stores_StoreId` (`NoAction`, nullable)؛ Shadow `RowVersion` (`rowversion`)؛ فهارس انتهاء الصلاحية. |
| 19 | `EmailCooldownReservations` | `Scope` (PK), `Purpose` (PK), `KeyHash` (PK, `binary(32)`), `NextAllowedAtUtc` | جدول مستقل بدون FKs؛ `IX_EmailCooldownReservations_NextAllowedAtUtc`. |
| 20 | `EmailOutboxMessages` | `Id` (PK), `UserId`, `StoreId?`, `Purpose`, `SecurityStampHash` (`binary(32)`), `Status` (`1..5`), `CreatedAtUtc`, `NextAttemptAtUtc`, `AttemptCount`, `ClaimToken?`, `LeaseExpiresAtUtc?`, `CompletedAtUtc?`, `DeadLetteredAtUtc?`, `TerminalAtUtc?`, `LastFailureCode?` | جدول مستقل بدون FKs؛ `CK_EmailOutboxMessages_TerminalAtUtc`؛ `IX_EmailOutboxMessages_Status_TerminalAtUtc_Id` (filtered). |
| 21 | `DataProtectionKeys` | `Id` (PK), `FriendlyName?`, `Xml?` | جدول ASP.NET Core `IDataProtectionKeyContext` مستقل تماماً. |

---

## 2. جداول ASP.NET Core Identity

| Table | الأعمدة / الدور | الملاحظات |
|---|---|---|
| `AspNetUsers` | `Id` (PK, `Guid`), `UserName`, `StoreId?`, `Email`, `NormalizedEmail`, `DisplayName`, `PasswordHash`, `SecurityStamp`, `LockoutEnd`, `AccessFailedCount`, `TwoFactorEnabled`, `MfaEnrollmentStatus`, `MfaPendingExpiresAtUtc`, `ProtectedPendingAuthenticatorKey`, `MfaFailedAttempts`, `MfaLockoutEndUtc`, `LastUsedTotpTimeStep`, `IsActive`, `CreatedAtUtc` | `FK_AspNetUsers_Stores_StoreId` (`Restrict`, nullable)؛ فهارس تفرد للبريد ضمن `StoreId` أو المنصة (`StoreId IS NULL`). |
| `AspNetRoles` | `Id`, `Name` (`Customer`, `MerchantOwner`, `PlatformAdmin`), `NormalizedName`, `ConcurrencyStamp` | أدوار النظام الثابتة. |
| `AspNetUserRoles`, `AspNetUserClaims`, `AspNetUserLogins`, `AspNetUserTokens`, `AspNetRoleClaims` | جداول Identity القياسية | مرتبطة بـ `AspNetUsers` / `AspNetRoles` عبر `Cascade`. |

---

## 3. بيانات حساسة أو تشغيلية

- `AspNetUsers.PasswordHash` و`AspNetUserTokens.Value` و`ProtectedPendingAuthenticatorKey`: بيانات مصادقة حساسة لا تُسجَّل ولا تُعرَض في DTOs.
- `SessionTickets.Value`: تذكرة مصادقة مسلسلة حساسة.
- `StoreSettings.FulfillmentAddress`: عنوان داخلي لا يُكشَف في الاستجابات العامة.
- `Orders.DeliveryAddress`: عنوان شخصي للعميل.
