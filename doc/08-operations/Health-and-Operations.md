# الصحة والتشغيل والمراقبة

**آخر تحديث:** `2026-12-09` | **المصدر:** `RetailFlow-Audit.zip` (بلا `.git`؛ الفرع وHEAD غير معروفين)

> هذا التحديث مبني على مصدر ZIP؛ لا يثبت تهيئة Load Balancer أو Kubernetes/Container Probes الفعلية.

## 1. Health Endpoints (`ProductHostExtensions.cs`)

| Endpoint | ما يفحصه | رمز الاستجابة | Authentication |
|---|---|---|---|
| `/health/live` | العملية نفسها (`Predicate = _ => false`) ولا يفحص SQL أو Outbox أو Redis | `200`؛ `503` فقط إذا تعذر تشغيل endpoint نفسه | عام؛ مستثنى من limiter لأجل liveness |
| `/health/ready` | الفحوصات الموسومة `ready` (`database` و`email_outbox` و`redis_rate_limiter`) | `200` (`Healthy`/`Degraded`)، `503` (`Unhealthy`)، نص status فقط | عام؛ محدود افتراضياً بـ `30/60s` لكل IP ولكل instance |
| `/health/ready/details` | نفس فحوصات `ready` مع JSON تفصيلي (`status`, `totalDurationMs`, `checks[]`, `description`, `data`) | `200` (`Healthy`/`Degraded`)، `503` (`Unhealthy`) | `PlatformAdmin` policy؛ MFA مطلوبة خارج Development |

- **`DatabaseReadinessHealthCheck` (`database`, `failureStatus: Unhealthy`, timeout `5s`):** يتحقق من `Database.CanConnectAsync` (يعيد `Unhealthy` عند الفشل)، وإذا كان المزود SQL Server يفحص `Database.GetPendingMigrationsAsync` ويعيد `Degraded` مع `pendingMigrationsCount` عند وجود migrations معلقة.
- **`EmailOutboxHealthCheck` (`email_outbox`, `failureStatus: Degraded`, timeout `5s`):** يفحص `EmailOutboxMessages` ويعيد `Degraded` (مع `stalePendingCount` و`deadLetterCount`) إذا وُجدت رسائل `Pending` أقدم من `15` دقيقة أو رسائل `DeadLettered`.
- **`RedisRateLimiterHealthCheck` (`redis_rate_limiter`, `failureStatus: Unhealthy`, timeout `5s`):** في `Development` عند تفعيل `InMemoryAccountRateLimiter` يعيد `Healthy`؛ أما خارج `Development` (أو عند تفعيل Redis) فيتحقق من `IsConnected` وينفذ `PING` محدود المهلة، ويعيد `Unhealthy` (`503`) عند الانقطاع أو الفشل أو انتهاء المهلة دون كشف سلسلة الاتصال.

## 2. مخطط الصحة والمراقبة والتدقيق

**حدود النشر:** استخدم `/health/live` فقط لفحص حياة العملية؛ استخدم `/health/ready` لفحص readiness الخارجي الذي لا يحتاج تفاصيل؛ لا تستخدم `/health/ready/details` كمسبار غير مصادق عليه. التفاصيل تتطلب جلسة PlatformAdmin مستوفية MFA. Rate limit الحالي داخل كل process وليس مشتركاً بين replicas.

```mermaid
flowchart LR
    Req["Incoming HTTP Request"] --> Corr["CorrelationIdMiddleware (X-Correlation-ID + Logger Scope: CorrelationId, TraceId)"]
    Corr --> Pipeline["Product Host Pipeline & Endpoints"]

    Pipeline --> Live["/health/live (Process Liveness)"]
    Pipeline --> Ready["/health/ready & /health/ready/details"]
    Ready --> DB["DatabaseReadinessHealthCheck (CanConnect + PendingMigrations)"]
    Ready --> Outbox["EmailOutboxHealthCheck (StalePending > 15m / DeadLettered)"]
    Ready --> Redis["RedisRateLimiterHealthCheck (IsConnected + Bounded PING)"]

    Pipeline --> Audit["Structured Audit Loggers"]
    Audit --> AM["RetailFlow.Audit.Merchant (MerchantEndpoints)"]
    Audit --> AS["RetailFlow.Audit.Security (RateLimit, CSRF, TenantBoundary)"]
    Audit --> AA["RetailFlow.Audit.Auth & RetailFlow.Audit.Platform"]
    Audit --> Tel["RetailFlowTelemetry (ActivitySource: RetailFlow.Api, Meter: RetailFlow.Security)"]
```

