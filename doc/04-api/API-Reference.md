# مرجع API المستخرج من Endpoint Mapping

> [!NOTE]
> **الحالة الموثقة:** Current / Implemented — مستخرج من الكود الفعلي في `src/RetailFlow.Api/**`  
> **التاريخ:** `2026-12-22` | **الفرع:** `main` | **Commit:** `ce338fb0049fae4b23415cc2e7b98248319735b8`

**Base path:** `/api`  
**Authentication:** ASP.NET Core Cookie Authentication (`__Host-RetailFlow.Session` عبر `SqlSessionTicketStore` بمدد حسب الدور: `PlatformAdmin` 1h/8h، `MerchantOwner` 4h/24h، `Customer` 12h/7d)، باستثناء المسارات العامة ومسارات الدخول/التسجيل/الاستعادة وWebhook البريد.  
**Authorization Policies:** `Customer` (`AppRole.Customer`), `MerchantOwner` (`AppRole.MerchantOwner` + `mfa_enrolled=true` و`amr=mfa` عند تفعيل `RequireMerchantMfa`), `PlatformAdminEnrollment` (`AppRole.PlatformAdmin`), `PlatformAdmin` (`AppRole.PlatformAdmin` + `mfa_enrolled=true` و`amr=mfa` عند تفعيل `RequireAdminMfa`).  
**OpenAPI:** يُعرض عبر `MapOpenApi()` (`/openapi/v1.json`) في Development فقط؛ ويتم التحقق من المسارات الحرجة آلياً في `OpenApiContractInventoryTests`.

---

> **Catalog contract boundary (2026-12-22):** مرشحات `cpuBrand`, `gpuBrand`, `ramCapacity`, `ramType`, و`ssdCapacity` أدناه هي حقول حالية متخصصة في الإلكترونيات، وليست API عامة لكل القطاعات. لا توجد حالياً API لعناصر `CommerceVertical` أو Attribute Definitions أو dynamic category facets. عند تنفيذ التصميم المستهدف يجب الحفاظ على توافق هذا العقد خلال فترة انتقال واختبارات E2E.

## 1. Public Store API

Group: `/api/stores/{slug}`، يحل `{slug}` إلى متجر `Active` عبر `StoreResolutionEndpointFilter` ولا يتطلب Authorization policy.

| Method | Path | الغرض | الاستجابة الرئيسية |
|---|---|---|---|
| GET | `/api/stores/{slug}` | هوية المتجر العامة وbranding وخيارات التوصيل/الاستلام | `200 OK` (`PublicStoreIdentityDto`) / `404` |
| GET | `/api/stores/{slug}/delivery-zones` | مناطق التوصيل المفعّلة | `200 OK` (`PublicDeliveryZonesResponse`) / `404` |
| GET | `/api/stores/{slug}/catalog/categories` | الفئات النشطة مع Parent/Child وحقول العرض ثنائية اللغة وصورة منتج ممثلة (`nameAr`, `iconKey`, `featuredProductImageUrl`) | `200 OK` (`CatalogCategoriesResponse`) |
| GET | `/api/stores/{slug}/catalog/brands` | العلامات التجارية النشطة في المتجر | `200 OK` (`IReadOnlyList<StoreBrandDto>`) |
| GET | `/api/stores/{slug}/catalog/filters` | واجهات التصفية (facets) حسب الفئة الاختيارية | `200 OK` (`CatalogFilterFacetsDto`) |
| GET | `/api/stores/{slug}/catalog/products` | قائمة المنتجات المنشورة مع ترقيم الصفحات | `200 OK` (`CatalogProductsResponse`) / `400` |
| GET | `/api/stores/{slug}/catalog/products/{productId:guid}` | تفاصيل منتج `Published` | `200 OK` (`CatalogProductDetailsDto`) / `404` |
| POST | `/api/stores/{slug}/orders/track` | تتبع طلب عام برقم الطلب ورقم الهاتف (`IAccountRateLimiter` `order_tracking`) | `200 OK` (`PublicOrderTrackingDto`) / `400` / `404` |

