# الصحة والتشغيل والمراقبة

**آخر تحديث:** `2026-12-21` | **المصدر:** مراجعة المصدر الحالي على `main` @ `b90f1be` وتغييرات Phase 4 على `feature/phase4-resilience-observability`

> هذا التحديث مبني على مصدر ZIP؛ لا يثبت تهيئة Load Balancer أو Kubernetes/Container Probes الفعلية.

> **Current source pointer:** `main` @ `0bab05785b023bc61ba203d3b2c6788e58c42a73` (`2026-12-22`). This document's runtime/proxy statements were last reconciled against its recorded source branch; this pointer update does not verify a live Load Balancer, reverse proxy, SIEM, or Production health probe. Recheck those items against the deployment commit and actual environment.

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
- **Telemetry:** `RetailFlowTelemetry` (`ActivitySource("RetailFlow.Api")` + `Meter("RetailFlow.Security")`) يوفر قياسات API/security مع `RedactValue`. `ObservabilitySetup` يفعّل OTLP exporters عند ضبط `Observability:OtlpEndpoint`، ويشترك في meters المسجلة. إعداد الإنتاج الحالي يرسل traces/metrics/logs إلى SIEM عبر `otel-collector`; provisioning الحي للوجهة والتحقق منها يبقيان شرطًا تشغيليًا في `GAP-015`. قواعد التنبيه لا تصبح فعّالة لمجرد وجود ملف YAML؛ يلزم evaluator خارجي ومسار إشعار.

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


## 7. Resilience metrics and dependency recovery (Phase 4)

The existing `RetailFlow.Api` ActivitySource and `RetailFlow.Security` Meter remain the API/security telemetry boundary. Infrastructure-owned work publishes from `RetailFlow.Infrastructure`; both meters are subscribed by `ObservabilitySetup`. Keep instrumentation low-cardinality and never attach raw user input, message IDs, tenant identifiers, email addresses, password hashes, tokens, or exception messages as metric dimensions.

| Signal | Instrument | Safe dimensions | Meaning |
|---|---|---|---|
| Maintenance task failures | `retailflow.maintenance.task_failures` | `task` (fixed task name) | A scheduled isolated maintenance task threw and was contained. |
| Email Outbox processing failures | `retailflow.email.outbox.processing_failures` | `stage=preflight\|provider` | Processing attempt failed before or after calling the email provider. |
| Email Outbox dead-letter transitions | `retailflow.email.outbox.dead_lettered` | `reason_class=permanent\|attempt_limit` | A successful transition moved a message into DeadLettered. |
| Email Outbox worker failures | `retailflow.email.outbox.poll_failures`, `retailflow.email.outbox.transition_failures` | none | Poll iteration or durable state transition failed. |
| HIBP health | `retailflow.hibp.lookup_failures`, `retailflow.hibp.circuit_opened`, `retailflow.hibp.circuit_open_rejections` | finite reason classification only | Failed range lookups, opening, and local fail-fast while the circuit is open. |

### HIBP circuit policy

The HIBP circuit breaker is process-local and shared across transient typed-client instances using a singleton state object. The initial policy is **3 consecutive upstream failures**, **30 seconds Open**, and **one Half-Open probe** after the open duration. A successful probe closes the circuit; a failed probe reopens it. A caller-cancelled request is not treated as a provider failure. Password screening remains fail-closed: while the circuit is open the checker returns `ServiceUnavailable` without sending another upstream request, and the API returns `503` with `Retry-After: 30`.

This is not a distributed circuit breaker. Each application replica has its own state; dashboards and alerts must preserve the `service.instance.id` dimension so that per-replica behavior is visible.

### Alert rules and activation boundary

`deploy/monitoring/alert-rules.yaml` is a Prometheus-compatible starting template. The repository's production compose stack forwards OTLP to the configured SIEM and scrapes the backup textfile exporter through the Collector; it does not deploy Prometheus rule evaluation or Alertmanager. Therefore adding the rules file **does not create active alerts or notifications**. An operator must load the file into an external Prometheus-compatible evaluator (or translate it into the SIEM's alert language), verify the exported metric names and units, configure routing/ownership, and run a controlled alert test before treating monitoring as operational.

Do not mark these alert rules as enabled until the live telemetry backend and notification path are proven in Staging.