## 3. Correlation, Telemetry & Audit Logging

- **`CorrelationIdMiddleware`:** يقرأ `X-Correlation-ID` من الطلب ويتحقق من سلامته (طول أقصى `128` ومحارف مسموحة فقط)، أو يولد معرّفاً من `Activity.Current?.Id ?? context.TraceIdentifier`، ويعيد الترويسة في الاستجابة، ويضيف `CorrelationId` و`TraceId` إلى `ILogger.BeginScope`.
- **Logging:** `src/RetailFlow.Api/appsettings.json` يحدد `Default=Information` و`Microsoft.AspNetCore=Warning`.
- **فئات التدقيق المهيكلة الموثقة في الكود:**
  - `RetailFlow.Audit.Merchant` (`MerchantEndpoints.cs`: عمليات العلامة التجارية، العناوين، خيارات التوصيل، المناطق، التصنيفات، المنتجات، المخزون، التوصيل، إلغاء الطلبات، وحلول التسليم الفاشل).
  - `RetailFlow.Audit.Security` (`ProductHostExtensions.cs`, `MerchantEndpoints.cs`: `RateLimitExceeded`, `CsrfValidationFailed`, `TenantBoundaryViolation`).
  - `RetailFlow.Audit.Auth`، `RetailFlow.Audit.Platform`، `SqlSessionTicketStore`، `DataProtectionSetup`، و`RedisAccountRateLimiter` (`DistributedRateLimiterUnavailable`).
- **Telemetry:** `RetailFlowTelemetry` (`src/RetailFlow.Api/Hosting/RetailFlowTelemetry.cs`) يوفر `ActivitySource("RetailFlow.Api")` و`Meter("RetailFlow.Security")` مع إخفاء الحقول الحساسة عبر `RedactValue`، لكن لا يوجد OTLP exporter مضاف بعد (`GAP-015`).

## 4. ما يجب قياسه قبل Production

- Request rate, error rate, p50/p95/p99 latency حسب endpoint.
- SQL connection failures, query duration, deadlocks, lock waits، و`pendingMigrationsCount`.
- Redis availability و`DistributedRateLimiterUnavailable` events.
- Email Outbox lag (`stalePendingCount` و`deadLetterCount`).
- Checkout conflict/replay/failure rates وinventory concurrency exceptions.
- Active/expired `SessionTickets` وstorage growth.
- Failed login، rate-limit events، و`401`/`403` و`TenantBoundaryViolation`.
- Background reservation release lag (`MaintenanceBackgroundService`).

## 5. Data Operations

- جدولة backups واختبار restores دورياً (`GAP-011`).
- تحديد RPO/RTO مع مالك المنتج والتشغيل.
- وضع retention/cleanup policy لـ `CheckoutRequests` و`SessionTickets` و`OrderStatusHistories`.
- **Email Outbox Retention (`F06-OPS-01`, `ADR-009`):** `EmailOutboxRetentionBackgroundService` يشغّل `EmailOutboxRetentionProcessor` مرة عند بدء التشغيل ثم كل 24 ساعة عبر `TimeProvider` وقفل `sys.sp_getapplock` (`RetailFlow:EmailOutbox:Retention`) لحذف الصفوف النهائية دائماً دون أرشفة: `Completed` و`Cancelled` بعد 30 يوماً، و`DeadLettered` بعد 90 يوماً من `TerminalAtUtc` (حد أقصى `500` صف/دفعة × `10` دفعات = `5,000` صف/دورة)؛ ولا تُحذف صفوف `Pending`/`Processing` مطلقاً.

## 6. Incident Triage

1. تحقق من `/health/live` و`/health/ready` كمسبارين عامين. عند الحاجة لتشخيص `database` و`email_outbox` استخدم `/health/ready/details` من قناة إدارية محمية وبجلسة PlatformAdmin مستوفية MFA؛ لا تعرض جلسة الإدارة على نظام المراقبة الآلي.
2. راجع `X-Correlation-ID` و`TraceId` و`RetailFlow.Audit.*` logs وتوافر SQL Server وRedis.
3. افحص آخر deploy وحالة EF Core migrations.
4. عند checkout incidents، لا تحذف Idempotency rows أو reservations يدوياً قبل حفظ الحالة والتحقق من order/inventory consistency.
5. عند session issue، لا تحذف `SessionTickets` بالجملة دون تقييم أثر logout على المستخدمين.
