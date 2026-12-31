using System.Diagnostics;

using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

using RetailFlow.Api.Auth;
using RetailFlow.Application.Catalog;
using RetailFlow.Application.Common;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Orders;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Orders;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.Hosting;

/// <summary>
/// Centralized RFC 9457 ProblemDetails exception handler.
/// Translates unexpected infrastructure/application faults into sanitized 500/503 responses
/// without exposing SQL details, stack traces, or internal paths.
/// </summary>
public sealed class RetailFlowExceptionHandler : IExceptionHandler
{
    private readonly ILogger<RetailFlowExceptionHandler> _logger;

    public RetailFlowExceptionHandler(ILogger<RetailFlowExceptionHandler> logger)
    {
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            _logger.LogInformation("Request was cancelled by client for Path={Path}.", SanitizeForLog(httpContext.Request.Path.Value));
            httpContext.Response.StatusCode = 499;
            return true;
        }

        var traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;

        if (exception is OrderStateConflictException)
        {
            return await WriteProblemDetailsAsync(
                httpContext,
                exception,
                StatusCodes.Status409Conflict,
                "Conflict",
                "The requested operation is not valid for the current order state. Refresh the order and try again.",
                "order_state_conflict",
                traceId,
                isWarning: true);
        }

        if (exception is SessionRenewalRejectedException)
        {
            ExpireApplicationSessionCookie(httpContext);
            return await WriteProblemDetailsAsync(
                httpContext,
                exception,
                StatusCodes.Status401Unauthorized,
                "Unauthorized",
                "The session is no longer valid or has been revoked.",
                "session_renewal_rejected",
                traceId,
                isWarning: true);
        }

        if (exception is SessionRenewalConflictException)
        {
            ExpireApplicationSessionCookie(httpContext);
            return await WriteProblemDetailsAsync(
                httpContext,
                exception,
                StatusCodes.Status409Conflict,
                "Conflict",
                "The session state changed concurrently. Please re-authenticate and retry.",
                "session_renewal_conflict",
                traceId,
                isWarning: true);
        }

        if (exception is OrderConcurrencyConflictException)
        {
            return await WriteProblemDetailsAsync(
                httpContext,
                exception,
                StatusCodes.Status409Conflict,
                "Conflict",
                "The order or its inventory changed while the operation was in progress. Refresh the order and retry if appropriate.",
                "order_concurrency_conflict",
                traceId,
                isWarning: true);
        }

        if (exception is OrderPreconditionException preconditionEx)
        {
            return await WriteProblemDetailsAsync(
                httpContext,
                exception,
                preconditionEx.IsMissingPrecondition
                    ? StatusCodes.Status428PreconditionRequired
                    : StatusCodes.Status412PreconditionFailed,
                preconditionEx.IsMissingPrecondition ? "Precondition Required" : "Precondition Failed",
                preconditionEx.Message,
                preconditionEx.IsMissingPrecondition ? "precondition_required" : "order_precondition_failed",
                traceId,
                isWarning: true);
        }

        if (exception is AmbiguousIdentityLookupException ambiguousEx)
        {
            return await WriteProblemDetailsAsync(
                httpContext,
                exception,
                StatusCodes.Status409Conflict,
                "Ambiguous Identity Lookup",
                ambiguousEx.Message,
                "ambiguous_identity_lookup",
                traceId,
                isWarning: true);
        }

        if (exception is OrderIdempotencyPayloadMismatchException)
        {
            return await WriteProblemDetailsAsync(
                httpContext,
                exception,
                StatusCodes.Status422UnprocessableEntity,
                "Idempotency Key Payload Mismatch",
                exception.Message,
                "order_retry_payload_mismatch",
                traceId,
                isWarning: true);
        }

        if (exception is IdempotencyPayloadMismatchException)
        {
            return await WriteProblemDetailsAsync(
                httpContext,
                exception,
                StatusCodes.Status422UnprocessableEntity,
                "Idempotency Key Payload Mismatch",
                exception.Message,
                "idempotency_payload_mismatch",
                traceId,
                isWarning: true);
        }

        if (exception is InventoryCountLockActiveException countLockEx)
        {
            return await WriteProblemDetailsAsync(
                httpContext,
                countLockEx,
                StatusCodes.Status409Conflict,
                "Conflict",
                countLockEx.Message,
                "inventory_count_lock_active",
                traceId,
                isWarning: true);
        }

        if (exception is InventoryOnHandBelowReservedException)
        {
            return await WriteProblemDetailsAsync(
                httpContext,
                exception,
                StatusCodes.Status409Conflict,
                "Conflict",
                "The requested on-hand quantity cannot be lower than the currently reserved quantity.",
                "inventory_reservation_conflict",
                traceId,
                isWarning: true);
        }

