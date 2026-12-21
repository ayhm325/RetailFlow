using System.Diagnostics;

namespace RetailFlow.Api.Hosting;

/// <summary>
/// Propagates or generates a safe X-Correlation-ID header and enriches ILogger scopes with CorrelationId and TraceId.
/// </summary>
public sealed class CorrelationIdMiddleware
{
    public const string HeaderName = "X-Correlation-ID";
    private const int MaxCorrelationIdLength = 128;

    private readonly RequestDelegate _next;
    private readonly ILogger<CorrelationIdMiddleware> _logger;

    public CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var incoming = context.Request.Headers[HeaderName].FirstOrDefault();
        var correlationId = IsValidCorrelationId(incoming)
            ? incoming!.Trim()
            : Activity.Current?.Id ?? context.TraceIdentifier;

        context.Response.OnStarting(() =>
        {
            context.Response.Headers.TryAdd(HeaderName, correlationId);
            return Task.CompletedTask;
        });

        var safeCorrelationId = correlationId
            .Replace("\r", string.Empty, StringComparison.Ordinal)
            .Replace("\n", string.Empty, StringComparison.Ordinal);

        using (_logger.BeginScope(new Dictionary<string, object?>
        {
            ["CorrelationId"] = safeCorrelationId,
            ["TraceId"] = Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier
        }))
        {
            await _next(context);
        }
    }

    private static bool IsValidCorrelationId(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > MaxCorrelationIdLength)
        {
            return false;
        }

        foreach (var ch in trimmed)
        {
            if (char.IsControl(ch) || (!char.IsAsciiLetterOrDigit(ch) && ch is not ('-' or '_' or '.' or ':' or '/')))
            {
                return false;
            }
        }

        return true;
    }
}
