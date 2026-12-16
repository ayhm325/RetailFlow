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