        if (exception is InventoryConcurrencyConflictException)
        {
            return await WriteProblemDetailsAsync(
                httpContext,
                exception,
                StatusCodes.Status409Conflict,
                "Conflict",
                "Inventory changed while the update was in progress. Refresh the inventory and retry.",
                "inventory_concurrency_conflict",
                traceId,
                isWarning: true);
        }

        if (exception is RateLimitExceededException rateLimitEx)
        {
            RetailFlowTelemetry.RateLimitRejections.Add(1);
            if (rateLimitEx.RetryAfterSeconds is { } retryAfter)
            {
                httpContext.Response.Headers.RetryAfter = retryAfter.ToString();
            }

            return await WriteProblemDetailsAsync(
                httpContext,
                exception,
                StatusCodes.Status429TooManyRequests,
                "Too Many Requests",
                "Rate limit exceeded. Please retry later.",
                "rate_limit_exceeded",
                traceId,
                isWarning: true);
        }

        if (exception is RateLimitServiceUnavailableException)
        {
            RetailFlowTelemetry.RateLimitServiceUnavailable.Add(1);
            LogSecurityDependencyFailure(httpContext, "DistributedRateLimiter", "rate_limit_unavailable", traceId);
            httpContext.Response.Headers.RetryAfter = "5";
            return await WriteProblemDetailsAsync(
                httpContext,
                exception,
                StatusCodes.Status503ServiceUnavailable,
                "Service Unavailable",
                "Rate limiting protection is temporarily unavailable. Please retry shortly.",
                "rate_limit_unavailable",
                traceId,
                isWarning: false);
        }

        if (exception is PasswordScreeningUnavailableException)
        {
            LogSecurityDependencyFailure(httpContext, "PasswordCompromiseScreening", "password_screening_unavailable", traceId);
            httpContext.Response.Headers.RetryAfter = HibpCircuitBreaker.OpenDurationSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return await WriteProblemDetailsAsync(
                httpContext,
                exception,
                StatusCodes.Status503ServiceUnavailable,
                "Service Unavailable",
                "Password compromise screening is temporarily unavailable. Please retry after the indicated interval.",
                "password_screening_unavailable",
                traceId,
                isWarning: false);
        }

        if (exception is IdentityOperationException identityEx)
        {
            return await WriteProblemDetailsAsync(
                httpContext,
                exception,
                identityEx.IsConflict ? StatusCodes.Status409Conflict : StatusCodes.Status400BadRequest,
                identityEx.IsConflict ? "Conflict" : "Validation Failed",
                identityEx.Message,
                identityEx.IsConflict ? "identity_conflict" : "validation_error",
                traceId,
                isWarning: true);
        }

        if (exception is UnauthorizedAccessException)
        {
            return await WriteProblemDetailsAsync(
                httpContext,
                exception,
                StatusCodes.Status403Forbidden,
                "Forbidden",
                "You are not authorized to perform this operation.",
                "forbidden",
                traceId,
                isWarning: true);
        }

        if (exception is StoreOperationException storeEx)
        {
            return await WriteProblemDetailsAsync(
                httpContext,
                exception,
                storeEx.IsConflict ? StatusCodes.Status409Conflict : StatusCodes.Status400BadRequest,
                storeEx.IsConflict ? "Conflict" : "Validation Failed",
                storeEx.Message,
                storeEx.IsConflict ? "store_conflict" : "validation_error",
                traceId,
                isWarning: true);
        }

        if (exception is BadHttpRequestException badRequestEx)
        {
            var badStatus = badRequestEx.StatusCode is StatusCodes.Status413PayloadTooLarge
                ? StatusCodes.Status413PayloadTooLarge
                : StatusCodes.Status400BadRequest;
            return await WriteProblemDetailsAsync(
                httpContext,
                exception,
                badStatus,
                badStatus == StatusCodes.Status413PayloadTooLarge ? "Payload Too Large" : "Bad Request",
                badStatus == StatusCodes.Status413PayloadTooLarge
                    ? "The request payload exceeds the maximum allowed size."
                    : "The request body or parameters are malformed.",
                badStatus == StatusCodes.Status413PayloadTooLarge ? "payload_too_large" : "bad_request",
                traceId,
                isWarning: true);
        }

        if (exception is ArgumentException argEx)
        {
            return await WriteProblemDetailsAsync(
                httpContext,
                exception,
                StatusCodes.Status400BadRequest,
                "Validation Failed",
                "One or more request parameters are invalid.",
                "validation_error",
                traceId,
                isWarning: true);
        }

