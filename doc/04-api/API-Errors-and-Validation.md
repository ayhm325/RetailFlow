# الأخطاء والتحقق في API (Errors & Validation)

> [!NOTE]
> **الحالة الموثقة:** Current / Implemented — مستخرج من `RetailFlowExceptionHandler.cs`, `ProductHostExtensions.cs`, وEndpoint handlers  
> **تاريخ المصالحة:** `2026-12-22` | **المرجع الحالي:** `main` @ `0bab05785b023bc61ba203d3b2c6788e58c42a73`

---

> **مرجع التمييز:** لا تخلط بين انتهاء سجل المطالبة المؤقت `CheckoutRequest` وبين هوية Checkout المكتمل. `ADR-014` يجعل اكتمال الطلب دائماً على `Orders`؛ مدة 24 ساعة تخص المطالبات غير المكتملة فقط.

## 1. خريطة رموز HTTP وأكواد الأخطاء (`RetailFlowExceptionHandler` & Endpoints)

| HTTP Status | `code` (في ProblemDetails) | المصدر / السبب الفعلي في الكود |
|---|---|---|
| `200` | — | نجاح قراءة، Replay لـ Checkout، أو `/auth/register` (استجابة عامة غير كاشفة دون جلسة) |
| `201` | — | إنشاء Store / MerchantOwner / DeliveryZone / Category / Product / ProductImage / Order (Checkout) |
| `202` | — | `forgot-password` و`resend-confirmation` (استجابة غير متزامنة غير كاشفة) |
| `204` | — | نجاح update/delete/action بدون body |
| `400` | `validation_error` / `bad_request` / `checkout_validation_failed` | فشل التحقق في Endpoint (`ValidationProblem`) أو `ArgumentException` عام (تفصيله ثابت ومعقّم ولا يعكس `Exception.Message`) أو `IdentityOperationException` / `StoreOperationException` (غير conflict) أو `BadHttpRequestException` |
| `401` | `session_renewal_rejected` (أو ProblemDetails من `MapFailedSignIn`) | بيانات دخول غير صحيحة، متطلب 2FA (`RequiresTwoFactor`)، مستخدم غير مصادق، أو رفض تجديد الجلسة (مع حذف كوكي الجلسة) |
| `403` | — | فشل Authorization policy أو `TenantClaimMatchEndpointFilter` |
| `404` | `product_unavailable` (في السلة) | متجر غير نشط/غير موجود، مورد لا يخص المتجر، أو منتج غير متاح في السلة |
| `409` | `order_state_conflict`, `order_concurrency_conflict`, `inventory_reservation_conflict`, `inventory_concurrency_conflict`, `cart_concurrency_conflict`, `checkout_concurrent_in_flight`, `checkout_concurrency_conflict`, `session_renewal_conflict`, `identity_conflict`, `store_conflict`, `concurrency_conflict`, `unique_constraint_conflict` | تعارض حالة الطلب، تعارض تزامن (`RowVersion` / `DbUpdateConcurrencyException`)، مخزون محجوز أقل من `OnHand`، تضارب مفتاح فريد SQL (`2601`/`2627`)، أو وجود جلسة نشطة عند التسجيل/الدخول |
| `412` | `cart_concurrency_conflict`, `order_precondition_failed` | عدم تطابق `If-Match` على Cart أو Order (أو تعارض `OrderPreconditionException` مع `IsMissingPrecondition = false`) |
| `413` | `payload_too_large` | تجاوز حد حجم الطلب (`DefaultMaxRequestBodyBytes = 1,048,576` bytes / 1 MiB) |
| `422` | `checkout_payload_mismatch`, `checkout_business_rule_failed`, `order_retry_payload_mismatch`, `idempotency_payload_mismatch` | إعادة استخدام `Idempotency-Key` بحمولة مختلفة في Checkout أو إعادة محاولة التوصيل أو عمليات COD adjustment/refund |
| `428` | `precondition_required` | غياب ترويسة `If-Match` المطلوبة لعمليات دورة حياة الطلب (`OrderPreconditionException` مع `IsMissingPrecondition = true`) |
| `429` | `rate_limit_exceeded` (مع header `Retry-After` عند توفره) | تجاوز حد المعدل في `RateLimiter` أو `IAccountRateLimiter` (`RateLimitExceededException`) |
| `499` | — | إلغاء الطلب من العميل (`OperationCanceledException` عندما `HttpContext.RequestAborted.IsCancellationRequested == true`) |
| `500` | `internal_server_error` | خطأ داخلي غير متوقع معقم عبر `RetailFlowExceptionHandler` دون كشف stack trace أو تفاصيل SQL |
| `503` | `rate_limit_unavailable` (مع `Retry-After: 5`), `password_screening_unavailable` (مع `Retry-After: 30`), `service_unavailable` | تعذر خدمة Rate Limiting (`RateLimitServiceUnavailableException`)، أو فتح HIBP circuit مع بقاء فحص كلمات المرور fail-closed، أو أعطال SQL/Timeout المؤقتة (`-2, 53, 4060, 10928, 10929, 40197, 40501, 40613`) أو فشل `/health/ready` |