Each `CatalogCategoryDto` can include `imageUrl` (merchant-supplied category artwork) and `featuredProductImageUrl` (a deterministic representative image from a published product in that category). For root categories, the representative image may come from a visible descendant category. This lets storefront category tiles render without issuing one product-list request per category.

`GET products` query parameters: `page` (default `1`), `pageSize` (default `20`, max `50`), `search` (max `100` chars), `categoryId`, `categorySlug`, `brandSlug`, `minPrice`, `maxPrice`, `inStock`, `onSale`, `featuredOnly`, `manufacturer`, `cpuBrand`, `gpuBrand`, `ramCapacity`, `ramType`, `ssdCapacity`, `seed`, `sort` (`newest|price_asc|price_desc|name_asc|name_desc|popular|discount|random`).

---

## 2. Store Authentication (`/api/stores/{slug}/auth`)

Group metadata: `IdentityScopeType.Store`، `WithSensitiveNoStoreCacheControl()`، و`StoreResolutionEndpointFilter`.

| Method | Path | الغرض | الحماية / القيود |
|---|---|---|---|
| POST | `/api/stores/{slug}/auth/register` | تسجيل Customer جديد؛ يُرجع `200 OK` برسالة عامة غير كاشفة دون فتح جلسة (أو `409` عند وجود جلسة نشطة) | Store resolution + `IAccountRateLimiter` (`register`) |
| POST | `/api/stores/{slug}/auth/login` | دخول مستخدم المتجر (يدعم `TwoFactorCode` / `RecoveryCode`) | Store resolution + `IAccountRateLimiter` (`login`) |
| POST | `/api/stores/{slug}/auth/logout` | إنهاء الجلسة (`204 No Content`) | Authenticated + `TenantClaimMatchEndpointFilter` |
| GET | `/api/stores/{slug}/auth/me` | بيانات المستخدم الحالي (`UserId, StoreId, Email, DisplayName, Role`) | Authenticated + `TenantClaimMatchEndpointFilter` |
| POST | `/api/stores/{slug}/auth/change-password` | تغيير كلمة المرور (`204 No Content` أو `400`) | Authenticated + `TenantClaimMatch` + `IAccountRateLimiter` |
| GET | `/api/stores/{slug}/auth/sessions` | قائمة الجلسات النشطة للمستخدم | Authenticated + `TenantClaimMatchEndpointFilter` |
| POST | `/api/stores/{slug}/auth/sessions/revoke-all` | إبطال جميع جلسات المستخدم | Authenticated + `TenantClaimMatchEndpointFilter` |
| POST | `/api/stores/{slug}/auth/forgot-password` | طلب رابط استعادة كلمة المرور (`202 Accepted` برسالة عامة) | Store resolution + `IAccountRateLimiter` |
| POST | `/api/stores/{slug}/auth/reset-password` | إتمام استعادة كلمة المرور وإبطال الجلسات (`204` / `400`) | Store resolution + `IAccountRateLimiter` |
| POST | `/api/stores/{slug}/auth/confirm-email` | توثيق البريد الإلكتروني بالتوكن (`204` / `400`) | Store resolution + `IAccountRateLimiter` |
| POST | `/api/stores/{slug}/auth/resend-confirmation` | إعادة إرسال توثيق البريد (`202 Accepted` برسالة عامة) | Store resolution + `IAccountRateLimiter` |
| POST | `/api/stores/{slug}/auth/2fa/setup` | بدء تسجيل TOTP (يتطلب `CurrentPassword`) | Authenticated + `TenantClaimMatch` + `IAccountRateLimiter` |
| POST | `/api/stores/{slug}/auth/2fa/enable` | تفعيل TOTP وإصدار رموز الاسترداد | Authenticated + `TenantClaimMatch` + `IAccountRateLimiter` |
| POST | `/api/stores/{slug}/auth/2fa/replace/setup` | بدء استبدال Authenticator (يتطلب Step-up) | Authenticated + `TenantClaimMatch` + `IAccountRateLimiter` |
| POST | `/api/stores/{slug}/auth/2fa/replace/confirm` | تأكيد الاستبدال وإبطال الجلسات القديمة | Authenticated + `TenantClaimMatch` + `IAccountRateLimiter` |
| POST | `/api/stores/{slug}/auth/2fa/disable` | تعطيل TOTP (`204` / `400`) | Authenticated + `TenantClaimMatch` + `IAccountRateLimiter` |
| POST | `/api/stores/{slug}/auth/2fa/recovery-codes` | إعادة توليد رموز الاسترداد | Authenticated + `TenantClaimMatch` + `IAccountRateLimiter` |

