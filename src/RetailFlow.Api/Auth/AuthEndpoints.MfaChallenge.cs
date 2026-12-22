using Microsoft.AspNetCore.DataProtection;

using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;

namespace RetailFlow.Api.Auth;

public static partial class AuthEndpoints
{
    private static async Task<IResult> GetMerchantMfaChallengeAsync(
        HttpContext httpContext,
        IStoreRequestContextAccessor storeContextAccessor,
        IDataProtectionProvider dataProtectionProvider,
        IAuthService authService,
        CancellationToken cancellationToken)
    {
        var store = storeContextAccessor.Current
            ?? throw new InvalidOperationException("Store context was not resolved.");

        if (!MfaChallengeCookieHelper.TryReadCookie(httpContext, dataProtectionProvider, out var payload, out var tokenHash) ||
            payload is null)
        {
            MfaChallengeCookieHelper.DeleteCookie(httpContext);
            return TypedResults.Ok(new MfaChallengeStatusDto(false, null, null));
        }

        if (payload.StoreId != store.StoreId)
        {
            // Do not destroy Store A's pending challenge cookie when visiting Store B.
            return TypedResults.Ok(new MfaChallengeStatusDto(false, null, null));
        }

        var status = await authService.ValidateMfaChallengeAsync(
            payload.ChallengeId,
            tokenHash,
            store.StoreId,
            cancellationToken);

        if (!status.Active)
        {
            MfaChallengeCookieHelper.DeleteCookie(httpContext);
        }

        return TypedResults.Ok(status);
    }

    private static async Task<IResult> BeginMerchantMfaSetupFromChallengeAsync(
        HttpContext httpContext,
        IStoreRequestContextAccessor storeContextAccessor,
        IAccountRateLimiter accountRateLimiter,
        IDataProtectionProvider dataProtectionProvider,
        IAuthService authService,
        CancellationToken cancellationToken)
    {
        var store = storeContextAccessor.Current
            ?? throw new InvalidOperationException("Store context was not resolved.");

        if (!MfaChallengeCookieHelper.TryReadCookie(httpContext, dataProtectionProvider, out var payload, out var tokenHash) ||
            payload is null ||
            payload.StoreId != store.StoreId)
        {
            MfaChallengeCookieHelper.DeleteCookie(httpContext);
            return TypedResults.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "MFA challenge invalid",
                detail: "Your MFA setup session has expired or is invalid. Please sign in again.",
                extensions: new Dictionary<string, object?> { ["code"] = "MFA_CHALLENGE_INVALID" });
        }