        if (exception is DbUpdateConcurrencyException)
        {
            return await WriteProblemDetailsAsync(
                httpContext,
                exception,
                StatusCodes.Status409Conflict,
                "Conflict",
                "The resource was modified concurrently. Refresh and retry.",
                "concurrency_conflict",
                traceId,
                isWarning: true);
        }

        if (IsUniqueConstraintViolation(exception))
        {
            return await WriteProblemDetailsAsync(
                httpContext,
                exception,
                StatusCodes.Status409Conflict,
                "Conflict",
                "A record with the same unique identifier already exists.",
                "unique_constraint_conflict",
                traceId,
                isWarning: true);
        }

        var isTransientDb = IsTransientDatabaseFailure(exception);
        var status = isTransientDb ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status500InternalServerError;
        var code = isTransientDb ? "service_unavailable" : "internal_server_error";

        return await WriteProblemDetailsAsync(
            httpContext,
            exception,
            status,
            isTransientDb ? "Service Temporarily Unavailable" : "An unexpected error occurred",
            isTransientDb
                ? "A required dependency is temporarily unavailable. Please retry shortly."
                : "An unexpected internal error occurred while processing the request.",
            code,
            traceId,
            isWarning: false);
    }

    private async ValueTask<bool> WriteProblemDetailsAsync(
        HttpContext httpContext,
        Exception exception,
        int status,
        string title,
        string detail,
        string code,
        string traceId,
        bool isWarning)
    {
        if (isWarning)
        {
            _logger.LogWarning(
                exception,
                "Handled conflict exception mapped to HTTP {StatusCode} Code={ErrorCode} TraceId={TraceId} Path={Path}.",
                status,
                code,
                SanitizeForLog(traceId),
                SanitizeForLog(httpContext.Request.Path.Value));
        }
        else
        {
            _logger.LogError(
                exception,
                "Unhandled exception mapped to HTTP {StatusCode} Code={ErrorCode} TraceId={TraceId} Path={Path}.",
                status,
                code,
                SanitizeForLog(traceId),
                SanitizeForLog(httpContext.Request.Path.Value));
        }

        httpContext.Response.StatusCode = status;
        var problemDetailsService = httpContext.RequestServices.GetService<IProblemDetailsService>();
        if (problemDetailsService is not null)
        {
            return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
            {
                HttpContext = httpContext,
                Exception = exception,
                ProblemDetails = new ProblemDetails
                {
                    Type = "about:blank",
                    Status = status,
                    Title = title,
                    Detail = detail,
                    Instance = httpContext.Request.Path,
                    Extensions =
                    {
                        ["code"] = code,
                        ["traceId"] = traceId
                    }
                }
            });
        }

        return false;
    }

    private static void LogSecurityDependencyFailure(
        HttpContext httpContext,
        string dependency,
        string errorCode,
        string traceId)
    {
        // Emit a minimal SIEM event; do not include exception text, request path, IP, or input values.
        httpContext.RequestServices
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger("RetailFlow.Audit.Security")
            .LogError(
                "Audit: SecurityDependencyUnavailable Dependency={Dependency} ErrorCode={ErrorCode} TraceId={TraceId}",
                dependency,
                errorCode,
                traceId);
    }

    private static void ExpireApplicationSessionCookie(HttpContext httpContext)
    {
        var cookieOptionsMonitor = httpContext.RequestServices.GetService<IOptionsMonitor<CookieAuthenticationOptions>>();
        var cookieOptions = cookieOptionsMonitor?.Get(IdentityConstants.ApplicationScheme);
        if (cookieOptions?.Cookie.Name is { Length: > 0 } cookieName)
        {
            cookieOptions.CookieManager.DeleteCookie(
                httpContext,
                cookieName,
                cookieOptions.Cookie.Build(httpContext));
        }
    }

    private static bool IsTransientDatabaseFailure(Exception ex)
    {
        for (var current = ex; current is not null; current = current.InnerException)
        {
            if (current is TimeoutException)
            {
                return true;
            }

            if (current is SqlException sqlEx &&
                sqlEx.Number is -2 or 53 or 4060 or 10928 or 10929 or 40197 or 40501 or 40613)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsUniqueConstraintViolation(Exception ex)
    {
        for (var current = ex; current is not null; current = current.InnerException)
        {
            if (current is SqlException sqlEx && sqlEx.Number is 2601 or 2627)
            {
                return true;
            }
        }

        return false;
    }

    private static string SanitizeForLog(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value
            .Replace("\r", string.Empty, StringComparison.Ordinal)
            .Replace("\n", string.Empty, StringComparison.Ordinal);
    }
}