---

## 2. بنية RFC 9457 Problem Details

تُنتَج الاستجابات عبر `RetailFlowExceptionHandler` و`TypedResults.Problem` / `TypedResults.ValidationProblem` بالحقول القياسية:
- `type`: `"about:blank"`
- `status`: رمز HTTP
- `title`: عنوان ثابت غير كاشف للتفاصيل الحساسة
- `detail`: وصف آمن للخطأ
- `instance`: مسار الطلب (`HttpContext.Request.Path`)
- `extensions.code`: كود الخطأ الآلي (مثل `order_state_conflict`, `rate_limit_unavailable`)
- `extensions.traceId`: `Activity.Current?.Id ?? httpContext.TraceIdentifier`

---

## 3. قواعد التحقق الرئيسية (Validation Boundaries)

- **Catalog Query:** `page >= 1`، `pageSize` بين `1` و`50`، `search <= 100` حرفاً، `sort` من القائمة المسموحة (`newest`, `price_asc`, `price_desc`, `name_asc`, `name_desc`).
- **Cart:** `Quantity > 0` (`400 validation_error`)؛ المنتج غير المنشور أو من متجر آخر يرجع `404 product_unavailable`؛ `If-Match` يضبط التزامن التفاؤلي (`412` / `409 cart_concurrency_conflict`).
- **Checkout:** يتطلب header `Idempotency-Key` (بحد أقصى `128` حرفاً). مدة الـ Processing Lease هي `60s`، واحتفاظ مطالبات `CheckoutRequests` غير المكتملة `24h` مع مهلة استرداد `5m`. أما نجاح Checkout فلا تنتهي هويته بعد 24 ساعة: يحتفظ `Orders` بـ `CheckoutIdempotencyKey` و`CheckoutRequestHash` مع unique index دائم، ويُعاد نفس الطلب عند إعادة استخدام المفتاح بنفس الحمولة؛ اختلاف الحمولة يعيد `422 checkout_payload_mismatch` وفق `ADR-014`.
- **Merchant Order Lifecycle:**
  - `If-Match` إلزامي لعمليات التعديل (`428 precondition_required` عند الغياب، `412 order_precondition_failed` عند الاختلاف).
  - `Reject` و`Cancel`: يتطلبان `Reason` غير فارغ وبحد أقصى `500` حرف (`400 validation_error`).
  - `AdvanceFulfillment` إلى `Failed`: يتطلب `FailureReasonCode` معرفاً ضمن `DeliveryFailureReasonCode` و`FailureNote <= 500`.
  - `UpdateDeliveryDestination`: يتطلب `DeliveryZoneId` غير فارغ و`DeliveryAddress <= 500`.
  - `ResolveDeliveryCorrection`: يتطلب `ResolutionNote` غير فارغ و`<= 500`.
  - `RetryDelivery`: يتطلب header `Idempotency-Key` (`<= 128`)؛ اختلاف الحمولة يرجع `422 order_retry_payload_mismatch`.
  - `ResolveInventoryDisposition`: يتطلب `FulfillmentAttemptId` وقائمة `Items` غير فارغة بمعرفات `OrderItemId` فريدة وتصرفاً من `{Restockable, Damaged, Lost}`.
- **Customer Order Cancel:** `Reason <= 500` حرفاً (`400 validation_error`).


## 5. Frontend transport resilience

The shared `apiRequest` / `apiRequestBlob` transport enforces first-party `/api/` paths, `credentials: 'same-origin'`, unsafe-method CSRF headers, the registered `401` handler, RFC 9457 ProblemDetails normalization, and a bounded default timeout of 30 seconds (overridable per request within 1..300000ms). `ApiError.retryAfterSeconds` parses `Retry-After` as delta-seconds or HTTP-date per RFC 9110. Caller-provided `AbortSignal` remains authoritative and is not converted into a timeout.

The client intentionally does **not** retry automatically. In particular, POST/PUT/PATCH/DELETE must not be replayed without an explicit idempotency contract. Blob downloads use `apiRequestBlob` and therefore share the same transport and security contract as JSON requests.
