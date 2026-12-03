# EF Core Migrations

## تسلسل migrations المرصود

بحسب أسماء الملفات في `src/RetailFlow.Infrastructure/Persistence/Migrations/`:

| Migration | الغرض المرصود |
|---|---|
| `20261125123923_InitialCatalogSlice` | Currencies, Stores, StoreSettings, Categories, Products, InventoryItems, ProductImages + القيود والفهارس والبذور |
| `20261125130511_HardenCurrencyConstraints` | تشديد قيود العملة |
| `20261125232250_AddStoreBrandingAddressesAndDeliveryZones` | حقول branding/contact وعناوين StoreSettings وجدول DeliveryZones |
| `20261125234754_AddCartOrdersAndCheckoutIdempotency` | Cart/CartItems/CheckoutRequests/Orders/OrderItems/OrderStatusHistories |
| `20261125234930_AddIdentityAndSessionTickets` | AppUsers وSessionTickets |
| `20261126085623_AddDataProtectionKeys` | DataProtectionKeys (`IDataProtectionKeyContext`) |
| `20261126092137_AddCheckoutRequestLeaseAndRecoveryFields` | CheckoutRequests (`ClaimToken`, `LeaseExpiresAtUtc`, `LastAttemptAtUtc`, `CompletedAtUtc`) |
| `20261126094533_AdoptAspNetCoreIdentity` | تحويل `AppUsers` إلى `AspNetUsers` مع الحفاظ على `Guid` وبيانات المستخدمين، وإضافة `AspNetRoles`, `AspNetUserRoles`, `AspNetUserClaims`, `AspNetUserLogins`, `AspNetUserTokens`, `AspNetRoleClaims` وتحويل الأدوار (`1/2/3`) |
| `20261126101201_AddIdentityMfaHardeningFields` | حقول حالة MFA في `AspNetUsers` (`MfaEnrollmentStatus`, `MfaPendingExpiresAtUtc`, `ProtectedPendingAuthenticatorKey`, `MfaFailedAttempts`, `MfaLockoutEndUtc`, `LastUsedTotpTimeStep`) |
| `20261126112151_AddCartAndCartItemRowVersion` | إضافة أعمدة `RowVersion` على `Carts` و`CartItems` للتزامن التفاؤلي |
| `20261126113905_AddSessionTicketAbsoluteLifetime` | إضافة `CreatedAtUtc` و`AbsoluteExpiresAtUtc` وفهرس انتهاء مطلق على `SessionTickets` |
| `20261127233914_AddFailedDeliveryLifecycleAndInventoryAudit` | إضافة `FulfillmentAttempts`, `FulfillmentAttemptItems`, `InventoryAdjustments` وحقول `Order.Version`/`InventoryReservationStatus` |
| `20261128001900_AddFulfillmentAttemptItemConcurrencyToken` | إضافة عمود `RowVersion` (`rowversion`) إلى `FulfillmentAttemptItems` للتزامن التفاؤلي |
| `20261128230626_SEC06_AddSessionTicketRowVersion` | إضافة عمود `RowVersion` (`rowversion`) إلى `SessionTickets` للتزامن التفاؤلي (إضافي دون مساس بالصفوف القائمة؛ يتطلب استكمال تصريف النسخ القديمة عند النشر المتدرج، والتراجع `Down()` يحذف العمود بعد التأكد من عدم اعتماد أي نسخة تطبيق عليه) |
| `20261129083303_SEC01_AddEmailCooldownReservations` | إنشاء جدول `EmailCooldownReservations` المستقل (`PK_EmailCooldownReservations`, قيود `Scope`/`Purpose`, وفهرس `IX_EmailCooldownReservations_NextAllowedAtUtc`) لدعم `WP-SEC01-C`؛ إضافي بالكامل ولا يمس `AspNetUsers`، و`Down()` يحذف الجدول |
| `20261129102029_F06_AddEmailOutboxMessages` | إنشاء جدول `EmailOutboxMessages` المستقل (`PK_EmailOutboxMessages`، قيود `Purpose`/`Status`/`AttemptCount`، وفهارس `Status+NextAttemptAtUtc` و`Status+LeaseExpiresAtUtc`) لدعم `F-06` (`ADR-009`)؛ التراجع `Down()` يحذف الجدول ويفقد أي رسائل معلقة ما لم تُفرّغ أو تُنسخ احتياطياً أولاً |
| `20261129113438_F06_AddEmailOutboxRetention` | إضافة `TerminalAtUtc` (`datetimeoffset(3)`), تعبئة تاريخية (`Completed`/`DeadLettered` من الطابع النهائي أو `CreatedAtUtc`، و`Cancelled` من وقت الترحيل `SYSUTCDATETIME()`، وترك `Pending`/`Processing` كـ `NULL`)، وقيد `CK_EmailOutboxMessages_TerminalAtUtc` والفهرس المفلتر `IX_EmailOutboxMessages_Status_TerminalAtUtc_Id` لدعم `F06-OPS-01` (`ADR-009`)؛ التراجع `Down()` يزيل إضافات الاحتفاظ فقط دون مساس بالجدول أو الصفوف |
| `20261201092545_WP04_AddCartItemProductForeignKey` | إضافة الفهرس `IX_CartItems_StoreId_ProductId` والمفتاح الأجنبي المركّب `FK_CartItems_Products_StoreId_ProductId` (`CartItems(StoreId, ProductId)` -> `Products(StoreId, Id)`, `ON DELETE NO ACTION` / EF `Restrict`) لدعم `WP-04`؛ التراجع `Down()` يزيل القيد والفهرس فقط دون مساس بالجدول أو الصفوف |
| `20261202081232_WP03_AddSessionAndUserForeignKeys` | إضافة فهرسَي `IX_SessionTickets_UserId` و`IX_SessionTickets_StoreId` والمفاتيح الأجنبية `FK_SessionTickets_AspNetUsers_UserId` (`Cascade`) و`FK_SessionTickets_Stores_StoreId` (`NoAction`, يقبل `NULL` لـ `PlatformAdmin`) و`FK_AspNetUsers_Stores_StoreId` (`Restrict`, يقبل `NULL` لـ `PlatformAdmin`) لدعم `WP-03` (`M2`)؛ التراجع `Down()` يزيل القيود الثلاثة والفهرسين فقط دون حذف بيانات (وتطبيق `M2` على أي بيئة مستهدفة يتطلب `Gate E`) |
| `20261203122500_WP05M_AddCheckoutRequestOrderForeignKey` | إضافة المفتاح الأجنبي المركّب `FK_CheckoutRequests_Orders_StoreId_OrderId` (`CheckoutRequests(StoreId, OrderId)` -> `Orders(StoreId, Id)` / `AK_Orders_StoreId_Id`, `ON DELETE NO ACTION` / EF `Restrict`) والفهرس غير الفريد `IX_CheckoutRequests_StoreId_OrderId` الذي ينشئه EF Core 10 `ForeignKeyIndexConvention` تلقائياً لخصائص FK؛ يبقى `OrderId` اختيارياً للحالات غير المكتملة. مصدر السلوك: [EF Core Indexes](https://learn.microsoft.com/en-us/ef/core/modeling/indexes) و[ForeignKeyIndexConvention (EF Core 10)](https://learn.microsoft.com/en-us/dotnet/api/microsoft.entityframeworkcore.metadata.conventions.foreignkeyindexconvention?view=efcore-10.0). التراجع `Down()` يزيل القيد والفهرس فقط دون مساس بالصفوف. |

كل migration لها Designer file، ويوجد `RetailFlowDbContextModelSnapshot.cs`.

## تشغيل migrations

من جذر المستودع بعد ضبط الاتصال:

```bash
dotnet tool restore

dotnet ef migrations list \
  --project src/RetailFlow.Infrastructure \
  --startup-project src/RetailFlow.Api \
  --context RetailFlowDbContext

dotnet ef database update \
  --project src/RetailFlow.Infrastructure \
  --startup-project src/RetailFlow.Api \
  --context RetailFlowDbContext
```

الأمر يفترض وجود `dotnet-ef` متاحاً محلياً/عبر tool manifest أو global tool متوافق. لا يوجد دليل على وجود tool manifest خاص بالمنتج في الشجرة؛ الـ CI يستعيد local tools من manifest تحت `experiments/IdentitySpike`، لذلك تحقق من إعداد dotnet-ef محلياً قبل نسخ الأمر كما هو.

## قواعد إدارة Migration

1. لا تعدّل migration مطبقة على بيئة مشتركة دون خطة تصحيح صريحة.
2. راجع SQL script الناتج قبل الإنتاج.
3. خذ backup وجرّب restore قبل ترقية schema ذات أثر كبير.
4. اجعل migration idempotency وdata backfill واضحين.
5. نفّذ integration tests على نسخة SQL Server مماثلة لبيئة التشغيل.
6. افحص lock duration والفهارس وأثر عمليات ALTER TABLE الكبيرة.
7. لا تستخدم `EnsureCreated` كبديل عن migrations في المسار الإنتاجي.
8. الجداول التي تحتوي Filtered Unique Indexes (`UX_FulfillmentAttempts_*`, `UX_InventoryAdjustments_OrderItem_WriteOff`, `UX_Products_StoreId_Sku` وغيرها) تتطلب `SET QUOTED_IDENTIFIER ON` على الجلسة: هذا مضمون افتراضياً عبر `Microsoft.Data.SqlClient` / `dotnet ef database update`، أما عند تشغيل سكريبتات SQL يدوياً عبر `sqlcmd` فيجب تمرير الراية `-I`.

## نقطة تشغيلية

الـ CI يطبق migrations على SQL Server مؤقت، لكن لا يثبت ذلك وجود migration deployment process لقاعدة بيانات إنتاج دائمة. يلزم توثيق release owner وapproval وrollback strategy.
