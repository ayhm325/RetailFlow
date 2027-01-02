using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using RetailFlow.Api.Auth;

namespace RetailFlow.Api.Hosting;

public static partial class ProductHostExtensions
{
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

        // 6. Routing, Sensitive No-Store Cache Control (ASVS V14.3.2), Permission Gate, & Rate Limiting (OWASP API4:2023)
        //    before Tenant Identity Scope & Authentication.
        app.UseRouting();
        app.UseMiddleware<PortalHostBoundaryMiddleware>();
        app.UseSensitiveResponseNoStore();
        app.UseMiddleware<PlatformAuditLogPermissionEnforcementMiddleware>();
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
                var requiresCsrfMarker =
                    isAuthenticated ||
                    isPreAuthMfaTarget ||
                    RequiresPreAuthCsrfMarker(context.Request.Path) ||
                    IsSensitiveAuthPath(context.Request.Path);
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
}