---

## 3. Platform API (`/api/platform`)

### 3.1 Platform Authentication (`/api/platform/auth`)

Group metadata: `IdentityScopeType.Platform` و`WithSensitiveNoStoreCacheControl()`.

| Method | Path | الغرض | الحماية |
|---|---|---|---|
| POST | `/api/platform/auth/login` | دخول PlatformAdmin (يدعم MFA أو يفتح جلسة تسجيل MFA عند غيابه) | `IAccountRateLimiter` (`login`) |
| POST | `/api/platform/auth/logout` | إنهاء جلسة PlatformAdmin (`204`) | `PlatformAdminEnrollment` |
| GET | `/api/platform/auth/me` | بيانات PlatformAdmin الحالي (`UserId, Email, DisplayName, Role, MfaEnrolled`) | `PlatformAdminEnrollment` |
| POST | `/api/platform/auth/change-password` | تغيير كلمة المرور (`204` / `400`) | `PlatformAdminEnrollment` + `IAccountRateLimiter` |
| GET | `/api/platform/auth/sessions` | قائمة الجلسات النشطة | `PlatformAdminEnrollment` |
| POST | `/api/platform/auth/sessions/revoke-all` | إبطال جميع الجلسات | `PlatformAdminEnrollment` |
| POST | `/api/platform/auth/forgot-password` | طلب استعادة كلمة المرور (`202 Accepted`) | `IAccountRateLimiter` |
| POST | `/api/platform/auth/reset-password` | إتمام الاستعادة (`204` / `400`) | `IAccountRateLimiter` |
| POST | `/api/platform/auth/confirm-email` | توثيق البريد (`204` / `400`) | `IAccountRateLimiter` |
| POST | `/api/platform/auth/resend-confirmation` | إعادة إرسال توثيق البريد (`202 Accepted`) | `IAccountRateLimiter` |
| POST | `/api/platform/auth/2fa/setup` | بدء تسجيل TOTP الأولي | `PlatformAdminEnrollment` + `IAccountRateLimiter` |
| POST | `/api/platform/auth/2fa/enable` | تفعيل TOTP وإصدار رموز الاسترداد | `PlatformAdminEnrollment` + `IAccountRateLimiter` |
| POST | `/api/platform/auth/2fa/replace/setup` | بدء استبدال Authenticator | `PlatformAdmin` + `IAccountRateLimiter` |
| POST | `/api/platform/auth/2fa/replace/confirm` | تأكيد الاستبدال وإبطال الجلسات القديمة | `PlatformAdmin` + `IAccountRateLimiter` |
| POST | `/api/platform/auth/2fa/disable` | تعطيل TOTP (`204` / `400`) | `PlatformAdmin` + `IAccountRateLimiter` |
| POST | `/api/platform/auth/2fa/recovery-codes` | إعادة توليد رموز الاسترداد | `PlatformAdmin` + `IAccountRateLimiter` |

### 3.2 Platform Administration (`/api/platform`)

