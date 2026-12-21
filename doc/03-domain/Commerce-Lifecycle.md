# دورة التجارة والطلبات (Commerce Lifecycle)

> [!NOTE]
> **الحالة الموثقة:** Current / Implemented — مستخرج من الكود الفعلي (`Order.cs`, `FulfillmentAttempt.cs`, `CheckoutRequest.cs`, `EmailOutboxProcessor.cs`)  
> **تاريخ المصالحة:** `2026-12-22` | **المرجع الحالي:** `main` @ `ce338fb0049fae4b23415cc2e7b98248319735b8`

---

## 1. مخططات دورة الحياة (State Diagrams)

### 1.1 دورة حالة الطلب (`OrderStatus`)

```mermaid
stateDiagram-v2
  [*] --> Pending : Order.Create() [ReservationTimeout = 24h]
  Pending --> Confirmed : Confirm() [MerchantOwner]
  Pending --> Rejected : Reject() [MerchantOwner + Reason -> Releases Inventory]
  Pending --> Cancelled : CancelByCustomer() [Customer Owner]
  Pending --> Cancelled : CancelByMerchantOrTimeout() [Merchant / Maintenance]
  Confirmed --> Cancelled : CancelByMerchantOrTimeout() [Before Delivered/PickedUp]
  Confirmed --> Completed : CollectCodPayment() [After Delivered or PickedUp]
  Rejected --> [*]
  Cancelled --> [*]
  Completed --> [*]
```

### 1.2 دورة التنفيذ ومحاولات التوصيل (`FulfillmentStatus` & `FulfillmentAttemptStatus`)

```mermaid
stateDiagram-v2
  [*] --> Unfulfilled : Order Created

  state "FulfillmentStatus (Order)" as FS {
    Unfulfilled --> Preparing : AdvanceFulfillment() [Delivery or Pickup]
    Preparing --> OutForDelivery : AdvanceFulfillment() [Delivery]
    Preparing --> ReadyForPickup : AdvanceFulfillment() [Pickup]
    OutForDelivery --> Delivered : AdvanceFulfillment() [Delivery]
    OutForDelivery --> Failed : RecordDeliveryFailure() [Delivery]
    ReadyForPickup --> PickedUp : AdvanceFulfillment() [Pickup]
    Failed --> Preparing : RetryDelivery() [Attempt < 3, Inventory Active, Corrected if needed]
    Unfulfilled --> Cancelled : Reject / Cancel
    Preparing --> Cancelled : CancelByMerchantOrTimeout
    ReadyForPickup --> Cancelled : CancelByMerchantOrTimeout
    OutForDelivery --> Cancelled : CancelByMerchantOrTimeout
    Failed --> Cancelled : CancelByMerchantOrTimeout
  }
```

```mermaid
stateDiagram-v2
  [*] --> Prepared : CreatePrepared() [IsActive = true]
  Prepared --> Dispatched : MarkDispatched(attemptNumber <= 3) [IsActive = true]
  Prepared --> Abandoned : MarkAbandoned() [Order Cancelled while Preparing]
  Dispatched --> Delivered : MarkDelivered() [IsActive = false]
  Dispatched --> Failed : MarkFailed(reasonCode) [IsActive = false, Items -> ReturnPending]
  Dispatched --> Cancelled : MarkCancelled() [Order Cancelled while OutForDelivery, Items -> ReturnPending]
  Delivered --> [*]
  Abandoned --> [*]
  Failed --> [*]
  Cancelled --> [*]
```

> **ملاحظة:** عند فشل المحاولة (`Failed`) أو إلغائها أثناء التوصيل (`Cancelled`)، تنتقل عناصر `FulfillmentAttemptItem` إلى `ReturnDisposition = Pending` ويصبح `OrderItem.ReservationStatus = ReturnPending` إلى أن يسوّيها التاجر عبر `ResolveInventoryDisposition` (`Restockable` أو `Damaged` أو `Lost`).

### 1.3 دورة طلب الدفع الموحد (`CheckoutRequestStatus`)