        await accountRateLimiter.EnforceAsync(
            "mfa_setup",
            store.StoreSlug,
            payload.UserId.ToString("N"),
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        var setup = await authService.BeginMerchantMfaSetupFromChallengeAsync(
            payload.ChallengeId,
            tokenHash,
            store.StoreId,
            $"RetailFlow ({store.StoreSlug})",
            cancellationToken);

        if (setup is null)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "MFA setup rejected",
                detail: "Your MFA setup session is invalid or expired. Please sign in again.",
                extensions: new Dictionary<string, object?> { ["code"] = "MFA_CHALLENGE_INVALID" });
        }

        return TypedResults.Ok(setup);
    }

    private static async Task<IResult> CompleteMerchantMfaEnrollmentFromChallengeAsync(
        EnableTwoFactorCommand command,
        HttpContext httpContext,
        IStoreRequestContextAccessor storeContextAccessor,
        IAccountRateLimiter accountRateLimiter,
        IDataProtectionProvider dataProtectionProvider,
        IAuthService authService,
        CancellationToken cancellationToken)
    {
        var store = storeContextAccessor.Current
            ?? throw new InvalidOperationException("Store context was not resolved.");

        if (!MfaChallengeCookieHelper.TryReadCookie(httpContext, dataProtectionProvider, out var payload, out var tokenHash) ||
            payload is null ||
            payload.StoreId != store.StoreId)
        {
            MfaChallengeCookieHelper.DeleteCookie(httpContext);
            return TypedResults.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "MFA challenge invalid",
                detail: "Your MFA setup session has expired or is invalid. Please sign in again.",
                extensions: new Dictionary<string, object?> { ["code"] = "MFA_CHALLENGE_INVALID" });
        }

        await accountRateLimiter.EnforceAsync(
            "mfa_verify",
            store.StoreSlug,
            payload.UserId.ToString("N"),
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        var (completion, errorCode) = await authService.CompleteMerchantMfaEnrollmentFromChallengeAsync(
            payload.ChallengeId,
            tokenHash,
            store.StoreId,
            command.Code,
            cancellationToken);

        if (completion is null)
        {
            if (errorCode is "MFA_CHALLENGE_INVALID" or "MFA_SETUP_EXPIRED" or "MFA_LOCKED_OUT")
            {
                if (errorCode == "MFA_CHALLENGE_INVALID")
                {
                    MfaChallengeCookieHelper.DeleteCookie(httpContext);
                }

                return TypedResults.Problem(
                    statusCode: errorCode == "MFA_LOCKED_OUT" ? StatusCodes.Status423Locked : StatusCodes.Status401Unauthorized,
                    title: "MFA enrollment failed",
                    detail: errorCode == "MFA_LOCKED_OUT"
                        ? "Too many invalid verification attempts. Please wait and try again later."
                        : errorCode == "MFA_SETUP_EXPIRED"
                            ? "The authenticator setup key has expired. Please restart setup."
                            : "Your MFA challenge has expired or is invalid. Please sign in again.",
                    extensions: new Dictionary<string, object?> { ["code"] = errorCode });
            }

            return TypedResults.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Invalid verification code",
                detail: "The verification code is invalid. Check your authenticator app and try again.",
                extensions: new Dictionary<string, object?> { ["code"] = errorCode ?? "MFA_INVALID_CODE" });
        }

        MfaChallengeCookieHelper.DeleteCookie(httpContext);
        return TypedResults.Ok(completion);
    }

    private static async Task<IResult> VerifyMerchantMfaChallengeAsync(
        VerifyMfaChallengeCommand command,
        HttpContext httpContext,
        IStoreRequestContextAccessor storeContextAccessor,
        IAccountRateLimiter accountRateLimiter,
        IDataProtectionProvider dataProtectionProvider,
        IAuthService authService,
        CancellationToken cancellationToken)
    {
        var store = storeContextAccessor.Current
            ?? throw new InvalidOperationException("Store context was not resolved.");

        if (!MfaChallengeCookieHelper.TryReadCookie(httpContext, dataProtectionProvider, out var payload, out var tokenHash) ||
            payload is null ||
            payload.StoreId != store.StoreId)
        {
            MfaChallengeCookieHelper.DeleteCookie(httpContext);
            return TypedResults.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "MFA challenge invalid",
                detail: "Your MFA verification session has expired or is invalid. Please sign in again.",
                extensions: new Dictionary<string, object?> { ["code"] = "MFA_CHALLENGE_INVALID" });
        }

        await accountRateLimiter.EnforceAsync(
            "mfa_verify",
            store.StoreSlug,
            payload.UserId.ToString("N"),
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        var (result, errorCode) = await authService.VerifyMerchantMfaChallengeAsync(
            payload.ChallengeId,
            tokenHash,
            store.StoreId,
            command,
            cancellationToken);

        if (result.Outcome != AuthSignInOutcome.Succeeded || result.User is null)
        {
            if (errorCode is "MFA_CHALLENGE_INVALID" or "MFA_SETUP_REQUIRED")
            {
                MfaChallengeCookieHelper.DeleteCookie(httpContext);
            }

            var statusCode = errorCode switch
            {
                "MFA_LOCKED_OUT" => StatusCodes.Status423Locked,
                "MFA_INVALID_CODE" => StatusCodes.Status400BadRequest,
                _ => StatusCodes.Status401Unauthorized
            };

            return TypedResults.Problem(
                statusCode: statusCode,
                title: "MFA verification failed",
                detail: errorCode switch
                {
                    "MFA_LOCKED_OUT" => "Too many invalid verification attempts. Please wait and try again later.",
                    "MFA_INVALID_CODE" => "The authentication or recovery code is invalid.",
                    _ => "Your MFA verification session has expired or is invalid. Please sign in again."
                },
                extensions: new Dictionary<string, object?> { ["code"] = errorCode ?? "MFA_INVALID_CODE" });
        }

        MfaChallengeCookieHelper.DeleteCookie(httpContext);
        return TypedResults.Ok(result.User);
    }

    private static async Task<IResult> CancelMerchantMfaChallengeAsync(
        HttpContext httpContext,
        IStoreRequestContextAccessor storeContextAccessor,
        IDataProtectionProvider dataProtectionProvider,
        IAuthService authService,
        CancellationToken cancellationToken)
    {
        var store = storeContextAccessor.Current;
        if (store is not null &&
            MfaChallengeCookieHelper.TryReadCookie(httpContext, dataProtectionProvider, out var payload, out var tokenHash) &&
            payload is not null &&
            payload.StoreId == store.StoreId)
        {
            await authService.CancelMfaChallengeAsync(payload.ChallengeId, tokenHash, store.StoreId, cancellationToken);
        }

        MfaChallengeCookieHelper.DeleteCookie(httpContext);
        return TypedResults.NoContent();
    }
}