| Method | Path | الغرض | الحماية |
|---|---|---|---|
| GET | `/api/platform/overview` | ملخص منصة الإدارة | `PlatformAdmin` |
| GET | `/api/platform/admins` | قائمة مسؤولي المنصة | `PlatformAdmin` |
| POST | `/api/platform/admins/{userId:guid}/roles` | **مُتقاعد نهائياً (`410 Gone`)** — `Cache-Control: no-store`، `code: PLATFORM_SCOPED_ROLES_DISABLED` (`D-03`) | Retired (`PlatformAdmin` is sole platform role) |
| GET | `/api/platform/operations/health` | صحة العمليات والمراقبة | `PlatformAdmin` |
| GET | `/api/platform/audit-logs` | استعراض سجلات التدقيق | `PlatformAdmin` |
| GET | `/api/platform/audit-logs/export` | تصدير سجلات التدقيق بصيغة CSV | `PlatformAdmin` |
| GET | `/api/platform/stores` | قائمة المتاجر | `PlatformAdmin` |
| GET | `/api/platform/stores/{storeId:guid}` | تفاصيل متجر | `PlatformAdmin` |
| GET | `/api/platform/stores/{storeId:guid}/merchants` | قائمة ملاك المتجر | `PlatformAdmin` |
| GET | `/api/platform/stores/{storeId:guid}/invitations` | قائمة دعوات ملاك المتجر | `PlatformAdmin` |
| POST | `/api/platform/stores` | إنشاء متجر (`201 Created`) | `PlatformAdmin` |
| PUT | `/api/platform/stores/{storeId:guid}` | تحديث بيانات متجر | `PlatformAdmin` |
| POST | `/api/platform/stores/{storeId:guid}/approve` | اعتماد أو إعادة تنشيط متجر (`204` / `404`) | `PlatformAdmin` |
| POST | `/api/platform/stores/{storeId:guid}/reactivate` | إعادة تفعيل متجر معلق | `PlatformAdmin` |
| POST | `/api/platform/stores/{storeId:guid}/reject` | رفض متجر `PendingApproval` (`204` / `404`) | `PlatformAdmin` |
| POST | `/api/platform/stores/{storeId:guid}/suspend` | تعليق متجر `Active` (`204` / `404`) | `PlatformAdmin` |
| POST | `/api/platform/stores/{storeId:guid}/merchants/{userId:guid}/deactivate` | تعطيل مالك متجر ضمن نطاق المتجر | `PlatformAdmin` |
| POST | `/api/platform/stores/{storeId:guid}/merchants/{userId:guid}/reactivate` | إعادة تفعيل مالك متجر ضمن نطاق المتجر | `PlatformAdmin` |
| POST | `/api/platform/stores/{storeId:guid}/invitations` | إنشاء دعوة لمالك متجر جديد | `PlatformAdmin` |
| POST | `/api/platform/stores/{storeId:guid}/invitations/{invitationId:guid}/resend` | إعادة إرسال دعوة مالك متجر | `PlatformAdmin` |
| POST | `/api/platform/stores/{storeId:guid}/invitations/{invitationId:guid}/revoke` | إلغاء دعوة مالك متجر | `PlatformAdmin` |
| POST | `/api/platform/stores/{storeId:guid}/merchant-owner` | **مُتقاعد في جميع البيئات (`410 Gone`)** — `Cache-Control: no-store`، `code: LEGACY_DIRECT_OWNER_CREATION_DISABLED`. البديل المعتمد هو مسار دعوات `MerchantOwner` (`/api/platform/stores/{storeId:guid}/invitations` أو `/api/stores/{slug}/merchant/owner-invitations`) | Retired (`ADR-021 D-05`) |
| POST | `/api/platform/users/{userId:guid}/deactivate` | تعطيل حساب مستخدم وإبطال جلساته (`204` / `404`) | `PlatformAdmin` |

---

## 4. Merchant API (`/api/stores/{slug}/merchant`)

يتطلب `MerchantOwner` ثم `StoreResolutionEndpointFilter` و`TenantClaimMatchEndpointFilter` مع `WithSensitiveNoStoreCacheControl()`.