```mermaid
stateDiagram-v2
  [*] --> InProgress : CheckoutRequest.Claim() [Lease = 60s, non-completed retention = 24h]
  InProgress --> Completed : MarkCompleted(orderId, 201) [same transaction as Order]
  InProgress --> Failed : MarkFailed(statusCode)
  InProgress --> InProgress : Atomic Lease Recovery [expired lease, new ClaimToken]
  Completed --> [*] : transient claim may be deleted only after matching durable Order proof
  Failed --> [*] : reclaim after retention / grace (5m)
```

### 1.4 دورة رسائل البريد الصادرة (`EmailOutboxStatus`)

```mermaid
stateDiagram-v2
  [*] --> Pending : CreatePending() [AttemptCount = 0]
  Pending --> Processing : ClaimBatch() [NextAttemptAtUtc <= Now, AttemptCount < MaxAttempts]
  Processing --> Processing : Re-claim [LeaseExpiresAtUtc <= Now, AttemptCount < MaxAttempts]
  Processing --> Completed : MarkCompleted() [Valid ClaimToken]
  Processing --> Cancelled : MarkCancelled() [Stale SecurityStamp / Unconfirmed / Inactive]
  Processing --> Pending : MarkRetryScheduled() [Transient Failure + Backoff Delay]
  Processing --> DeadLettered : MarkDeadLettered() [Terminal Failure or MaxAttempts Reached]
  Pending --> DeadLettered : SweepExpiredMaxAttempts() [AttemptCount >= MaxAttempts]
  Completed --> [*] : Retention Purge
  Cancelled --> [*] : Retention Purge
  DeadLettered --> [*] : Retention Purge
```

---

## 2. إضافة العناصر إلى السلة (`Cart`)

- العميل مصادق عليه بسياسة `Customer` مع التحقق من تطابق `store_id` claim مع المتجر المحلول.
- يقبل `CartService` المنتج إذا كان في المتجر نفسه، حالته `Published`، وفئته موجودة ومفعّلة (`IsActive`).
- الكمية يجب أن تكون أكبر من صفر (`Quantity > 0`).
- توجد `Cart` واحدة لكل `(StoreId, CustomerId)` و`CartItem` واحد لكل `(StoreId, CartId, ProductId)`، وكلاهما محمي بـ `RowVersion` للتزامن التفاؤلي.
- لا يُحجز المخزون عند تعديل السلة؛ يتم فحص التوافر وحجزه ذرياً عند Checkout.

---

## 3. عملية Checkout ومعالجة Idempotency

1. قراءة `Cart` الحالية وبناء `cartSignature` (`ProductId:Quantity` مرتبة).
2. حساب `SHA-256` `RequestHash` من المتجر والعميل ونمط التنفيذ ومنطقة/عنوان التوصيل ورقم هاتف التواصل و`cartSignature`.
3. إدراج `CheckoutRequest` بحالة `InProgress` مع `ClaimToken` و`LeaseExpiresAtUtc` (`60s`) و`ExpiresAtUtc` (`24h`) في `SaveChangesAsync` أولى. هذه المدة تخص سجل المطالبة المؤقت، لا تمنح صلاحية إعادة استخدام مفتاح Checkout المكتمل.
4. عند تعارض المفتاح الفريد (`UX_CheckoutRequests_StoreId_CustomerId_IdempotencyKey`):
   - قبل أي reclaim، يبحث النظام عن Order مكتمل بنفس `(StoreId, CustomerId, Idempotency-Key)`؛ إذا وجد Hash مطابقاً يعيد الطلب الأصلي، وإذا اختلف Hash يرجع `422 checkout_payload_mismatch`.
   - يُسمح باسترداد المطالبات المنتهية أو الفاشلة فقط عندما لا يوجد Order مكتمل يحمل المفتاح نفسه، مع ClaimToken fencing.
   - إذا كان Lease سارياً في `InProgress`، يُرجع `409 checkout_concurrent_in_flight`.
   - إذا اكتمل مسبقاً (`Completed`)، يُعاد بناء الاستجابة (`Replay`) من الطلب المرتبط.
