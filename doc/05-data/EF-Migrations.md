# EF Core Migrations

> [!NOTE]
> **الحالة الموثقة:** Current / Implemented — `27` Migration في `src/RetailFlow.Infrastructure/Persistence/Migrations/`  
> **التاريخ:** `2026-12-13` | **الفرع:** `main` | **Commit:** `cef779c090f41db5b8f3c4068c9a9863ffa6cdb4`

---

## 1. التسلسل الزمني الكامل للـ Migrations (27 ملفاً)

| # | اسم الملف (Exact Migration Name) | الغرض المرصود |
|---|---|---|
| 1 | `20261125123923_InitialCatalogSlice.cs` | إنشاء `Currencies`, `Stores`, `StoreSettings`, `Categories`, `Products`, `InventoryItems`, `ProductImages` مع القيود والفهارس والبذور |
| 2 | `20261125130511_HardenCurrencyConstraints.cs` | تشديد قيود العملة (`Currencies`) |
| 3 | `20261125232250_AddStoreBrandingAddressesAndDeliveryZones.cs` | إضافة حقول branding/contact وعناوين `StoreSettings` وجدول `DeliveryZones` |
| 4 | `20261125234754_AddCartOrdersAndCheckoutIdempotency.cs` | إنشاء `Carts`, `CartItems`, `CheckoutRequests`, `Orders`, `OrderItems`, `OrderStatusHistories` |
| 5 | `20261125234930_AddIdentityAndSessionTickets.cs` | إنشاء `AppUsers` و`SessionTickets` |
| 6 | `20261126085623_AddDataProtectionKeys.cs` | إنشاء `DataProtectionKeys` (`IDataProtectionKeyContext`) |
| 7 | `20261126092137_AddCheckoutRequestLeaseAndRecoveryFields.cs` | إضافة حقول Lease والاسترداد (`ClaimToken`, `LeaseExpiresAtUtc`, `LastAttemptAtUtc`, `CompletedAtUtc`) إلى `CheckoutRequests` |
| 8 | `20261126094533_AdoptAspNetCoreIdentity.cs` | تحويل `AppUsers` إلى `AspNetUsers` مع الحفاظ على البيانات وإضافة جداول ASP.NET Core Identity القياسية |
| 9 | `20261126101201_AddIdentityMfaHardeningFields.cs` | إضافة حقول تحصين MFA في `AspNetUsers` (`MfaEnrollmentStatus`, `MfaPendingExpiresAtUtc`, `ProtectedPendingAuthenticatorKey`, `MfaFailedAttempts`, `MfaLockoutEndUtc`, `LastUsedTotpTimeStep`) |
| 10 | `20261126112151_AddCartAndCartItemRowVersion.cs` | إضافة أعمدة `RowVersion` (`rowversion`) إلى `Carts` و`CartItems` |
| 11 | `20261126113905_AddSessionTicketAbsoluteLifetime.cs` | إضافة `CreatedAtUtc` و`AbsoluteExpiresAtUtc` وفهرس انتهاء مطلق على `SessionTickets` |
| 12 | `20261127233914_AddFailedDeliveryLifecycleAndInventoryAudit.cs` | إنشاء `FulfillmentAttempts`, `FulfillmentAttemptItems`, `InventoryAdjustments` وإضافة `Order.Version` و`OrderItem.ReservationStatus` |
| 13 | `20261128001900_AddFulfillmentAttemptItemConcurrencyToken.cs` | إضافة `RowVersion` (`rowversion`) إلى `FulfillmentAttemptItems` |
| 14 | `20261128230626_SEC06_AddSessionTicketRowVersion.cs` | إضافة `RowVersion` (`rowversion`) إلى `SessionTickets` |
| 15 | `20261129083303_SEC01_AddEmailCooldownReservations.cs` | إنشاء جدول `EmailCooldownReservations` المستقل وفهرسه |
| 16 | `20261129102029_F06_AddEmailOutboxMessages.cs` | إنشاء جدول `EmailOutboxMessages` المستقل وقيوده وفهارسه (`ADR-009`) |
| 17 | `20261129113438_F06_AddEmailOutboxRetention.cs` | إضافة `TerminalAtUtc` وتعبئته تاريخياً مع `CK_EmailOutboxMessages_TerminalAtUtc` والفهرس المفلتر `IX_EmailOutboxMessages_Status_TerminalAtUtc_Id` |
| 18 | `20261201092545_WP04_AddCartItemProductForeignKey.cs` | إضافة `IX_CartItems_StoreId_ProductId` و`FK_CartItems_Products_StoreId_ProductId` (`Restrict`) |
| 19 | `20261202081232_WP03_AddSessionAndUserForeignKeys.cs` | إضافة `IX_SessionTickets_UserId`, `IX_SessionTickets_StoreId` و3 مفاتيح أجنبية: `FK_SessionTickets_AspNetUsers_UserId` (`Cascade`), `FK_SessionTickets_Stores_StoreId` (`NoAction`), `FK_AspNetUsers_Stores_StoreId` (`Restrict`) |
| 20 | `20261203122500_WP05M_AddCheckoutRequestOrderForeignKey.cs` | إضافة `FK_CheckoutRequests_Orders_StoreId_OrderId` (`Restrict`) والفهرس `IX_CheckoutRequests_StoreId_OrderId` |
| 21 | `20261204191035_AddBackendIntegrityAndIndexes.cs` | إضافة `RowVersion` إلى `Stores`, `StoreSettings`, `Categories`, `Products`, `DeliveryZones`؛ توسيع `Orders.DeliveryZoneName` إلى `nvarchar(200)`؛ إضافة `AK_DeliveryZones_StoreId_Id` و4 قيود CHECK على `OrderStatusHistories` و5 فهارس (`IX_Orders_Pending_ReservationExpiresAtUtc_Id`, `IX_Orders_StoreId_CreatedAtUtc_Id`, `IX_Orders_StoreId_DeliveryZoneId`, `IX_OrderItems_StoreId_ProductId`, `IX_CheckoutRequests_ExpiresAtUtc_Id`) ومفتاحَي ربط (`FK_OrderItems_Products_StoreId_ProductId`, `FK_Orders_DeliveryZones_StoreId_DeliveryZoneId`) |
| 22 | `20261207232633_WP03_AddMerchantInvitations.cs` | إنشاء جدول `MerchantInvitations` (`TokenHash`, `ExpiresAtUtc`, `AcceptedAtUtc`, `StoreId`, `InvitedByUserId`) |
| 23 | `20261209200000_AddElectronicsCatalogTemplate.cs` | إضافة دعم شجرة الفئات (`ParentCategoryId`, `Description`, `ImageUrl`) ومواصفات المنتجات (`ProductSpecifications`) لقالب متجر الإلكترونيات |
| 24 | `20261209213000_AddProductBrandAndSalePricing.cs` | إنشاء جدول `Brands` وإضافة `BrandId`, `CompareAtPrice`, `IsFeatured`, `Warranty` إلى `Products` |
| 25 | `20261209220000_AddStorefrontCatalogCapabilities.cs` | إضافة `NameAr`, `IconKey` للفئات وفهارس العرض والتصفية للكتالوج العام |
| 26 | `20261209233500_AddOrderCustomerPhoneForPublicTracking.cs` | إضافة `CustomerPhone` إلى `Orders` لدعم تتبع الطلبات العامة (`TrackPublicOrderAsync`) |
| 27 | `20261213080241_AddMfaChallenges.cs` | إنشاء جدول `MfaChallenges` وفهارسه لدعم تحديات MFA القائمة على التوكن لـ `MerchantOwner` |

كل migration لها ملف `.Designer.cs` مقابل، ويوجد `RetailFlowDbContextModelSnapshot.cs`.

---

## 2. تشغيل الـ Migrations

```bash
dotnet ef migrations list \
  --project src/RetailFlow.Infrastructure \
  --startup-project src/RetailFlow.Api \
  --context RetailFlowDbContext

dotnet ef database update \
  --project src/RetailFlow.Infrastructure \
  --startup-project src/RetailFlow.Api \
  --context RetailFlowDbContext
```

> **ملاحظة:** الجداول التي تحتوي Filtered Unique Indexes تتطلب `SET QUOTED_IDENTIFIER ON` (مضمون افتراضياً في `Microsoft.Data.SqlClient` و`dotnet ef`؛ وعند استخدام `sqlcmd` يدوياً يجب تمرير `-I`).
