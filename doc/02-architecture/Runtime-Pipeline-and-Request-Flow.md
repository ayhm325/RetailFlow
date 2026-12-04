# خط سير التطبيق والطلب

## Startup

1. `WebApplication.CreateBuilder(args)`.
2. `AddProductHostInfrastructure(configuration, environment)` لتسجيل ProblemDetails و`RetailFlowExceptionHandler` وKestrel `MaxRequestBodySize` (`1_048_576` bytes) وOpenAPI وData Protection وCookie Authentication وSQL `ITicketStore` وAuthorization policies وRateLimiter وHealthChecks (`database`, `email_outbox`) وHostFiltering validation و4 خدمات خلفية (`MaintenanceBackgroundService`, `EmailOutboxBackgroundService`, `EmailOutboxRetentionBackgroundService`, `PlatformBootstrapHostedService`).
3. `AddRetailFlowInfrastructure(configuration, isDevelopment)` لتسجيل `RetailFlowDbContext` والتحقق من connection string، وخيارات البريد و`EmailOutbox`، وIdentity (`RequireConfirmedEmail = true`, `15` min length, `RetailFlowPasswordValidator`, `HibpCompromisedPasswordChecker`)، و`IAccountRateLimiter` (`RedisAccountRateLimiter` في الإنتاج أو عند التفعيل، و`InMemoryAccountRateLimiter` في التطوير افتراضياً)، وخدمات المجال.
4. `Build()` ثم `UseProductHostPipeline()`.
5. Mapping endpoints للمجالات والـ health/OpenAPI/SPA fallback.

## Middleware pipeline كما يرتبه الكود (`ProductHostExtensions.UseProductHostPipeline`)

```text
Forwarded Headers (UseForwardedHeaders)
  → Exception Handler (UseExceptionHandler -> RetailFlowExceptionHandler)
  → CorrelationIdMiddleware (X-Correlation-ID + Logger Scope)
  → StatusCodePages (ProblemDetails for /api/*)
  → Bounded Request Body Size (1 MiB -> 413 Payload Too Large / BoundedRequestBodyStream)
  → (Non-Development) HSTS (UseHsts)
  → HTTPS Redirection (UseHttpsRedirection)
  → Security Response Headers (nosniff, DENY, CSP, COOP, CORP, Referrer/Permissions)
  → Routing (UseRouting)
  → Sensitive Response No-Store (UseSensitiveResponseNoStore)
  → Rate Limiter (UseRateLimiter)
  → RetailFlowIdentityScopeMiddleware
  → Authentication (Cookie + SqlSessionTicketStore + RetailFlowCookieEvents)
  → CSRF Protection (X-CSRF: 1 + IsSameOriginIfPresent for authenticated unsafe methods)
  → Authorization (UseAuthorization)
  → Default Files / Static Files (UseDefaultFiles, UseStaticFiles)
  → Endpoint execution / SPA fallback (MapProductHostEndpoints)
```

يجب الرجوع للكود عند تغيير ترتيب الـ middleware؛ الترتيب جزء من السلوك الأمني.

## Store-scoped request

1. الطلب يأتي بمسار يحتوي `{slug}`.
2. `StoreResolutionEndpointFilter` يقرأ slug وينادي `IStoreDirectoryResolver`.
3. `StoreDirectoryResolver` يطابق slug بعد lower-case trim، ويقبل Store في حالة Active فقط مع Settings وCurrency موجودتين.
4. يتم وضع `StoreRequestContext` في `IStoreRequestContextAccessor` scoped lifetime.
5. Service يستخدم `StoreId` المستخرج من السياق، ويضيف tenant filters في استعلاماته.
6. Endpoints الخاصة بالعميل/التاجر تضيف أيضاً `TenantClaimMatchEndpointFilter` لمقارنة `store_id` claim مع store الحالي.

## ملاحظة أمنية

لا يكفي وجود slug في URL كحدّ أمني. يجب أن يستمر كل query/mutation باستخدام StoreId المقيد، وأن تُختبر محاولات استخدام ID من متجر آخر. توجد اختبارات BOLA/cross-store في `OwaspApiSecurityIntegrationTests` و`PublicStoreCatalogIntegrationTests`.

## Authentication request

- المستخدم يدخل عبر `/api/stores/{slug}/auth/login` أو `/api/platform/auth/login`.
- يتم التحقق من بيانات الدخول بواسطة `IAuthService`.
- `SignInSessionAsync` يبني ClaimsPrincipal عبر `RetailFlowClaimsPrincipalFactory` (`NameIdentifier`, `Email`, `Name`, `Role`, `store_id?`, `mfa_enrolled`) ويضيف `amr=mfa` فقط عند التحقق الفعلي من MFA في الجلسة، ثم يصدر Cookie.
- ASP.NET Core Cookie handler يستخدم `SqlSessionTicketStore` لتخزين AuthenticationTicket في SQL Server.
- الطلبات التالية تتحقق من cookie وتسترجع ticket من SQL store.
- Logout يستدعي `SignOutAsync`، ما يطلب إزالة ticket من ticket store.

## Checkout request

راجع `03-domain/Commerce-Lifecycle.md` و`05-data/Database-Architecture.md`. أهم نقطة: claim الخاص بمفتاح idempotency محفوظ في خطوة SaveChanges أولى، ثم تنفيذ الطلب وتغييرات المخزون والسلة واكتمال claim في SaveChanges ثانية. لا تصف ذلك بأن claim والعملية كلها تتم في transaction واحدة.
