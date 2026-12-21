using System.Net;
using System.Security.Claims;
using System.Threading.RateLimiting;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using RetailFlow.Api.Auth;
using RetailFlow.Api.Catalog;
using RetailFlow.Application.Identity;
using RetailFlow.Domain.Identity;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.Hosting;

/// <summary>
/// Infrastructure composition and HTTP pipeline extensions for the RetailFlow Product Host.
/// </summary>
public static class ProductHostExtensions
{
    public const long DefaultMaxRequestBodyBytes = 1_048_576; // 1 MiB for JSON API payloads

    public static IServiceCollection AddProductHostInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        services.AddProblemDetails();
        services.AddExceptionHandler<RetailFlowExceptionHandler>();
        services.Configure<KestrelServerOptions>(options =>
        {
            options.Limits.MaxRequestBodySize = DefaultMaxRequestBodyBytes;
        });
        services.AddOpenApi();

        services.AddRetailFlowDataProtection(configuration, environment);

        services.Configure<PlatformSecurityOptions>(configuration.GetSection("PlatformSecurity"));
        services.AddSingleton<IValidateOptions<PlatformSecurityOptions>>(
            _ => new PlatformSecurityOptionsValidator(environment));
        services.AddOptions<PlatformSecurityOptions>().ValidateOnStart();
        services.AddRetailFlowObservability(configuration, environment);

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ITicketStore, SqlSessionTicketStore>();
        services.AddScoped<RetailFlowCookieEvents>();
        services.AddHostedService<MaintenanceBackgroundService>();
        services.AddHostedService<EmailOutboxBackgroundService>();
        services.AddHostedService<EmailOutboxRetentionBackgroundService>();
        services.AddHostedService<MerchantNotificationOutboxBackgroundService>();
        services.AddHostedService<PlatformBootstrapHostedService>();
        services
            .AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddCookie(IdentityConstants.ApplicationScheme, options =>
            {
                options.Cookie.Name = "__Host-RetailFlow.Session";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Lax;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Cookie.Path = "/";
                options.SlidingExpiration = true;
                options.ExpireTimeSpan = TimeSpan.FromHours(12);
                options.EventsType = typeof(RetailFlowCookieEvents);
            })
            .AddCookie(IdentityConstants.ExternalScheme, options =>
            {
                options.Cookie.Name = "__Host-RetailFlow.External";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Strict;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Cookie.Path = "/";
            })
            .AddCookie(IdentityConstants.TwoFactorRememberMeScheme, options =>
            {
                options.Cookie.Name = "__Host-RetailFlow.TwoFactorRememberMe";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Strict;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Cookie.Path = "/";
            });