| Method | Suffix | الغرض | الاستجابة / الملاحظات |
|---|---|---|---|
| PUT | `/branding` | تحديث اسم/شعار/لون/بريد/هاتف المتجر | `204` / `404` |
| PUT | `/addresses` | تحديث `PublicAddress` و`FulfillmentAddress` | `204` / `404` |
| PUT | `/fulfillment-options` | تحديث `DeliveryEnabled` و`PickupEnabled` | `204` / `404` |
| GET | `/delivery-zones` | قائمة مناطق التوصيل للمتجر | `200 OK` |
| GET | `/delivery-zones/{zoneId:guid}` | تفاصيل منطقة توصيل | `200 OK` / `404` |
| POST | `/delivery-zones` | إنشاء منطقة توصيل | `201 Created` |
| PUT | `/delivery-zones/{zoneId:guid}` | تعديل منطقة توصيل | `200 OK` / `404` |
| GET | `/categories` | قائمة الفئات للمتجر | `200 OK` |
| GET | `/categories/{categoryId:guid}` | تفاصيل فئة | `200 OK` / `404` |
| POST | `/categories` | إنشاء فئة | `201 Created` |
| PUT | `/categories/{categoryId:guid}` | تحديث فئة | `200 OK` / `404` |
| GET | `/products` | قائمة منتجات المتجر (`?status=&page=&pageSize=`) | `200 OK` (default `page=1`, `pageSize=20`) |
| GET | `/products/{productId:guid}` | تفاصيل منتج للتاجر | `200 OK` / `404` |
| POST | `/products` | إنشاء منتج ومخزون أولي | `201 Created` |
| PUT | `/products/{productId:guid}` | تحديث بيانات المنتج | `200 OK` / `404` |
| POST | `/products/{productId:guid}/publish` | نشر منتج | `204` / `404` |
| POST | `/products/{productId:guid}/archive` | أرشفة منتج | `204` / `404` |
| POST | `/products/{productId:guid}/move-to-draft` | إعادة منتج إلى مسودة (`Draft`) | `204` / `404` |
| PUT | `/products/{productId:guid}/inventory` | تعديل `OnHand` لمنتج بسيط (يدعم `If-Match`) | `204` / `404` / `400` / `409` |
| PUT | `/products/{productId:guid}/variants` | حفظ خيارات ومتغيرات المنتج وتحويل بسيط↔متغيرات (يتطلب `If-Match`) | `200 OK` + `ETag` / `400` / `404` / `409` / `412` |
| PUT | `/products/{productId:guid}/variants/{variantId:guid}/inventory` | تعديل `OnHand` لمتغير محدد (يتطلب `If-Match`) | `204` + `ETag` / `400` / `404` / `409` / `412` |
| GET | `/inventory/movements` | سجل حركات المخزون والتسويات (يشمل `VariantId`/`VariantSku`/`VariantSummary`) | `200 OK` |
| POST | `/products/{productId:guid}/images` | إضافة صورة منتج | `201 Created` / `404` |
| DELETE | `/products/{productId:guid}/images/{imageId:guid}` | حذف صورة منتج | `204` / `404` |
| GET | `/orders` | قائمة طلبات المتجر (`?page=&pageSize=`) | `200 OK` (default `page=1`, `pageSize=20`) |
| GET | `/orders/{orderId:guid}` | تفاصيل طلب مع `FulfillmentAttempts` و`ETag` | `200 OK` / `404` |
| POST | `/orders/{orderId:guid}/confirm` | تأكيد طلب (يتطلب `If-Match`) | `200 OK` + `ETag` / `404` |
| POST | `/orders/{orderId:guid}/reject` | رفض طلب مع `Reason` (يتطلب `If-Match`) | `200 OK` + `ETag` / `400` / `404` |
| POST | `/orders/{orderId:guid}/fulfillment` | دفع `FulfillmentStatus` (بما فيه `Failed` مع `FailureReasonCode`) | `200 OK` + `ETag` / `400` / `404` |
| PUT | `/orders/{orderId:guid}/delivery/destination` | تحديث وجهة التوصيل بعد الفشل (يتطلب `If-Match`) | `200 OK` + `ETag` / `400` / `404` |
| POST | `/orders/{orderId:guid}/delivery/correction` | تسجيل معالجة تصحيح التوصيل (`ResolutionNote`) | `200 OK` + `ETag` / `400` / `404` |
| POST | `/orders/{orderId:guid}/delivery/retry` | إعادة جدولة محاولة توصيل (`Idempotency-Key` + `If-Match` + `Note` اختياري حتى `500` حرفاً) | `200 OK` + `ETag` / `400` / `404` |
| POST | `/orders/{orderId:guid}/cancel` | إلغاء طلب من التاجر مع `Reason` (يتطلب `If-Match`) | `200 OK` + `ETag` / `400` / `404` |
| POST | `/orders/{orderId:guid}/inventory-disposition/resolve` | تسوية تصرف المخزون لعناصر محاولة توصيل (`FulfillmentAttemptId`) | `200 OK` + `ETag` / `400` / `404` |
| POST | `/orders/{orderId:guid}/collect-payment` | تحصيل COD وإكمال الطلب (يتطلب `If-Match`) | `200 OK` + `ETag` / `404` |

