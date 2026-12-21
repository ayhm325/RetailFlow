# دليل الاستجابة للحوادث الأمنية (Incident Response Runbook)

**المرجع:** `R-09` / `GAP-015` — RetailFlow Security Operations  
**الحالة:** Active Operational Runbook (يتطلب ربط OTLP/SIEM وتجربة Tabletop في بيئة الإنتاج قبل الإطلاق)

## 1. الاكتشاف والمؤشرات (Detection Signals)

| الإشارة | المصدر في الكود | الإجراء الفوري |
|---|---|---|
| ارتفاع `retailflow.auth.failures` أو `Audit: RateLimitExceeded` | `RetailFlowTelemetry.AuthFailures` / `RetailFlow.Audit.Security` | فحص مصدر IP (عبر Proxy الموثوق)، التحقق من Account Lockout، ومراجعة حظر WAF |
| ارتفاع `retailflow.tenant.violations` | `RetailFlowTelemetry.TenantBoundaryViolations` / `TenantClaimMatchEndpointFilter` | التحقق من `ActorId` و`StoreId` عبر `X-Correlation-ID`؛ تعطيل الحساب فوراً عند الاشتباه باستغلال |
| ارتفاع `retailflow.csrf.rejections` | `RetailFlowTelemetry.CsrfRejections` / `ProductHostExtensions.cs` | التحقق من مصدر `Origin`/`Referer`/`Sec-Fetch-Site`؛ تأكيد عدم وجود XSS أو subdomain takeover |
| `503 rate_limit_unavailable` أو `RedisRateLimiterHealthCheck` Unhealthy | `RedisAccountRateLimiter` / `/health/ready` | فحص اتصال Redis، ACL/TLS، والذاكرة؛ عدم تحويل السلوك إلى fail-open دون موافقة المالك |
| تراكم `DeadLettered` في `dbo.EmailOutboxMessages` | `EmailOutboxProcessor` / `EmailOutboxHealthCheck` | فحص مزود SMTP/TLS، بيانات الاعتماد، وارتداد البريد |

## 2. الاحتواء (Containment)

1. **تعطيل الحساب المخترق فوراً:**
   - عبر `POST /api/platform/users/{userId}/deactivate` (يضبط `IsActive = false` ويحدّث `SecurityStamp`، مما يبطل جميع الجلسات في `RetailFlowCookieEvents.ValidatePrincipal`).
2. **إبطال جلسات المستخدم:**
   - حذف/انتهاء صفوف `dbo.SessionTickets` المرتبطة بـ `UserId`، أو استخدام `POST /api/stores/{slug}/auth/sessions/revoke-all` / `POST /api/platform/auth/sessions/revoke-all`.
3. **حظر المصدر على الطبقة الحدية:**
   - حظر IP/ASN المهاجم في WAF / Reverse Proxy.

## 3. تدوير الأسرار والاسترداد (Credential Rotation & Recovery)

- **شهادة `DataProtection` (`R-01`):** إضافة الشهادة الجديدة مع الإبقاء على القديمة في `DataProtection:PreviousCertificates` لفك الجلسات الصالحة، ثم إزالتها بعد انتهاء نافذة الجلسات.
- **مفاتيح `HMAC` (`RateLimiting:HmacKeyBase64`, `EmailCooldown:FingerprintKeyBase64`):** التدوير عبر KMS/Secret Manager وإعادة تشغيل Instances تباعاً.
- **بيانات اعتماد SQL / Redis / SMTP:** تدويرها في Secret Manager دون كتابتها في `appsettings` أو Git.

## 4. المراجعة القانونية وما بعد الحادث (Post-Incident & PDPL)

- توثيق الخط الزمني بالاعتماد على `X-Correlation-ID` و`traceId` و`RetailFlow.Audit.*`.
- تقييم واجبات الإشعار القانوني (بما يشمل مراجعة قانون حماية البيانات الشخصية الأردني رقم 24 لسنة 2023) بالتنسيق مع المستشار القانوني ومالك المنتج.
- إجراء مراجعة Postmortem وتحديث الاختبارات والضوابط لمنع التكرار.


## 5. Resilience & observability alert response (Phase 4)

The rules in `deploy/monitoring/alert-rules.yaml` are a Prometheus-compatible template only. First confirm that an external evaluator has loaded them, the backend exposes the expected metric names, and notifications are routed. A missing alert is not evidence that a dependency is healthy.

| Alert signal | First checks | Safe response |
|---|---|---|
| `RetailFlowMaintenanceTaskFailures` | Identify the bounded `task` label, correlate logs by trace/correlation ID, inspect SQL/Redis readiness and the affected task's own failure log. | Preserve task isolation; fix the root cause and verify the next scheduled run. Do not disable the whole maintenance worker. |
| `RetailFlowEmailOutboxDeadLettered` / `EmailOutboxProcessingFailures` | Inspect aggregate dead-letter count and safe failure category; inspect SMTP/Brevo TLS, credentials, suppression state and provider status. | Keep dead-letter rows intact for diagnosis. Re-drive only after correcting the cause and following the approved outbox replay procedure; do not clear or bulk-reset leases manually. |
| `RetailFlowHibpCircuitOpen` | Check DNS/TLS, outbound egress, HIBP HTTP status and per-replica circuit metrics. | Keep password screening fail-closed. Wait for the single Half-Open probe or restore upstream reachability; do not bypass screening or retry every incoming password request against an unhealthy provider. |
| `RetailFlowBackupJobFailed`, `RetailFlowBackupChainInvalid`, or `RetailFlowBackupOffsitePending` | Inspect the matching backup type, latest attempt/success timestamps, manifest validation, chain metric and off-site backlog. | If chain/manifest validation is invalid, keep retention deletion blocked; preserve files/manifests and follow the backup restore/chain investigation procedure. Escalate before any manual deletion. |
| `RetailFlowRedisRateLimitUnavailable` / tenant violation spike | Inspect Redis TLS/ACL/connectivity, rate-limit service health, trusted proxy/WAF telemetry and tenant-scoped audit logs. | Preserve fail-closed rate limiting and tenant isolation. Contain suspected abuse at WAF/account level; do not turn off cross-tenant controls to restore availability. |
| Elevated HTTP 5xx | Correlate traces, deployment version, dependency health and endpoint-level error rates. | Roll back only under the existing release/incident process after confirming data/migration compatibility; do not replay non-idempotent writes. |

For every incident, retain the alert labels, evaluation timestamp, deployment SHA, trace/correlation IDs, and sanitized logs. Never copy passwords, cookies, tokens, message contents, recipient addresses, or full HIBP hash values into an alert annotation.
