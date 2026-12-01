# قاموس البيانات

هذا قاموس منطقي مختصر (Logical Summary) للكيانات والحقول الرئيسية المستخرجة من Domain models وEF configurations وMigrations، وليس مرجع DDL كاملاً. للحصول على DDL النهائي استخدم migrations على قاعدة البيانات المقصودة، ولا تعتبر هذا الملف بديلاً عن schema snapshot.

| Table / Entity | الأعمدة الأساسية | ضوابط/ملاحظات |
|---|---|---|
| Currencies | Code, NumericCode, MinorUnit, IsActive | Code 3 أحرف A-Z؛ NumericCode 3 أرقام؛ MinorUnit 0..4؛ بيانات seed عبر CurrencyConfiguration |
| Stores | Id, Name, Slug, StoreType, Status, branding/contact, CreatedAtUtc | unique slug؛ StoreType/Status check constraints |
| StoreSettings | Id, StoreId, CurrencyCode, TimeZoneId, DeliveryEnabled, PickupEnabled, PublicAddress, FulfillmentAddress | unique StoreId؛ علاقة بالمتجر والعملة |
| Categories | Id, StoreId, Name, Slug, IsActive, SortOrder | alternate key (StoreId, Id)، unique slug per store |
| Products | Id, StoreId, CategoryId, Name, Description, Sku, Price, Status, CreatedAtUtc | alternate key (StoreId, Id)؛ price>=0؛ indexes للـ status/category/sort/price؛ unique SKU per store when present |
| ProductImages | Id, StoreId, ProductId, ImageUrl, AltText, SortOrder | ترتبط بالمنتج عبر StoreId+ProductId |
| InventoryItems | Id, StoreId, ProductId, OnHand, Reserved, RowVersion | OnHand>=0, Reserved>=0, Reserved<=OnHand؛ unique per store/product |
| DeliveryZones | Id, StoreId, Name, NormalizedName, FlatFee, IsEnabled, CreatedAtUtc | flat fee>=0؛ unique normalized name per store |
| AspNetUsers | Id, UserName, StoreId?, Email, NormalizedEmail, DisplayName, PasswordHash, SecurityStamp, LockoutEnd, AccessFailedCount, TwoFactorEnabled, MfaEnrollmentStatus, MfaPendingExpiresAtUtc, ProtectedPendingAuthenticatorKey, MfaFailedAttempts, MfaLockoutEndUtc, LastUsedTotpTimeStep, IsActive, CreatedAtUtc | ASP.NET Core Identity؛ `UserName` = `Id.ToString("N")`؛ فهارس تفرد للبريد ضمن `StoreId` أو المنصة (`StoreId IS NULL`) |
| AspNetRoles / AspNetUserRoles | Role Id/Name (`Customer`, `MerchantOwner`, `PlatformAdmin`) | ربط الأدوار عبر Identity مع `AspNetUserTokens` / `AspNetUserClaims` / `AspNetUserLogins` / `AspNetRoleClaims` |
| DataProtectionKeys | Id, FriendlyName, Xml | مفتاح تشفير ASP.NET Core Data Protection (`IDataProtectionKeyContext`) مشفرة في Production بشهادة X.509 |
| SessionTickets | Key, UserId, StoreId?, Value, ExpiresAtUtc, LastSeenAtUtc, CreatedAtUtc, AbsoluteExpiresAtUtc, RowVersion | Key primary key؛ indexes على ExpiresAtUtc وAbsoluteExpiresAtUtc؛ Value varbinary(max)؛ `RowVersion` (Shadow Property, `rowversion`) للتزامن التفاؤلي |
| EmailCooldownReservations | Scope, Purpose, KeyHash, NextAllowedAtUtc | PK `(Scope, Purpose, KeyHash)`؛ `Scope` IN (1,2)؛ `Purpose` IN (1,2)؛ `KeyHash` `binary(32)` (HMAC-SHA256 بمفتاح 64 بايت، بدون PII نصية)؛ `NextAllowedAtUtc` `datetimeoffset(3)` (ساعة SQL Server `SYSUTCDATETIME()`)؛ `IX_EmailCooldownReservations_NextAllowedAtUtc`؛ تنظيف دوري عند الانتهاء عبر `MaintenanceBackgroundService` |
| EmailOutboxMessages | Id, UserId, StoreId?, Purpose, SecurityStampHash, Status, CreatedAtUtc, NextAttemptAtUtc, AttemptCount, ClaimToken?, LeaseExpiresAtUtc?, CompletedAtUtc?, DeadLetteredAtUtc?, TerminalAtUtc?, LastFailureCode? | PK `Id`؛ مراجع منطقية فقط (`UserId`, `StoreId?` بدون FK)؛ `SecurityStampHash` `binary(32)` (SHA-256 بدون بريد نصي أو توكنات أو روابط)؛ `Status` IN (1..5)؛ `CK_EmailOutboxMessages_TerminalAtUtc` (`Pending`/`Processing` = `NULL`, النهائية = `NOT NULL`)؛ `IX_EmailOutboxMessages_Status_NextAttemptAtUtc`, `IX_EmailOutboxMessages_Status_LeaseExpiresAtUtc`, والفهرس المفلتر `IX_EmailOutboxMessages_Status_TerminalAtUtc_Id`؛ تنظيف يومي محدود عبر `EmailOutboxRetentionBackgroundService` (30 يوماً `Completed`/`Cancelled`، 90 يوماً `DeadLettered`، حذف دائم) (`ADR-009`) |
| Carts | Id, StoreId, CustomerId, UpdatedAtUtc, RowVersion | unique StoreId+CustomerId؛ alternate key StoreId+Id؛ `rowversion` للتزامن التفاؤلي على مستوى Aggregate |
| CartItems | Id, StoreId, CartId, ProductId, Quantity, RowVersion | Quantity>0؛ unique StoreId+CartId+ProductId؛ FK مركّب `FK_CartItems_Products_StoreId_ProductId` (`Restrict`) وفهرس `IX_CartItems_StoreId_ProductId`؛ `rowversion` للتزامن التفاؤلي |
| CheckoutRequests | Id, StoreId, CustomerId, IdempotencyKey, RequestHash, Status, ClaimToken, LeaseExpiresAtUtc, LastAttemptAtUtc, CompletedAtUtc, OrderId?, ResponseStatusCode?, CreatedAtUtc, ExpiresAtUtc | IdempotencyKey<=128؛ RequestHash char(64)؛ Lease 60s؛ Retention 24h؛ unique store/customer/key |
| Orders | Id, StoreId, CustomerId, OrderNumber, FulfillmentMode, OrderStatus, FulfillmentStatus, PaymentStatus, CurrencyCode, Subtotal, DeliveryFee, Total, delivery info, timestamps, RowVersion | unique StoreId+OrderNumber؛ check enums/totals؛ alternate key StoreId+Id |
| OrderItems | Id, StoreId, OrderId, ProductId, ProductName, Sku, UnitPrice, Quantity, LineTotal, InventoryReservationStatus | quantity>0 والأسعار غير سالبة؛ `InventoryReservationStatus` IN (1..5)؛ `AK_OrderItems_StoreId_Id` و`AK_OrderItems_StoreId_OrderId_Id`؛ snapshot product fields |
| OrderStatusHistories | Id, StoreId, OrderId, ActorUserId?, ActorRole, from/to statuses, Note, OccurredAtUtc | سجل انتقالات مرتبط بالطلب عبر `FK_OrderStatusHistories_Orders_StoreId_OrderId` (`Restrict`) |
| FulfillmentAttempts | Id, StoreId, OrderId, AttemptNumber?, Status, IsActive, PreparedAtUtc, DispatchedAtUtc?, DeliveredAtUtc?, FailedAtUtc?, CancelledAtUtc?, FailureReasonCode?, FailureCategory?, FailureNote?, ResolvedAtUtc?, ResolvedByUserId?, ResolutionNote?, RetryIdempotencyKey?, RetryRequestHash? | PK `Id`; AK `AK_FulfillmentAttempts_StoreId_OrderId_Id`; FK `FK_FulfillmentAttempts_Orders_StoreId_OrderId` (`Restrict`); Filtered Unique Indexes: `UX_FulfillmentAttempts_StoreId_OrderId_Active` (`IsActive=1`), `UX_FulfillmentAttempts_StoreId_OrderId_AttemptNumber` (`1..3`), `UX_FulfillmentAttempts_StoreId_OrderId_RetryIdempotencyKey`; Check constraints للحالة والفئة |
| FulfillmentAttemptItems | Id, StoreId, OrderId, FulfillmentAttemptId, OrderItemId, ProductId, Quantity, ReturnDisposition, ReturnedAtUtc?, ResolvedAtUtc?, ResolvedByUserId?, ResolutionNote?, RowVersion | PK `Id`; AK `AK_FulfillmentAttemptItems_StoreId_Id`; `RowVersion` (Shadow Property, `rowversion`); FKs: `FK_FulfillmentAttemptItems_FulfillmentAttempts_StoreId_OrderId_FulfillmentAttemptId` (`Restrict`) و`FK_FulfillmentAttemptItems_OrderItems_StoreId_OrderId_OrderItemId` (`Restrict`); Unique `UX_FulfillmentAttemptItems_Attempt_OrderItem`; `ProductId` و`ResolvedByUserId` مراجع تاريخية/تدقيقية |
| InventoryAdjustments | Id, StoreId, ProductId, OrderId, OrderItemId, FulfillmentAttemptItemId?, OperationType, OnHandDelta, ReservedDelta, ReasonCode?, ActorUserId, OccurredAtUtc, Note? | PK `Id`; `OperationType` IN (1, 2); `OnHandDelta < 0 AND ReservedDelta < 0 AND OnHandDelta = ReservedDelta`; FKs (`Restrict`): `Products(StoreId, Id)`, `Orders(StoreId, Id)`, `OrderItems(StoreId, OrderId, Id)`, وnullable `FulfillmentAttemptItems(StoreId, Id)`; Filtered Unique `UX_InventoryAdjustments_OrderItem_WriteOff` (`OperationType IN (1, 2)`)؛ `ActorUserId` مرجع تدقيقي |

## بيانات حساسة أو تشغيلية

- `AspNetUsers.PasswordHash` و`AspNetUserTokens.Value` (`AuthenticatorKey` المشفر ببادئة `dp:v1:`) و`ProtectedPendingAuthenticatorKey`: لا تسجلها في logs ولا expose في DTO.
- `SessionTickets.Value`: serialized AuthenticationTicket؛ عاملها كبيانات حساسة وقيّد الوصول إلى قاعدة البيانات والنسخ الاحتياطية.
- `StoreSettings.FulfillmentAddress`: موصوفة في domain بأنها داخلية ولا يجب إظهارها في responses العامة؛ اختبارات Public Store Identity تتأكد من عدم كشفها.
- `Orders.DeliveryAddress`: عنوان يقدمه العميل ويجب التعامل معه كبيانات شخصية/حساسة.

## مراجعات مطلوبة

تحقق من سياسة الاحتفاظ بالطلبات والجلسات وسجلات الحالة، ومن تشفير النسخ الاحتياطية، ومن صلاحيات DB users، ومن عدم إدخال PII في telemetry.