### عقد طلب `POST /api/stores/{slug}/merchant/orders/{orderId}/delivery/retry`

- **الترويسات المطلوبة:** `Idempotency-Key` (إلزامي، بحد أقصى `128` حرفاً بعد `Trim`) و`If-Match` للطلب الجديد (`ETag`).
- **جسم الطلب الاختياري (JSON):** `{ "note": string? }` حيث يمثل `Note` بيانات وصفية لهوية الطلب (`Idempotency Metadata`) فقط وليس ملاحظة أعمال أو تدقيق.
- **التطبيع وحد الطول:** يُطبَّع `Note` عبر `Trim()` مع تكافؤ `null` و`""` والفراغات فقط (`string.Empty`)، والحد الأقصى للطول المطبَّع هو **`500` حرفاً** (`400 validation_error` على الحقل `Note` عند التجاوز قبل استدعاء خدمة الطلبات).
- **البصمة وعدم الحفظ:** يدخل `Note` المطبَّع ضمن بصمة `SHA-256` (`RetryRequestHash`) في `FulfillmentAttempts` ولا يُحفظ نصه الخام في `FulfillmentAttempts` ولا يُعرض في استجابات DTOs.
- **سلوك الإعادة والتعارض:** نفس `Idempotency-Key` مع نفس `Note` المطبَّع يُعيد نتيجة المحاولة السابقة (`200 OK`، مع فحص الإعادة قبل `If-Match`)، ونفس المفتاح مع `Note` مطبَّع مختلف يرجع `422 order_retry_payload_mismatch`.

---

## 5. Customer Commerce API (`/api/stores/{slug}`)

يتطلب `Customer` ثم `StoreResolutionEndpointFilter` و`TenantClaimMatchEndpointFilter` مع `WithSensitiveNoStoreCacheControl()`.