5. داخل معاملة `ReadCommitted` صريحة:
   - التحقق من أن المتجر `Active` وله `Currency`، والتحقق من `DeliveryZone` المفعّلة عند اختيار `Delivery` أو صلاحية `Pickup` للمتاجر `Physical`.
   - حجز كمية كل منتج عبر `InventoryItem.Reserve`.
   - إنشاء `Order` بحالة `Pending` و`ReservationExpiresAtUtc = CreatedAtUtc + 24h`.
   - إدراج هوية المفتاح وHash الدائمين في `Orders`، وإفراغ `CartItems` وتحويل `CheckoutRequest` إلى `Completed` مع التحقق من `ClaimToken` و`LeaseExpiresAtUtc` ضمن المعاملة نفسها.

---

> **ADR-014 — ضمان Idempotency المكتمل:** يحمل `Orders` مفاتيح `CheckoutIdempotencyKey` و`CheckoutRequestHash` مع unique filtered index على `(StoreId, CustomerId, CheckoutIdempotencyKey)`. إعادة الطلب بالمفتاح والحمولة نفسيهما تعيد Order الأصلي مهما مرّ الوقت أو حُذف سجل `CheckoutRequest` المؤقت. اختلاف الحمولة يعيد `422 checkout_payload_mismatch`. حذف سجل `CheckoutRequest` مكتمل مسموح فقط عند إثبات وجود Order مطابق تماماً. راجع [ADR-014](../02-architecture/adr/ADR-014-Permanent-Completed-Checkout-Idempotency.md).

## 4. تحرير المخزون والتسوية بعد الفشل

- **الرفض أو الإلغاء قبل الشحن (`Unfulfilled` / `Preparing` / `ReadyForPickup`):** يحرر الحجوزات (`ReleaseReservation` -> `OrderItem.ReservationStatus = Released`).
- **الإلغاء أو الفشل أثناء التوصيل (`OutForDelivery` -> `Failed` / `Cancelled`):** تنتقل العناصر إلى `ReturnPending` ولا يُحرَّر المخزون تلقائياً حتى يسوّيها التاجر عبر `ResolveInventoryDisposition`:
  - `Restockable`: يعيد العنصر إلى `Active` (إذا كان الطلب `Confirmed` وقابلاً لإعادة المحاولة) أو `Released` (إذا كان الطلب `Cancelled`).
  - `Damaged` / `Lost`: ينفذ `WriteOffReservation` مع تسجيل `InventoryAdjustment` (`WriteOffDamaged` / `WriteOffLost`) إذا كان الطلب `Cancelled`، أو يُبقيها `ReturnPending` حتى التسوية النهائية.
- **تحصيل الدفع (`CollectCodPayment`):** يثبت الحجز (`CommitReservation` -> `Committed`) ويحول `PaymentStatus = Collected` و`OrderStatus = Completed`.
- **انتهاء مهلة الحجز (24 ساعة):** يقوم `MaintenanceBackgroundService` دورياً كل دقيقة باستدعاء `OrderService.ReleaseExpiredReservationsAsync` لإلغاء الطلبات `Pending` المنتهية وتحرير مخزونها.


## 5. رقم التواصل وتتبع الطلب العام

- يجمع Checkout الجديد `CustomerPhone` ويحفظه مع الطلب نفسه؛ لا يعتمد على أن يكون الهاتف موجوداً في Identity Profile.
- `CustomerPhone` حقل nullable للتوافق مع طلبات/عملاء قدامى، بحد أقصى 24 حرفاً. واجهة Checkout الجديدة تتحقق من وجود 7–15 رقماً.
- Endpoint التتبع العام: `POST /api/stores/{slug}/orders/track`. يتطلب رقم الطلب ورقم الهاتف المطابق لرقم التواصل المخزن على الطلب.
- يتم تطبيع الأرقام إلى أرقام فقط، مع تحويل رقم الأردن المحلي ذي 10 أرقام (`07...`) إلى صيغة `9627...` قبل المقارنة الثابتة الزمن.
- Endpoint يطبق Rate Limiting حسب المتجر وعنوان IP، ويستخدم `Cache-Control: no-store`.
- الاستجابة تعرض رقم الطلب، طريقة التنفيذ، حالات الطلب/التجهيز/الدفع، المجموع، تاريخ الإنشاء، سجل تغير الحالات ومحاولات التوصيل فقط. لا تعرض اسم العميل أو هاتفه أو عنوان التوصيل أو المنتجات.
- دورة `OrderStatus` و`FulfillmentStatus` و`PaymentStatus` ومحاولات التوصيل وCOD لم تتغير.