        services.AddOptions<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme)
            .Configure<ITicketStore>((options, ticketStore) => options.SessionStore = ticketStore);

        services.AddTransient<RetailFlowCookieAuthenticationHandler>();
        services.PostConfigure<Microsoft.AspNetCore.Authentication.AuthenticationOptions>(options =>
        {
            if (options.SchemeMap.TryGetValue(IdentityConstants.ApplicationScheme, out var appScheme))
            {
                appScheme.HandlerType = typeof(RetailFlowCookieAuthenticationHandler);
            }
        });

        services.Configure<SecurityStampValidatorOptions>(options =>
        {
            options.ValidationInterval = TimeSpan.Zero;
            options.OnRefreshingPrincipal = context =>
            {
                var currentHadMfa = context.CurrentPrincipal?.HasClaim("amr", "mfa") == true;
                var newIsEnrolled = string.Equals(
                    context.NewPrincipal?.FindFirstValue("mfa_enrolled"),
                    "true",
                    StringComparison.Ordinal);

                if (currentHadMfa &&
                    newIsEnrolled &&
                    context.NewPrincipal?.Identity is ClaimsIdentity newIdentity &&
                    !newIdentity.HasClaim("amr", "mfa"))
                {
                    newIdentity.AddClaim(new Claim("amr", "mfa"));
                }

                return Task.CompletedTask;
            };
        });

        services.AddAuthorizationBuilder()
            .AddPolicy("Customer", policy => policy.RequireRole(nameof(AppRole.Customer)))
            .AddPolicy("PlatformAdminEnrollment", policy => policy.RequireRole(nameof(AppRole.PlatformAdmin)));

        services.AddSingleton<Microsoft.AspNetCore.Authorization.IAuthorizationMiddlewareResultHandler, RetailFlowAuthorizationResultHandler>();

        services.AddOptions<Microsoft.AspNetCore.Authorization.AuthorizationOptions>()
            .Configure<IOptions<PlatformSecurityOptions>>((options, platformSecurity) =>
            {
                options.AddPolicy("MerchantOwner", policy =>
                {
                    policy.RequireRole(nameof(AppRole.MerchantOwner));
                    if (platformSecurity.Value.RequireMerchantMfa)
                    {
                        policy.RequireClaim("mfa_enrolled", "true");
                        policy.RequireClaim("amr", "mfa");
                    }
                });

                options.AddPolicy("PlatformAdmin", policy =>
                {
                    policy.RequireRole(nameof(AppRole.PlatformAdmin));
                    if (platformSecurity.Value.RequireAdminMfa)
                    {
                        policy.RequireClaim("mfa_enrolled", "true");
                        policy.RequireClaim("amr", "mfa");
                    }
                });
            });

        services.Configure<ForwardedHeadersSettings>(configuration.GetSection("ForwardedHeaders"));
        services.AddSingleton<IValidateOptions<ForwardedHeadersSettings>>(serviceProvider =>
            new ForwardedHeadersSettingsValidator(
                serviceProvider.GetRequiredService<IHostEnvironment>(),
                serviceProvider.GetRequiredService<IConfiguration>()));
        services.AddOptions<ForwardedHeadersSettings>().ValidateOnStart();
        services.AddOptions<ForwardedHeadersOptions>()
            .Configure<IOptions<ForwardedHeadersSettings>>((options, fhSettings) =>
            {
                var cfg = fhSettings.Value;
                if (cfg.Enabled || cfg.KnownProxies.Length > 0 || cfg.KnownNetworks.Length > 0)
                {
                    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                    options.ForwardLimit = Math.Max(1, cfg.ForwardLimit);
                    options.RequireHeaderSymmetry = false;
                }

                foreach (var proxy in cfg.KnownProxies)
                {
                    if (IPAddress.TryParse(proxy, out var ip))
                    {
                        options.KnownProxies.Add(ip);
                    }
                }

                foreach (var network in cfg.KnownNetworks)
                {
                    if (System.Net.IPNetwork.TryParse(network, out var parsedNetwork))
                    {
                        options.KnownIPNetworks.Add(parsedNetwork);
                    }
                }
            });

        services.Configure<RateLimitingOptions>(configuration.GetSection("RateLimiting"));
        services.AddSingleton<IValidateOptions<RateLimitingOptions>, RateLimitingOptionsValidator>();
        services.AddOptions<RateLimitingOptions>().ValidateOnStart();
        services.AddRateLimiter();
        services.AddOptions<RateLimiterOptions>()
            .Configure<IOptions<RateLimitingOptions>>((options, rateLimitOptions) =>
            {
                var settings = rateLimitOptions.Value;
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.OnRejected = async (context, cancellationToken) =>
                {
                    RetailFlowTelemetry.RateLimitRejections.Add(1);
                    var loggerFactory = context.HttpContext.RequestServices.GetService<ILoggerFactory>();
                    loggerFactory?.CreateLogger("RetailFlow.Audit.Security")
                        .LogWarning("Audit: RateLimitExceeded Path={Path}", context.HttpContext.Request.Path.Value);

                    context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                    if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                    {
                        context.HttpContext.Response.Headers.RetryAfter =
                            ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
                    }

                    var problemDetailsService = context.HttpContext.RequestServices.GetService<IProblemDetailsService>();
                    if (problemDetailsService is not null)
                    {
                        await problemDetailsService.WriteAsync(new ProblemDetailsContext
                        {
                            HttpContext = context.HttpContext,
                            ProblemDetails = new ProblemDetails
                            {
                                Status = StatusCodes.Status429TooManyRequests,
                                Title = "Too Many Requests",
                                Detail = "Rate limit exceeded. Please retry later."
                            }
                        });
                    }
                };

                var degradedCatalogLimiter = PartitionedRateLimiter.Create<string, string>(key =>
                {
                    var degradedLimit = Math.Max(1, Math.Min(settings.PermitLimit, settings.DegradedPublicPermitLimit));
                    var degradedWindow = TimeSpan.FromSeconds(Math.Max(1, settings.WindowSeconds));
                    return RateLimitPartition.GetTokenBucketLimiter(
                        key,
                        _ => new TokenBucketRateLimiterOptions
                        {
                            TokenLimit = degradedLimit,
                            TokensPerPeriod = degradedLimit,
                            ReplenishmentPeriod = degradedWindow,
                            QueueLimit = 0,
                            AutoReplenishment = true
                        });
                });

                options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
                {
                    var requestPath = httpContext.Request.Path;
                    if (requestPath.StartsWithSegments("/health/live", StringComparison.OrdinalIgnoreCase))
                    {
                        // Liveness must remain cheap and independent of dependency availability.
                        return RateLimitPartition.GetNoLimiter("health-live");
                    }

                    if (requestPath.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase))
                    {
                        var healthIp = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                        var healthPartition = $"health-ready:ip:{healthIp}";
                        return RateLimitPartition.GetFixedWindowLimiter(
                            healthPartition,
                            _ => new FixedWindowRateLimiterOptions
                            {
                                PermitLimit = settings.HealthPermitLimit,
                                Window = TimeSpan.FromSeconds(settings.HealthWindowSeconds),
                                QueueLimit = 0,
                                AutoReplenishment = true
                            });
                    }

                    var ip = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                    var windowSeconds = Math.Max(1, settings.WindowSeconds);
                    var window = TimeSpan.FromSeconds(windowSeconds);

                    if (IsStaticOrSpaAssetRequest(httpContext.Request))
                    {
                        // SPA HTML/static assets remain locally rate-limited without depending on Redis.
                        var staticLimit = Math.Max(1, settings.PermitLimit);
                        return RateLimitPartition.GetTokenBucketLimiter(
                            $"static:ip:{ip}",
                            _ => new TokenBucketRateLimiterOptions
                            {
                                TokenLimit = staticLimit,
                                TokensPerPeriod = staticLimit,
                                ReplenishmentPeriod = window,
                                QueueLimit = 0,
                                AutoReplenishment = true
                            });
                    }

                    var isSensitiveAuth = IsSensitiveAuthPath(httpContext.Request.Path);
                    var isPublicCatalogRead = IsPublicCatalogReadPath(httpContext.Request);
                    var partitionKey = isSensitiveAuth
                        ? $"auth:ip:{ip}"
                        : isPublicCatalogRead
                            ? $"catalog:ip:{ip}"
                            : BuildRateLimitPartitionKey(httpContext.Request.Path, ip);

                    var limit = isSensitiveAuth
                        ? Math.Min(Math.Max(1, settings.AuthPermitLimit), Math.Max(1, settings.PermitLimit))
                        : Math.Max(1, settings.PermitLimit);

                    var limiterService = httpContext.RequestServices.GetService<IAccountRateLimiter>();
                    if (limiterService is RedisAccountRateLimiter redisLimiter &&
                        (!environment.IsDevelopment() || redisLimiter.IsConnected))
                    {
                        var logger = httpContext.RequestServices.GetService<ILoggerFactory>()?.CreateLogger("RetailFlow.Security.RateLimiter");
                        return RateLimitPartition.Get(
                            partitionKey,
                            key => new RedisHttpPartitionRateLimiter(
                                redisLimiter,
                                key,
                                limit,
                                windowSeconds,
                                isPublicCatalogRead ? degradedCatalogLimiter : null,
                                $"degraded:ip:{ip}",
                                logger));
                    }

                    if (!environment.IsDevelopment() && limiterService is not InMemoryAccountRateLimiter)
                    {
                        if (isPublicCatalogRead)
                        {
                            RetailFlowTelemetry.RateLimitDegradedFallbacks.Add(1);
                            return RateLimitPartition.Get(
                                $"degraded:ip:{ip}",
                                key => new DegradedFallbackRateLimiter(degradedCatalogLimiter, key));
                        }

                        return RateLimitPartition.Get(
                            partitionKey,
                            _ => new FailClosedRateLimiter());
                    }

                    if (isSensitiveAuth)
                    {
                        return RateLimitPartition.GetSlidingWindowLimiter(
                            partitionKey,
                            _ => new SlidingWindowRateLimiterOptions
                            {
                                PermitLimit = limit,
                                Window = window,
                                SegmentsPerWindow = Math.Min(4, limit),
                                QueueLimit = 0,
                                AutoReplenishment = true
                            });
                    }

                    return RateLimitPartition.GetTokenBucketLimiter(
                        partitionKey,
                        _ => new TokenBucketRateLimiterOptions
                        {
                            TokenLimit = limit,
                            TokensPerPeriod = limit,
                            ReplenishmentPeriod = window,
                            QueueLimit = 0,
                            AutoReplenishment = true
                        });
                });

                options.AddConcurrencyLimiter("expensive-order", concurrency =>
                {
                    concurrency.PermitLimit = Math.Max(1, settings.ExpensiveConcurrencyLimit);
                    concurrency.QueueLimit = 0;
                    concurrency.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
                });
            });

        services.AddHealthChecks()
            .AddCheck<DatabaseReadinessHealthCheck>(
                "database",
                failureStatus: HealthStatus.Unhealthy,
                tags: ["ready"],
                timeout: TimeSpan.FromSeconds(5))
            .AddCheck<EmailOutboxHealthCheck>(
                "email_outbox",
                failureStatus: HealthStatus.Degraded,
                tags: ["ready"],
                timeout: TimeSpan.FromSeconds(5))
            .AddCheck<RedisRateLimiterHealthCheck>(
                "redis_rate_limiter",
                failureStatus: HealthStatus.Unhealthy,
                tags: ["ready"],
                timeout: TimeSpan.FromSeconds(5));

        services.AddSingleton<IValidateOptions<HostFilteringOptions>>(
            _ => new HostFilteringAllowedHostsValidator(environment));

        services
            .AddOptions<HostFilteringOptions>()
            .ValidateOnStart();

        return services;
    }

    public static WebApplication UseProductHostPipeline(
        this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // 1. Forwarded Headers must execute before HSTS and HTTPS Redirection.
        //    Outside Development, the startup validator requires explicit KnownProxies/KnownNetworks
        //    and rejects the hosting-level FORWARDEDHEADERS_ENABLED bypass that clears that trust list.
        app.UseForwardedHeaders();

        // 2. Centralized exception handling & correlation ID propagation.
        app.UseExceptionHandler();
        app.UseMiddleware<CorrelationIdMiddleware>();
        app.UseStatusCodePages(async statusCodeContext =>
        {
            var httpContext = statusCodeContext.HttpContext;
            if (!httpContext.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var problemDetailsService = httpContext.RequestServices.GetService<IProblemDetailsService>();
            if (problemDetailsService is not null)
            {
                await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
                {
                    HttpContext = httpContext,
                    ProblemDetails = new ProblemDetails
                    {
                        Type = "about:blank",
                        Status = httpContext.Response.StatusCode,
                        Instance = httpContext.Request.Path,
                        Extensions =
                        {
                            ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? httpContext.TraceIdentifier
                        }
                    }
                });
            }
        });

        // 2b. Enforce bounded request body size (ASVS V4 / API4) across Kestrel and TestServer.
        app.Use(async (context, next) =>
        {
            var bodySizeFeature = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (bodySizeFeature is { IsReadOnly: false })
            {
                bodySizeFeature.MaxRequestBodySize = DefaultMaxRequestBodyBytes;
            }

            if (context.Request.ContentLength is > DefaultMaxRequestBodyBytes)
            {
                context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
                var problemDetailsService = context.RequestServices.GetService<IProblemDetailsService>();
                if (problemDetailsService is not null)
                {
                    await problemDetailsService.WriteAsync(new ProblemDetailsContext
                    {
                        HttpContext = context,
                        ProblemDetails = new ProblemDetails
                        {
                            Status = StatusCodes.Status413PayloadTooLarge,
                            Title = "Payload Too Large",
                            Detail = "The request payload exceeds the maximum allowed size.",
                            Extensions = { ["code"] = "payload_too_large" }
                        }
                    });
                }

                return;
            }

            if (context.Request.ContentLength is null && context.Request.Body.CanRead)
            {
                context.Request.Body = new BoundedRequestBodyStream(context.Request.Body, DefaultMaxRequestBodyBytes);
            }

            await next();
        });

        if (!app.Environment.IsDevelopment())
        {
            // 3. HSTS outside Development.
            app.UseHsts();
        }

        // 4. HTTPS Redirection (defaults to enabled; may be disabled only when an upstream
        //    reverse proxy such as Nginx terminates TLS and owns HTTP->HTTPS redirection).
        if (app.Configuration.GetValue("HttpsRedirection:Enabled", true))
        {
            app.UseHttpsRedirection();
        }

        // 5. Security Response Headers (OWASP A05 / ASVS V14.4).
        app.Use(async (context, next) =>
        {
            context.Response.Headers.TryAdd("X-Content-Type-Options", "nosniff");
            context.Response.Headers.TryAdd("X-Frame-Options", "DENY");
            var referrerPolicy = IsSensitiveRecoveryPath(context.Request.Path)
                ? "no-referrer"
                : "strict-origin-when-cross-origin";
            context.Response.Headers.TryAdd("Referrer-Policy", referrerPolicy);
            context.Response.Headers.TryAdd("Permissions-Policy", "camera=(), microphone=(), geolocation=(), payment=()");
            context.Response.Headers.TryAdd("Cross-Origin-Opener-Policy", "same-origin");
            context.Response.Headers.TryAdd("Cross-Origin-Resource-Policy", "same-origin");
            context.Response.Headers.TryAdd("X-Permitted-Cross-Domain-Policies", "none");
            if (context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase) ||
                context.Request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.Headers.TryAdd("Content-Security-Policy", "default-src 'none'; frame-ancestors 'none'");
            }
            else
            {
                var cspNonce = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
                context.Items["RetailFlow.CspNonce"] = cspNonce;
                var configuredImageOrigins = (app.Configuration["Security:CspImageOrigins"] ?? string.Empty)
                    .Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Where(origin => Uri.TryCreate(origin, UriKind.Absolute, out var uri) &&
                                     string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();
                var imgSrcDirective = configuredImageOrigins.Length > 0
                    ? $"img-src 'self' data: {string.Join(' ', configuredImageOrigins)}"
                    : "img-src 'self' data: https:";
                context.Response.Headers.TryAdd(
                    "Content-Security-Policy",
                    $"default-src 'self'; {imgSrcDirective}; style-src 'self' 'nonce-{cspNonce}'; frame-ancestors 'none'; object-src 'none'; base-uri 'self'");
            }
            await next();
        });

        // 6. Routing, Sensitive No-Store Cache Control (ASVS V14.3.2), & Rate Limiting (OWASP API4:2023)
        //    before Tenant Identity Scope & Authentication.
        app.UseRouting();
        app.UseSensitiveResponseNoStore();
        app.UseRateLimiter();
        app.UseMiddleware<RetailFlowIdentityScopeMiddleware>();

        // 7. Authentication, CSRF Protection (OWASP REF-06), & Authorization (AUTH-ADR-01).
        app.UseAuthentication();
        app.Use(async (context, next) =>
        {
            var isUnsafeMethod =
                !HttpMethods.IsGet(context.Request.Method) &&
                !HttpMethods.IsHead(context.Request.Method) &&
                !HttpMethods.IsOptions(context.Request.Method);

            var isPreAuthMfaTarget = isUnsafeMethod && IsPreAuthMfaCsrfTarget(context);
            if (isUnsafeMethod)
            {
                var isAuthenticated = context.User.Identity?.IsAuthenticated == true;
                var requiresCsrfMarker = isAuthenticated || isPreAuthMfaTarget || RequiresPreAuthCsrfMarker(context.Request.Path);
                var hasCsrfMarker = string.Equals(
                    context.Request.Headers["X-CSRF"].FirstOrDefault(),
                    "1",
                    StringComparison.Ordinal);

                var originValid = isPreAuthMfaTarget
                    ? IsStrictSameOriginRequest(context.Request)
                    : IsSameOriginIfPresent(context.Request);

                if ((requiresCsrfMarker && !hasCsrfMarker) || !originValid)
                {
                    RetailFlowTelemetry.CsrfRejections.Add(1);
                    var loggerFactory = context.RequestServices.GetService<ILoggerFactory>();
                    loggerFactory?.CreateLogger("RetailFlow.Audit.Security")
                        .LogWarning(
                            "Audit: CsrfValidationFailed Path={Path} Reason={Reason}",
                            context.Request.Path.Value,
                            !originValid ? "OriginMismatch" : "MissingOrInvalidHeader");

                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    var problemDetailsService = context.RequestServices.GetService<IProblemDetailsService>();
                    if (problemDetailsService is not null)
                    {
                        await problemDetailsService.WriteAsync(new ProblemDetailsContext
                        {
                            HttpContext = context,
                            ProblemDetails = new ProblemDetails
                            {
                                Status = StatusCodes.Status403Forbidden,
                                Title = "CSRF Validation Failed",
                                Detail = !originValid
                                    ? "Origin/Referer or Fetch Metadata header does not match request host."
                                    : "Missing or invalid X-CSRF header for state-changing request."
                            }
                        });
                    }

                    return;
                }
            }

            await next();
        });
        app.UseAuthorization();

        // 8. Default Files & 9. Static Files for future React SPA assets in wwwroot.
        app.Use(async (context, next) =>
        {
            if ((HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method)) &&
                (context.Request.Path == "/" || context.Request.Path.Equals("/index.html", StringComparison.OrdinalIgnoreCase)))
            {
                var indexFile = app.Environment.WebRootFileProvider.GetFileInfo("index.html");
                if (indexFile.Exists)
                {
                    await ServeSpaIndexHtmlAsync(context, indexFile);
                    return;
                }
            }

            await next();
        });
        app.UseDefaultFiles();
        app.UseStaticFiles(new StaticFileOptions
        {
            OnPrepareResponse = static ctx =>
            {
                // Vite emits content-hashed filenames under /assets/*; cache aggressively and safely.
                // index.html is served via ServeSpaIndexHtmlAsync with Cache-Control: no-store.
                if (ctx.Context.Request.Path.StartsWithSegments("/assets", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
                }
            },
        });

        return app;
    }

    private static bool IsSensitiveRecoveryPath(PathString path)
    {
        var value = path.Value?.TrimEnd('/');
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        if (value.Equals("/platform/confirm-email", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("/platform/reset-password", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var segments = value.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Length == 3 &&
               (segments[0].Equals("s", StringComparison.OrdinalIgnoreCase) ||
                segments[0].Equals("stores", StringComparison.OrdinalIgnoreCase)) &&
               (segments[2].Equals("confirm-email", StringComparison.OrdinalIgnoreCase) ||
                segments[2].Equals("reset-password", StringComparison.OrdinalIgnoreCase));
    }

    public static WebApplication MapProductHostEndpoints(
        this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // 7. Development-only OpenAPI endpoint.
        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi();
        }

        // 8. Health endpoints: liveness is public and dependency-free; readiness returns only
        //    a coarse status; detailed dependency diagnostics require a PlatformAdmin MFA session.
        app.MapHealthChecks(
            "/health/live",
            new HealthCheckOptions
            {
                Predicate = _ => false,
                ResultStatusCodes =
                {
                    [HealthStatus.Healthy] = StatusCodes.Status200OK,
                    [HealthStatus.Degraded] = StatusCodes.Status200OK,
                    [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable
                }
            });

        app.MapHealthChecks(
            "/health/ready",
            new HealthCheckOptions
            {
                Predicate = registration => registration.Tags.Contains("ready"),
                ResultStatusCodes =
                {
                    [HealthStatus.Healthy] = StatusCodes.Status200OK,
                    [HealthStatus.Degraded] = StatusCodes.Status200OK,
                    [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable
                }
            });

        app.MapHealthChecks(
            "/health/ready/details",
            new HealthCheckOptions
            {
                Predicate = registration => registration.Tags.Contains("ready"),
                ResponseWriter = WriteHealthResponseAsync,
                ResultStatusCodes =
                {
                    [HealthStatus.Healthy] = StatusCodes.Status200OK,
                    [HealthStatus.Degraded] = StatusCodes.Status200OK,
                    [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable
                }
            })
            // Diagnostics contain operational metadata and must never be cached by browsers or intermediaries.
            .WithSensitiveNoStoreCacheControl()
            // Platform scope is required so the cookie event can validate PlatformAdmin via ScopedUserStore.
            .WithMetadata(new IdentityScopeMetadata(IdentityScopeType.Platform))
            .RequireAuthorization("PlatformAdmin");

        // 9. Conditional React SPA fallback (only when wwwroot/index.html exists,
        //    never intercepts /api/* or /health/*, and only handles browser navigation requests).
        app.MapFallback(async context =>
        {
            var path = context.Request.Path;

            if (path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            if (!HttpMethods.IsGet(context.Request.Method) &&
                !HttpMethods.IsHead(context.Request.Method))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            if (Path.HasExtension(path.Value))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            // SPA fallback negotiation depends on the Accept header.
            context.Response.Headers.Append("Vary", "Accept");

            if (!MediaTypeHeaderValue.TryParseList(
                    context.Request.Headers.Accept,
                    out var acceptHeaders) ||
                acceptHeaders.Count == 0)
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            var textHtmlEntries = acceptHeaders
                .Where(mediaType => mediaType.MediaType.Equals(
                    "text/html",
                    StringComparison.OrdinalIgnoreCase))
                .ToArray();

            var acceptsHtml =
                textHtmlEntries.Length > 0 &&
                textHtmlEntries.All(IsAcceptableHtmlMediaType);

            if (!acceptsHtml)
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            var indexFile = app.Environment.WebRootFileProvider.GetFileInfo("index.html");

            if (!indexFile.Exists)
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            await ServeSpaIndexHtmlAsync(context, indexFile);
        });

        return app;
    }

    private static async Task ServeSpaIndexHtmlAsync(HttpContext context, Microsoft.Extensions.FileProviders.IFileInfo indexFile)
    {
        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = "text/html; charset=utf-8";
        context.Response.Headers.CacheControl = "no-store";

        if (HttpMethods.IsHead(context.Request.Method))
        {
            return;
        }

        await using var stream = indexFile.CreateReadStream();
        using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
        var html = await reader.ReadToEndAsync(context.RequestAborted);

        var cspNonce = context.Items.TryGetValue("RetailFlow.CspNonce", out var nonceObj) &&
                       nonceObj is string value &&
                       !string.IsNullOrWhiteSpace(value)
            ? value
            : null;
        var metadata = await StorefrontSeoEndpoints.ResolveHtmlMetadataAsync(context, context.RequestAborted);
        html = StorefrontSeoEndpoints.InjectMetadataIntoHtml(html, metadata, cspNonce);

        if (cspNonce is not null)
        {
            var metaTag = $"<meta name=\"csp-nonce\" content=\"{System.Net.WebUtility.HtmlEncode(cspNonce)}\" />";
            var headCloseIndex = html.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
            html = headCloseIndex >= 0
                ? html.Insert(headCloseIndex, $"  {metaTag}\n  ")
                : $"{metaTag}\n{html}";
        }

        await context.Response.WriteAsync(html, System.Text.Encoding.UTF8, context.RequestAborted);
    }

    private static bool IsAcceptableHtmlMediaType(MediaTypeHeaderValue mediaType)
    {
        var hasQualityParameter = mediaType.Parameters.Any(parameter =>
            parameter.Name.Equals("q", StringComparison.OrdinalIgnoreCase));

        if (hasQualityParameter && !mediaType.Quality.HasValue)
        {
            return false;
        }

        var quality = mediaType.Quality ?? 1.0d;
        return quality > 0d && quality <= 1.0d;
    }

    private sealed class HostFilteringAllowedHostsValidator
        : IValidateOptions<HostFilteringOptions>
    {
        private readonly IHostEnvironment _environment;

        public HostFilteringAllowedHostsValidator(IHostEnvironment environment)
        {
            _environment = environment;
        }

        public ValidateOptionsResult Validate(
            string? name,
            HostFilteringOptions options)
        {
            if (_environment.IsDevelopment())
            {
                return ValidateOptionsResult.Success;
            }

            if (options.AllowedHosts is null || options.AllowedHosts.Count == 0)
            {
                return ValidateOptionsResult.Fail(
                    "AllowedHosts must be explicitly configured outside Development.");
            }

            foreach (var host in options.AllowedHosts)
            {
                if (string.IsNullOrWhiteSpace(host) ||
                    host.StartsWith('.') ||
                    host.Equals("0.0.0.0", StringComparison.OrdinalIgnoreCase) ||
                    host.Equals("[::]", StringComparison.OrdinalIgnoreCase) ||
                    host.Contains('*', StringComparison.Ordinal) ||
                    host.Contains('/', StringComparison.Ordinal) ||
                    host.Any(char.IsWhiteSpace))
                {
                    return ValidateOptionsResult.Fail(
                        $"AllowedHosts contains an invalid or unrestricted value '{host}' outside Development.");
                }
            }

            return ValidateOptionsResult.Success;
        }
    }

    private static bool RequiresPreAuthCsrfMarker(PathString path)
    {
        var value = path.Value ?? string.Empty;
        return value.EndsWith("/auth/mfa/enroll/setup", StringComparison.OrdinalIgnoreCase) ||
               value.EndsWith("/auth/mfa/cancel", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsPreAuthMfaCsrfTarget(HttpContext context) =>
        context.GetEndpoint()?.Metadata.GetMetadata<PreAuthMfaCsrfMetadata>() is not null;

    private static bool IsStrictSameOriginRequest(HttpRequest request)
    {
        var secFetchSite = request.Headers["Sec-Fetch-Site"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(secFetchSite))
        {
            if (!string.Equals(secFetchSite, "same-origin", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            // When Fetch Metadata confirms same-origin, still verify Origin/Referer if supplied.
            var presentOriginOrReferer = GetOriginOrReferer(request);
            return string.IsNullOrWhiteSpace(presentOriginOrReferer) || MatchesRequestOrigin(request, presentOriginOrReferer);
        }

        // Fallback when Sec-Fetch-Site is absent: require an explicit Origin or Referer matching request origin.
        var sourceHeader = GetOriginOrReferer(request);
        return !string.IsNullOrWhiteSpace(sourceHeader) && MatchesRequestOrigin(request, sourceHeader);
    }

    private static string? GetOriginOrReferer(HttpRequest request)
    {
        var origin = request.Headers.Origin.FirstOrDefault();
        return !string.IsNullOrWhiteSpace(origin)
            ? origin
            : request.Headers.Referer.FirstOrDefault();
    }

    private static bool MatchesRequestOrigin(HttpRequest request, string headerValue)
    {
        if (!Uri.TryCreate(headerValue, UriKind.Absolute, out var sourceUri))
        {
            return false;
        }

        var expectedPort = request.Host.Port ?? (string.Equals(request.Scheme, "https", StringComparison.OrdinalIgnoreCase) ? 443 : 80);
        return string.Equals(sourceUri.Scheme, request.Scheme, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(sourceUri.Host, request.Host.Host, StringComparison.OrdinalIgnoreCase) &&
               sourceUri.Port == expectedPort;
    }

    private static bool IsSameOriginIfPresent(HttpRequest request)
    {
        var secFetchSite = request.Headers["Sec-Fetch-Site"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(secFetchSite) &&
            !string.Equals(secFetchSite, "same-origin", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(secFetchSite, "none", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var headerValue = GetOriginOrReferer(request);
        if (string.IsNullOrWhiteSpace(headerValue))
        {
            return true;
        }

        return MatchesRequestOrigin(request, headerValue);
    }

    private static string BuildRateLimitPartitionKey(PathString path, string ip)
    {
        // SEC-002: GlobalLimiter executes before store resolution; never partition by raw untrusted URL slugs
        // to prevent high-cardinality Redis key exhaustion and per-IP rate-limit bypasses.
        return $"global:ip:{ip}";
    }

    private static bool IsSensitiveAuthPath(PathString path)
    {
        var value = path.Value ?? string.Empty;
        return value.Contains("/auth/login", StringComparison.OrdinalIgnoreCase) ||
               value.Contains("/auth/register", StringComparison.OrdinalIgnoreCase) ||
               value.Contains("/auth/accept-invitation", StringComparison.OrdinalIgnoreCase) ||
               value.Contains("/auth/forgot-password", StringComparison.OrdinalIgnoreCase) ||
               value.Contains("/auth/reset-password", StringComparison.OrdinalIgnoreCase) ||
               value.Contains("/auth/confirm-email", StringComparison.OrdinalIgnoreCase) ||
               value.Contains("/auth/resend-confirmation", StringComparison.OrdinalIgnoreCase) ||
               value.Contains("/auth/2fa/", StringComparison.OrdinalIgnoreCase) ||
               value.Contains("/auth/mfa/", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsStaticOrSpaAssetRequest(HttpRequest request)
    {
        if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method))
        {
            return false;
        }

        var path = request.Path;
        return !path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase) &&
               !path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase) &&
               !path.StartsWithSegments("/openapi", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsPublicCatalogReadPath(HttpRequest request)
    {
        if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method))
        {
            return false;
        }

        var value = request.Path.Value?.TrimEnd('/');
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        var segments = value.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 3 ||
            !segments[0].Equals("api", StringComparison.OrdinalIgnoreCase) ||
            !segments[1].Equals("stores", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (segments.Length == 3)
        {
            return true;
        }

        return segments[3].Equals("catalog", StringComparison.OrdinalIgnoreCase) ||
               (segments.Length == 4 && segments[3].Equals("delivery-zones", StringComparison.OrdinalIgnoreCase));
    }

    private sealed class RateLimitingOptions
    {
        public int PermitLimit { get; set; } = 120;
        public int AuthPermitLimit { get; set; } = 20;
        public int DegradedPublicPermitLimit { get; set; } = 30;
        public int WindowSeconds { get; set; } = 60;
        public int HealthPermitLimit { get; set; } = 30;
        public int HealthWindowSeconds { get; set; } = 60;
        public int ExpensiveConcurrencyLimit { get; set; } = 20;
    }

    private sealed class ForwardedHeadersSettings
    {
        public bool Enabled { get; set; }
        public int ForwardLimit { get; set; } = 1;
        public string[] KnownProxies { get; set; } = [];
        public string[] KnownNetworks { get; set; } = [];
    }

    private sealed class PlatformSecurityOptionsValidator(IHostEnvironment environment)
        : IValidateOptions<PlatformSecurityOptions>
    {
        public ValidateOptionsResult Validate(string? name, PlatformSecurityOptions options)
        {
            if (!environment.IsDevelopment() && (!options.RequireAdminMfa || !options.RequireMerchantMfa))
            {
                return ValidateOptionsResult.Fail(
                    "PlatformSecurity:RequireAdminMfa and PlatformSecurity:RequireMerchantMfa must be enabled outside Development and cannot be disabled.");
            }

            return ValidateOptionsResult.Success;
        }
    }

    private sealed class BoundedRequestBodyStream(Stream inner, long maxBytes) : Stream
    {
        private long _bytesRead;

        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => false;
        public override long Length => inner.Length;
        public override long Position
        {
            get => inner.Position;
            set => inner.Position = value;
        }

        public override void Flush() => inner.Flush();
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = inner.Read(buffer, offset, count);
            TrackBytes(read);
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            var read = inner.Read(buffer);
            TrackBytes(read);
            return read;
        }

        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            var read = await inner.ReadAsync(buffer.AsMemory(offset, count), cancellationToken);
            TrackBytes(read);
            return read;
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = await inner.ReadAsync(buffer, cancellationToken);
            TrackBytes(read);
            return read;
        }

        private void TrackBytes(int read)
        {
            if (read > 0)
            {
                _bytesRead += read;
                if (_bytesRead > maxBytes)
                {
                    throw new Microsoft.AspNetCore.Http.BadHttpRequestException(
                        "The request payload exceeds the maximum allowed size.",
                        StatusCodes.Status413PayloadTooLarge);
                }
            }
        }
    }

    private static Task WriteHealthResponseAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json; charset=utf-8";
        var payload = new
        {
            status = report.Status.ToString(),
            totalDurationMs = report.TotalDuration.TotalMilliseconds,
            checks = report.Entries.Select(entry => new
            {
                name = entry.Key,
                status = entry.Value.Status.ToString(),
                durationMs = entry.Value.Duration.TotalMilliseconds,
                description = entry.Value.Description,
                data = entry.Value.Data
            })
        };

        return context.Response.WriteAsJsonAsync(payload, context.RequestAborted);
    }

    private sealed class RateLimitingOptionsValidator : IValidateOptions<RateLimitingOptions>
    {
        public ValidateOptionsResult Validate(string? name, RateLimitingOptions options)
        {
            if (options.PermitLimit < 1 ||
                options.AuthPermitLimit < 1 ||
                options.WindowSeconds < 1 ||
                options.HealthPermitLimit < 1 ||
                options.HealthWindowSeconds < 1 ||
                options.ExpensiveConcurrencyLimit < 1)
            {
                return ValidateOptionsResult.Fail("RateLimiting limits and window seconds must be at least 1.");
            }

            return ValidateOptionsResult.Success;
        }
    }

    private sealed class ForwardedHeadersSettingsValidator(
        IHostEnvironment environment,
        IConfiguration configuration) : IValidateOptions<ForwardedHeadersSettings>
    {
        public ValidateOptionsResult Validate(string? name, ForwardedHeadersSettings options)
        {
            if (!environment.IsDevelopment()
                && (IsEnabled(configuration["FORWARDEDHEADERS_ENABLED"])
                    || IsEnabled(configuration["ASPNETCORE_FORWARDEDHEADERS_ENABLED"])))
            {
                return ValidateOptionsResult.Fail(
                    "Automatic forwarded-header trust is disabled outside Development. " +
                    "Use ForwardedHeaders:Enabled with explicit KnownProxies or KnownNetworks.");
            }

            var forwardingEnabled = options.Enabled
                || options.KnownProxies.Length > 0
                || options.KnownNetworks.Length > 0;
            if (!environment.IsDevelopment()
                && forwardingEnabled
                && options.KnownProxies.Length == 0
                && options.KnownNetworks.Length == 0)
            {
                return ValidateOptionsResult.Fail(
                    "ForwardedHeaders:Enabled requires at least one explicit KnownProxies or KnownNetworks entry outside Development.");
            }

            if (options.ForwardLimit < 1)
            {
                return ValidateOptionsResult.Fail("ForwardedHeaders:ForwardLimit must be at least 1.");
            }

            foreach (var proxy in options.KnownProxies)
            {
                if (!IPAddress.TryParse(proxy, out _))
                {
                    return ValidateOptionsResult.Fail($"ForwardedHeaders:KnownProxies contains invalid IP '{proxy}'.");
                }
            }

            foreach (var network in options.KnownNetworks)
            {
                if (!System.Net.IPNetwork.TryParse(network, out _))
                {
                    return ValidateOptionsResult.Fail($"ForwardedHeaders:KnownNetworks contains invalid CIDR '{network}'.");
                }
            }

            return ValidateOptionsResult.Success;
        }

        private static bool IsEnabled(string? value) =>
            bool.TryParse(value, out var enabled) && enabled;
    }

    private sealed class RedisHttpPartitionRateLimiter(
        RedisAccountRateLimiter redisLimiter,
        string partitionKey,
        int permitLimit,
        int windowSeconds,
        PartitionedRateLimiter<string>? degradedFallback = null,
        string? degradedPartitionKey = null,
        ILogger? logger = null) : RateLimiter
    {
        public override TimeSpan? IdleDuration => null;

        public override RateLimiterStatistics? GetStatistics() => null;

        protected override RateLimitLease AttemptAcquireCore(int permitCount) =>
            new SimpleRateLimitLease(isAcquired: false, retryAfterSeconds: null);

        protected override async ValueTask<RateLimitLease> AcquireAsyncCore(
            int permitCount,
            CancellationToken cancellationToken)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var (allowed, retryAfterSeconds) = await redisLimiter.TryAcquireHttpPartitionAsync(
                    partitionKey,
                    permitLimit,
                    windowSeconds,
                    cancellationToken);
                sw.Stop();
                RetailFlowTelemetry.RedisLimiterDurationMs.Record(sw.Elapsed.TotalMilliseconds);

                return allowed
                    ? new SimpleRateLimitLease(isAcquired: true, retryAfterSeconds: null)
                    : new SimpleRateLimitLease(isAcquired: false, retryAfterSeconds: retryAfterSeconds);
            }
            catch (RateLimitServiceUnavailableException) when (degradedFallback is not null && !string.IsNullOrWhiteSpace(degradedPartitionKey))
            {
                sw.Stop();
                RetailFlowTelemetry.RedisLimiterDurationMs.Record(sw.Elapsed.TotalMilliseconds);
                RetailFlowTelemetry.RateLimitDegradedFallbacks.Add(1);
                logger?.LogWarning("Audit: PublicCatalogDegradedRateLimiterActive CircuitState={CircuitState}", redisLimiter.CircuitState);
                return await degradedFallback.AcquireAsync(degradedPartitionKey, permitCount, cancellationToken);
            }
        }

        private sealed class SimpleRateLimitLease(bool isAcquired, int? retryAfterSeconds) : RateLimitLease
        {
            public override bool IsAcquired => isAcquired;

            public override IEnumerable<string> MetadataNames =>
                retryAfterSeconds.HasValue ? [MetadataName.RetryAfter.Name] : [];

            public override bool TryGetMetadata(string metadataName, out object? metadata)
            {
                if (retryAfterSeconds.HasValue &&
                    string.Equals(metadataName, MetadataName.RetryAfter.Name, StringComparison.Ordinal))
                {
                    metadata = TimeSpan.FromSeconds(retryAfterSeconds.Value);
                    return true;
                }

                metadata = null;
                return false;
            }
        }
    }

    private sealed class DegradedFallbackRateLimiter(
        PartitionedRateLimiter<string> fallback,
        string partitionKey) : RateLimiter
    {
        public override TimeSpan? IdleDuration => null;
        public override RateLimiterStatistics? GetStatistics() => null;

        protected override RateLimitLease AttemptAcquireCore(int permitCount) =>
            fallback.AttemptAcquire(partitionKey, permitCount);

        protected override ValueTask<RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken cancellationToken) =>
            fallback.AcquireAsync(partitionKey, permitCount, cancellationToken);
    }

    private sealed class FailClosedRateLimiter : RateLimiter
    {
        public override TimeSpan? IdleDuration => null;
        public override RateLimiterStatistics? GetStatistics() => null;

        protected override RateLimitLease AttemptAcquireCore(int permitCount) =>
            throw new RateLimitServiceUnavailableException();

        protected override ValueTask<RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken cancellationToken) =>
            throw new RateLimitServiceUnavailableException();
    }
}