| Method | Path | الغرض | الاستجابة / الملاحظات |
|---|---|---|---|
| GET | `/cart` | قراءة السلة وإرجاع `Version` و`ETag` | `200 OK` |
| PUT | `/cart/items` | إضافة/تعديل كمية منتج أو متغير (`ProductId`, `Quantity > 0`, `VariantId?`، يدعم `If-Match`) | `200 OK` + `ETag` / `400` / `404` / `409` / `412` |
| POST | `/cart/items/add` | إضافة كمية مع عدم تكرار العملية (`Idempotency-Key`، `CartAddOperations`، يدعم `VariantId?`) | `200 OK` + `ETag` / `400` / `404` / `409` |
| DELETE | `/cart/items/{productId:guid}` | حذف منتج أو متغير من السلة (`?variantId=`، يدعم `If-Match`) | `200 OK` + `ETag` / `400` / `409` / `412` |
| DELETE | `/cart` | إفراغ السلة (يدعم `If-Match`) | `204 No Content` / `409` / `412` |
| POST | `/checkout` | تنفيذ Checkout مع header `Idempotency-Key` | `201 Created` / `200 OK` (Replay) / `400` / `409` / `422` |
| POST | `/checkout/resolve` | استعلام/حسم نتيجة Checkout سابق بمفتاح Idempotency | `200 OK` / `404` / `409` |
| GET | `/orders` | قائمة طلبات Customer الحالي (`?page=&pageSize=`) | `200 OK` (default `page=1`, `pageSize=20`) |
| GET | `/orders/{orderId:guid}` | تفاصيل طلب يملكه Customer الحالي | `200 OK` / `404` |
| POST | `/orders/{orderId:guid}/cancel` | إلغاء طلب `Pending` يملكه Customer (يدعم `If-Match`) | `200 OK` / `400` / `404` |
| GET | `/saved-products/` | قائمة المنتجات المحفوظة للعميل | `200 OK` |
| PUT | `/saved-products/{productId:guid}` | حفظ منتج في المفضلة | `200 OK` / `404` |
| POST | `/saved-products/merge` | دمج منتجات محفوظة محلياً عند تسجيل الدخول | `200 OK` |
| DELETE | `/saved-products/{productId:guid}` | إزالة منتج من المحفوظات | `200 OK` |
| DELETE | `/saved-products/` | تفريغ المنتجات المحفوظة | `204 No Content` |

---

## 6. Email Webhook & Host Endpoints (`EmailWebhookEndpoints`, `ProductHostExtensions`)

| Method | Path | الغرض | الحماية |
|---|---|---|---|
| POST | `/api/webhooks/email/brevo` | استقبال أحداث ارتداد/حظر البريد (`hard_bounce`, `spam`, `blocked`, `unsubscribed`) | `Authorization: Bearer <BrevoWebhookSecret>` (`FixedTimeEquals`) + `NoStore` |
| GET/HEAD | `/health/live` | فحص بقاء العملية فقط (`Predicate = _ => false`) | عام (معفى من `GlobalLimiter`) |
| GET/HEAD | `/health/ready` | فحص الجاهزية (`database`, `email_outbox`, `redis_rate_limiter`) | عام (محدود بـ IP) |
| GET/HEAD | `/health/ready/details` | تفاصيل فحص الجاهزية بصيغة JSON | `PlatformAdmin` + `NoStore` |
| GET | `/openapi/v1.json` | مستند OpenAPI | `Development` فقط |

> **ملاحظة:** تغطي مجموعة `MerchantEndpoints` (`/api/stores/{slug}/merchant`, 87 نقطة نهاية) أيضاً مسارات: `GET /settings`, `PUT /badge-policy`, `GET/PUT /inventory-policy`, `GET /overview/summary`, `GET/POST /customers/*`, `GET/POST/PUT/DELETE /brands/*`, `POST /products/bulk-state`, `POST /products/export`, `PUT /products/{id}/variants*`, `GET /inventory/movements`, `POST /orders/search`, `/orders/saved-views/*`, `GET /orders/{id}/history`, `/notifications/*`, `/reports/{sales|orders|inventory}`, `/finance/*`, `/returns/*`, و`/stock-counts/*`، وجميعها محمية بسياسة `MerchantOwner` (مع MFA إلزامي خارج `Development`) و`StoreResolutionEndpointFilter` و`TenantClaimMatchEndpointFilter`. كما تغطي `AuthEndpoints` مسارات `/api/stores/{slug}/merchant/auth/accept-invitation` و`/mfa/challenge`, `/mfa/enroll/*`, `/mfa/verify`, `/mfa/cancel`.
