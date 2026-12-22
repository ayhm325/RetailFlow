using RetailFlow.Api.Hosting;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;

namespace RetailFlow.Api.Auth;

public static partial class AuthEndpoints
{
    private static async Task<IResult> RequestStorePasswordResetAsync(
        ForgotPasswordCommand command,
        HttpContext httpContext,
        IStoreRequestContextAccessor storeContextAccessor,
        IAccountRateLimiter accountRateLimiter,
        IAuthService authService,
        CancellationToken cancellationToken)
    {
        var store = storeContextAccessor.Current
            ?? throw new InvalidOperationException("Store context was not resolved.");

        await accountRateLimiter.EnforceAsync(
            "forgot_password",
            store.StoreSlug,
            command.Email,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        await authService.RequestPasswordResetAsync(command.Email, store.StoreSlug, cancellationToken);
        return TypedResults.Accepted((string?)null, new { message = "If the account exists, a password reset instruction has been sent." });
    }

    private static async Task<IResult> RequestPlatformPasswordResetAsync(
        ForgotPasswordCommand command,
        HttpContext httpContext,
        IAccountRateLimiter accountRateLimiter,
        IAuthService authService,
        CancellationToken cancellationToken)
    {
        await accountRateLimiter.EnforceAsync(
            "forgot_password",
            "platform",
            command.Email,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        await authService.RequestPasswordResetAsync(command.Email, null, cancellationToken);
        return TypedResults.Accepted((string?)null, new { message = "If the account exists, a password reset instruction has been sent." });
    }

    private static async Task<IResult> ResetPasswordAsync(
        ResetPasswordCommand command,
        HttpContext httpContext,
        IStoreRequestContextAccessor storeContextAccessor,
        IAccountRateLimiter accountRateLimiter,
        IAuthService authService,
        CancellationToken cancellationToken)
    {
        var scopeKey = storeContextAccessor.Current?.StoreSlug ?? "platform";
        await accountRateLimiter.EnforceAsync(
            "reset_password",
            scopeKey,
            command.Email,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        var succeeded = await authService.ResetPasswordAsync(command, cancellationToken);
        return succeeded
            ? TypedResults.NoContent()
            : TypedResults.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Password reset failed",
                detail: "The password reset request could not be completed.");
    }

    private static async Task<IResult> ConfirmEmailAsync(
        ConfirmEmailCommand command,
        HttpContext httpContext,
        IStoreRequestContextAccessor storeContextAccessor,
        IAccountRateLimiter accountRateLimiter,
        IAuthService authService,
        CancellationToken cancellationToken)
    {
        var scopeKey = storeContextAccessor.Current?.StoreSlug ?? "platform";
        await accountRateLimiter.EnforceAsync(
            "confirm_email",
            scopeKey,
            command.UserId.ToString("N"),
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        var confirmed = await authService.ConfirmEmailAsync(command, cancellationToken);
        return confirmed
            ? TypedResults.NoContent()
            : TypedResults.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Email confirmation failed",
                detail: "The email confirmation token is invalid or expired.");
    }

    private static async Task<IResult> ResendStoreConfirmationAsync(
        ResendConfirmationCommand command,
        HttpContext httpContext,
        IStoreRequestContextAccessor storeContextAccessor,
        IAccountRateLimiter accountRateLimiter,
        IAuthService authService,
        CancellationToken cancellationToken)
    {
        var store = storeContextAccessor.Current
            ?? throw new InvalidOperationException("Store context was not resolved.");

        await accountRateLimiter.EnforceAsync(
            "resend_confirmation",
            store.StoreSlug,
            command.Email,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        await authService.RequestEmailConfirmationAsync(command.Email, store.StoreSlug, cancellationToken);
        return TypedResults.Accepted((string?)null, new { message = "If the account is eligible, a confirmation email has been sent." });
    }

    private static async Task<IResult> ResendPlatformConfirmationAsync(
        ResendConfirmationCommand command,
        HttpContext httpContext,
        IAccountRateLimiter accountRateLimiter,
        IAuthService authService,
        CancellationToken cancellationToken)
    {
        await accountRateLimiter.EnforceAsync(
            "resend_confirmation",
            "platform",
            command.Email,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        await authService.RequestEmailConfirmationAsync(command.Email, null, cancellationToken);
        return TypedResults.Accepted((string?)null, new { message = "If the account is eligible, a confirmation email has been sent." });
    }

    private static IResult ConflictActiveSessionRequired() => TypedResults.Problem(
        statusCode: StatusCodes.Status409Conflict,
        title: "Active session exists",
        detail: "Sign out of the current session before signing in or registering another account.");

    private static IResult MapFailedSignIn(AuthSignInOutcome outcome)
    {
        RetailFlowTelemetry.AuthFailures.Add(1);
        return outcome switch
        {
            AuthSignInOutcome.RequiresTwoFactor => TypedResults.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Two-factor authentication required",
                detail: "A valid two-factor authentication code or recovery code is required."),
            _ => TypedResults.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Invalid credentials",
                detail: "Email or password is invalid.")
        };
    }
}
