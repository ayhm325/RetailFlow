using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Net.Http.Headers;
using RetailFlow.Api.Auth;
using RetailFlow.Api.Catalog;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.Hosting;

public static partial class ProductHostExtensions
{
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
            .WithMetadata(new PortalKindMetadata(PortalKind.Platform))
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
}
