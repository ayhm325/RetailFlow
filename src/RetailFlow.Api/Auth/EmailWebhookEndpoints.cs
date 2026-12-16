using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

using Microsoft.Extensions.Options;

using RetailFlow.Api.Hosting;
using RetailFlow.Application.Identity;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.Auth;

/// <summary>
/// Authenticated provider webhook endpoints for transactional email bounce/complaint suppression (D-06).
/// </summary>
public static class EmailWebhookEndpoints
{
    private static readonly HashSet<string> SuppressionEvents = new(StringComparer.OrdinalIgnoreCase)
    {
        "hard_bounce",
        "spam",
        "blocked",
        "unsubscribed"
    };

    public sealed record BrevoWebhookPayload(
        [property: JsonPropertyName("event")] string? Event,
        [property: JsonPropertyName("email")] string? Email,
        [property: JsonPropertyName("message-id")] string? MessageId,
        [property: JsonPropertyName("reason")] string? Reason);

    public static WebApplication MapEmailWebhookEndpoints(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapPost("/api/webhooks/email/brevo", HandleBrevoWebhookAsync)
            .WithTags("EmailWebhooks")
            .WithSensitiveNoStoreCacheControl()
            .WithName("HandleBrevoEmailWebhook");

        return app;
    }

    private static async Task<IResult> HandleBrevoWebhookAsync(
        BrevoWebhookPayload payload,
        HttpContext httpContext,
        IOptions<EmailSettings> emailSettings,
        IEmailSuppressionStore suppressionStore,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var configuredSecret = emailSettings.Value.BrevoWebhookSecret;
        if (string.IsNullOrWhiteSpace(configuredSecret))
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Webhook Not Configured",
                detail: "Brevo webhook authentication secret is not configured.");
        }

        if (!TryExtractBearerToken(httpContext.Request, out var providedToken) ||
            !FixedTimeEquals(providedToken, configuredSecret.Trim()))
        {
            RetailFlowTelemetry.AuthFailures.Add(1);
            loggerFactory.CreateLogger("RetailFlow.Audit.Security")
                .LogWarning("Audit: BrevoWebhookAuthenticationFailed Path={Path}", httpContext.Request.Path.Value);

            return TypedResults.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                detail: "Missing or invalid webhook authentication token.");
        }

        if (string.IsNullOrWhiteSpace(payload.Event) || string.IsNullOrWhiteSpace(payload.Email))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["payload"] = ["Both 'event' and 'email' are required."]
            });
        }

        var normalizedEvent = payload.Event.Trim().ToLowerInvariant();
        if (SuppressionEvents.Contains(normalizedEvent))
        {
            await suppressionStore.RecordSuppressionAsync(
                payload.Email,
                normalizedEvent,
                payload.MessageId,
                payload.Reason,
                cancellationToken);

            RetailFlowTelemetry.EmailDeliveryFailures.Add(1);
            loggerFactory.CreateLogger("RetailFlow.Audit.Security")
                .LogWarning(
                    "Audit: BrevoEmailSuppressed Event={Event} MessageId={MessageId}",
                    normalizedEvent,
                    RetailFlowTelemetry.RedactValue("messageId", payload.MessageId));

            return TypedResults.Ok(new { status = "processed", suppressed = true });
        }

        return TypedResults.Ok(new { status = "processed", suppressed = false });
    }

    private static bool TryExtractBearerToken(HttpRequest request, out string token)
    {
        var authHeader = request.Headers.Authorization.FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(authHeader) &&
            authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            var candidate = authHeader["Bearer ".Length..].Trim();
            if (!string.IsNullOrEmpty(candidate))
            {
                token = candidate;
                return true;
            }
        }

        token = string.Empty;
        return false;
    }

    private static bool FixedTimeEquals(string left, string right)
    {
        var leftBytes = Encoding.UTF8.GetBytes(left);
        var rightBytes = Encoding.UTF8.GetBytes(right);
        return CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
    }
}
