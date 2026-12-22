using System.Security.Claims;

using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;

namespace RetailFlow.Api.Auth;

public static partial class AuthEndpoints
{
    private static async Task<IResult> BeginStoreTwoFactorSetupAsync(
        BeginTwoFactorSetupCommand command,
        HttpContext httpContext,
        IStoreRequestContextAccessor storeContextAccessor,
        IAccountRateLimiter accountRateLimiter,
        ClaimsPrincipal principal,
        IAuthService authService,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return TypedResults.Unauthorized();
        }

        var store = storeContextAccessor.Current;
        await accountRateLimiter.EnforceAsync(
            "mfa_setup",
            store?.StoreSlug ?? "platform",
            userId.ToString("N"),
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        var issuer = store is not null ? $"RetailFlow ({store.StoreSlug})" : "RetailFlow";
        var setup = await authService.BeginTwoFactorSetupAsync(userId, issuer, command, cancellationToken);
        return setup is not null
            ? TypedResults.Ok(setup)
            : TypedResults.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Two-factor setup rejected",
                detail: "Two-factor setup could not be initiated. Ensure your password is correct and MFA is not already enrolled.");
    }

    private static async Task<IResult> BeginPlatformTwoFactorSetupAsync(
        BeginTwoFactorSetupCommand command,
        HttpContext httpContext,
        IAccountRateLimiter accountRateLimiter,
        ClaimsPrincipal principal,
        IAuthService authService,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return TypedResults.Unauthorized();
        }

        await accountRateLimiter.EnforceAsync(
            "mfa_setup",
            "platform",
            userId.ToString("N"),
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        var setup = await authService.BeginTwoFactorSetupAsync(userId, "RetailFlow Platform", command, cancellationToken);
        return setup is not null
            ? TypedResults.Ok(setup)
            : TypedResults.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Two-factor setup rejected",
                detail: "Two-factor setup could not be initiated. Ensure your password is correct and MFA is not already enrolled.");
    }

    private static async Task<IResult> EnableTwoFactorAsync(
        EnableTwoFactorCommand command,
        HttpContext httpContext,
        IStoreRequestContextAccessor storeContextAccessor,
        IAccountRateLimiter accountRateLimiter,
        ClaimsPrincipal principal,
        IAuthService authService,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return TypedResults.Unauthorized();
        }

        await accountRateLimiter.EnforceAsync(
            "mfa_enable",
            storeContextAccessor.Current?.StoreSlug ?? "platform",
            userId.ToString("N"),
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        var recovery = await authService.EnableTwoFactorAsync(userId, command, cancellationToken);
        return recovery is not null
            ? TypedResults.Ok(recovery)
            : TypedResults.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Invalid verification code",
                detail: "The two-factor verification code is invalid, expired, or setup is not pending.");
    }

    private static async Task<IResult> BeginStoreTwoFactorReplacementAsync(
        BeginTwoFactorReplacementCommand command,
        HttpContext httpContext,
        IStoreRequestContextAccessor storeContextAccessor,
        IAccountRateLimiter accountRateLimiter,
        ClaimsPrincipal principal,
        IAuthService authService,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return TypedResults.Unauthorized();
        }

        var store = storeContextAccessor.Current;
        await accountRateLimiter.EnforceAsync(
            "mfa_replace_setup",
            store?.StoreSlug ?? "platform",
            userId.ToString("N"),
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        var issuer = store is not null ? $"RetailFlow ({store.StoreSlug})" : "RetailFlow";
        var setup = await authService.BeginTwoFactorReplacementAsync(userId, issuer, command, cancellationToken);
        return setup is not null
            ? TypedResults.Ok(setup)
            : TypedResults.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Authenticator replacement rejected",
                detail: "Step-up verification failed or MFA is not currently enabled.");
    }

    private static async Task<IResult> BeginPlatformTwoFactorReplacementAsync(
        BeginTwoFactorReplacementCommand command,
        HttpContext httpContext,
        IAccountRateLimiter accountRateLimiter,
        ClaimsPrincipal principal,
        IAuthService authService,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return TypedResults.Unauthorized();
        }

        await accountRateLimiter.EnforceAsync(
            "mfa_replace_setup",
            "platform",
            userId.ToString("N"),
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        var setup = await authService.BeginTwoFactorReplacementAsync(userId, "RetailFlow Platform", command, cancellationToken);
        return setup is not null
            ? TypedResults.Ok(setup)
            : TypedResults.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Authenticator replacement rejected",
                detail: "Step-up verification failed or MFA is not currently enabled.");
    }

    private static async Task<IResult> ConfirmTwoFactorReplacementAsync(
        ConfirmTwoFactorReplacementCommand command,
        HttpContext httpContext,
        IStoreRequestContextAccessor storeContextAccessor,
        IAccountRateLimiter accountRateLimiter,
        ClaimsPrincipal principal,
        IAuthService authService,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return TypedResults.Unauthorized();
        }

        await accountRateLimiter.EnforceAsync(
            "mfa_replace_confirm",
            storeContextAccessor.Current?.StoreSlug ?? "platform",
            userId.ToString("N"),
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        var recovery = await authService.ConfirmTwoFactorReplacementAsync(userId, command, cancellationToken);
        return recovery is not null
            ? TypedResults.Ok(recovery)
            : TypedResults.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Authenticator replacement failed",
                detail: "The verification code is invalid, expired, or replacement is not pending.");
    }

    private static async Task<IResult> DisableTwoFactorAsync(
        DisableTwoFactorCommand command,
        HttpContext httpContext,
        IStoreRequestContextAccessor storeContextAccessor,
        IAccountRateLimiter accountRateLimiter,
        ClaimsPrincipal principal,
        IAuthService authService,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return TypedResults.Unauthorized();
        }

        await accountRateLimiter.EnforceAsync(
            "mfa_disable",
            storeContextAccessor.Current?.StoreSlug ?? "platform",
            userId.ToString("N"),
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        var disabled = await authService.DisableTwoFactorAsync(userId, command, cancellationToken);
        return disabled
            ? TypedResults.NoContent()
            : TypedResults.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Disable two-factor failed",
                detail: "Step-up verification failed or MFA is not enabled.");
    }

    private static async Task<IResult> RegenerateRecoveryCodesAsync(
        RegenerateRecoveryCodesCommand command,
        HttpContext httpContext,
        IStoreRequestContextAccessor storeContextAccessor,
        IAccountRateLimiter accountRateLimiter,
        ClaimsPrincipal principal,
        IAuthService authService,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return TypedResults.Unauthorized();
        }

        await accountRateLimiter.EnforceAsync(
            "mfa_recovery_codes",
            storeContextAccessor.Current?.StoreSlug ?? "platform",
            userId.ToString("N"),
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        var recovery = await authService.RegenerateRecoveryCodesAsync(userId, command, cancellationToken);
        return recovery is not null
            ? TypedResults.Ok(recovery)
            : TypedResults.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Recovery code regeneration failed",
                detail: "Step-up TOTP verification failed or MFA is not enabled.");
    }
}
