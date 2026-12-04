using Microsoft.Net.Http.Headers;

namespace RetailFlow.Api.Hosting;

/// <summary>
/// Marker metadata indicating that responses from the decorated endpoint or group
/// contain sensitive or session-bearing data and must emit <c>Cache-Control: no-store</c>
/// (OWASP ASVS 5.0.0 V14.3.2 / RFC 9111).
/// </summary>
internal sealed class SensitiveNoStoreMetadata;

public static class SensitiveResponseCachingExtensions
{
    /// <summary>
    /// Marks an endpoint or route group so that all responses (including early rejections
    /// and handled exceptions) emit <c>Cache-Control: no-store</c>.
    /// </summary>
    public static TBuilder WithSensitiveNoStoreCacheControl<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.WithMetadata(new SensitiveNoStoreMetadata());
    }

    /// <summary>
    /// Enforces <c>Cache-Control: no-store</c> for endpoints carrying <see cref="SensitiveNoStoreMetadata"/>.
    /// Must be registered after <c>UseRouting()</c> and before rate-limiting, authentication,
    /// CSRF, and authorization middleware so early rejections are also covered.
    /// </summary>
    public static IApplicationBuilder UseSensitiveResponseNoStore(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        return app.Use(async (context, next) =>
        {
            if (context.GetEndpoint()?.Metadata.GetMetadata<SensitiveNoStoreMetadata>() is not null)
            {
                context.Response.OnStarting(static state =>
                {
                    var httpContext = (HttpContext)state;
                    var existing = httpContext.Response.Headers.CacheControl.ToString();
                    if (string.IsNullOrWhiteSpace(existing) ||
                        !CacheControlHeaderValue.TryParse(existing, out var parsed) ||
                        !parsed.NoStore ||
                        parsed.Public ||
                        parsed.Private ||
                        parsed.MaxAge.HasValue ||
                        parsed.SharedMaxAge.HasValue)
                    {
                        httpContext.Response.Headers.CacheControl = "no-store";
                    }

                    return Task.CompletedTask;
                }, context);
            }

            await next();
        });
    }
}
