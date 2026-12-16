using System.Security.Claims;

using Microsoft.AspNetCore.DataProtection;

using RetailFlow.Api.Catalog;
using RetailFlow.Api.Hosting;
using RetailFlow.Api.Merchant;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.Auth;

public sealed class PreAuthMfaCsrfMetadata;

public static class AuthEndpoints
{
    public static WebApplication MapAuthEndpoints(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var storeAuth = app.MapGroup("/api/stores/{slug}/auth")
            .WithTags("StoreAuth")
            .WithMetadata(new IdentityScopeMetadata(IdentityScopeType.Store))
            .WithSensitiveNoStoreCacheControl()
            .AddEndpointFilter<StoreResolutionEndpointFilter>();

        storeAuth.MapPost("/register", RegisterCustomerAsync)
            .WithName("RegisterStoreCustomer");

        storeAuth.MapPost("/accept-invitation", AcceptMerchantInvitationAsync)
            .WithName("AcceptMerchantInvitation");

        storeAuth.MapPost("/login", LoginStoreUserAsync)
            .WithName("LoginStoreUser");

        storeAuth.MapPost("/logout", (Delegate)LogoutAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("LogoutStoreUser");

        storeAuth.MapGet("/me", GetCurrentUserAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("GetCurrentStoreUser");

        storeAuth.MapPost("/change-password", ChangePasswordAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("ChangeStorePassword");

        storeAuth.MapGet("/sessions", GetActiveSessionsAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("GetStoreUserSessions");

        storeAuth.MapPost("/sessions/revoke-all", RevokeAllSessionsAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("RevokeStoreUserSessions");

        storeAuth.MapPost("/forgot-password", RequestStorePasswordResetAsync)
            .WithName("ForgotStorePassword");

        storeAuth.MapPost("/reset-password", ResetPasswordAsync)
            .WithName("ResetStorePassword");

        storeAuth.MapPost("/confirm-email", ConfirmEmailAsync)
            .WithName("ConfirmStoreEmail");

        storeAuth.MapPost("/resend-confirmation", ResendStoreConfirmationAsync)
            .WithName("ResendStoreConfirmation");

        storeAuth.MapPost("/2fa/setup", BeginStoreTwoFactorSetupAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("SetupStoreTwoFactor");

        storeAuth.MapPost("/2fa/enable", EnableTwoFactorAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("EnableStoreTwoFactor");

        storeAuth.MapPost("/2fa/replace/setup", BeginStoreTwoFactorReplacementAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("BeginReplaceStoreTwoFactor");

        storeAuth.MapPost("/2fa/replace/confirm", ConfirmTwoFactorReplacementAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("ConfirmReplaceStoreTwoFactor");

        storeAuth.MapPost("/2fa/disable", DisableTwoFactorAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("DisableStoreTwoFactor");

        storeAuth.MapPost("/2fa/recovery-codes", RegenerateRecoveryCodesAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("RegenerateStoreRecoveryCodes");

        storeAuth.MapGet("/mfa/challenge", GetMerchantMfaChallengeAsync)
            .WithName("GetMerchantMfaChallenge");

        storeAuth.MapPost("/mfa/enroll/setup", BeginMerchantMfaSetupFromChallengeAsync)
            .WithMetadata(new PreAuthMfaCsrfMetadata())
            .WithName("BeginMerchantMfaSetupFromChallenge");

        storeAuth.MapPost("/mfa/enroll/verify", CompleteMerchantMfaEnrollmentFromChallengeAsync)
            .WithMetadata(new PreAuthMfaCsrfMetadata())
            .WithName("CompleteMerchantMfaEnrollmentFromChallenge");

        storeAuth.MapPost("/mfa/verify", VerifyMerchantMfaChallengeAsync)
            .WithMetadata(new PreAuthMfaCsrfMetadata())
            .WithName("VerifyMerchantMfaChallenge");

        storeAuth.MapPost("/mfa/cancel", CancelMerchantMfaChallengeAsync)
            .WithMetadata(new PreAuthMfaCsrfMetadata())
            .WithName("CancelMerchantMfaChallenge");

        var platformAuth = app.MapGroup("/api/platform/auth")
            .WithTags("PlatformAuth")
            .WithMetadata(new IdentityScopeMetadata(IdentityScopeType.Platform))
            .WithSensitiveNoStoreCacheControl();

        platformAuth.MapPost("/login", LoginPlatformAdminAsync)
            .WithName("LoginPlatformAdmin");

        platformAuth.MapPost("/logout", (Delegate)LogoutAsync)
            .RequireAuthorization("PlatformAdminEnrollment")
            .WithName("LogoutPlatformAdmin");

        platformAuth.MapGet("/me", GetCurrentPlatformAdminAsync)
            .RequireAuthorization("PlatformAdminEnrollment")
            .WithName("GetCurrentPlatformAdmin");

        platformAuth.MapPost("/change-password", ChangePasswordAsync)
            .RequireAuthorization("PlatformAdminEnrollment")
            .WithName("ChangePlatformAdminPassword");

        platformAuth.MapGet("/sessions", GetActiveSessionsAsync)
            .RequireAuthorization("PlatformAdminEnrollment")
            .WithName("GetPlatformAdminSessions");

        platformAuth.MapPost("/sessions/revoke-all", RevokeAllSessionsAsync)
            .RequireAuthorization("PlatformAdminEnrollment")
            .WithName("RevokePlatformAdminSessions");

        platformAuth.MapPost("/forgot-password", RequestPlatformPasswordResetAsync)
            .WithName("ForgotPlatformPassword");

        platformAuth.MapPost("/reset-password", ResetPasswordAsync)
            .WithName("ResetPlatformPassword");

        platformAuth.MapPost("/confirm-email", ConfirmEmailAsync)
            .WithName("ConfirmPlatformEmail");

        platformAuth.MapPost("/resend-confirmation", ResendPlatformConfirmationAsync)
            .WithName("ResendPlatformConfirmation");

        platformAuth.MapPost("/2fa/setup", BeginPlatformTwoFactorSetupAsync)
            .RequireAuthorization("PlatformAdminEnrollment")
            .WithName("SetupPlatformTwoFactor");

        platformAuth.MapPost("/2fa/enable", EnableTwoFactorAsync)
            .RequireAuthorization("PlatformAdminEnrollment")
            .WithName("EnablePlatformTwoFactor");

        platformAuth.MapPost("/2fa/replace/setup", BeginPlatformTwoFactorReplacementAsync)
            .RequireAuthorization("PlatformAdmin")
            .WithName("BeginReplacePlatformTwoFactor");

        platformAuth.MapPost("/2fa/replace/confirm", ConfirmTwoFactorReplacementAsync)
            .RequireAuthorization("PlatformAdmin")
            .WithName("ConfirmReplacePlatformTwoFactor");

        platformAuth.MapPost("/2fa/disable", DisableTwoFactorAsync)
            .RequireAuthorization("PlatformAdmin")
            .WithName("DisablePlatformTwoFactor");

        platformAuth.MapPost("/2fa/recovery-codes", RegenerateRecoveryCodesAsync)
            .RequireAuthorization("PlatformAdmin")
            .WithName("RegeneratePlatformRecoveryCodes");

        return app;
    }

    private static async Task<IResult> AcceptMerchantInvitationAsync(
        AcceptMerchantInvitationCommand command,
        HttpContext httpContext,
        IStoreRequestContextAccessor storeContextAccessor,
        IAccountRateLimiter accountRateLimiter,
        IAuthService authService,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var store = storeContextAccessor.Current
            ?? throw new InvalidOperationException("Store context was not resolved.");

        await accountRateLimiter.EnforceAsync(
            "accept_invitation",
            store.StoreSlug,
            null,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        var user = await authService.AcceptMerchantInvitationAsync(store.StoreId, command, cancellationToken);
        loggerFactory.CreateLogger("RetailFlow.Audit.Auth")
            .LogInformation(
                "Audit: MerchantInvitationAccepted StoreId={StoreId} UserId={UserId}",
                store.StoreId,
                user.UserId);

        return TypedResults.Ok(user);
    }

    private static async Task<IResult> RegisterCustomerAsync(
        RegisterCustomerCommand command,
        HttpContext httpContext,
        IStoreRequestContextAccessor storeContextAccessor,
        IAccountRateLimiter accountRateLimiter,
        IAuthService authService,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        if (httpContext.User.Identity?.IsAuthenticated == true)
        {
            return ConflictActiveSessionRequired();
        }

        var store = storeContextAccessor.Current
            ?? throw new InvalidOperationException("Store context was not resolved.");

        await accountRateLimiter.EnforceAsync(
            "register",
            store.StoreSlug,
            command.Email,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        var user = await authService.RegisterCustomerAsync(store.StoreId, command, cancellationToken);
        if (user is not null)
        {
            loggerFactory.CreateLogger("RetailFlow.Audit.Auth")
                .LogInformation("Audit: CustomerRegistered StoreId={StoreId} UserId={UserId}", store.StoreId, user.UserId);
        }

        return TypedResults.Ok(new { message = "If this address can be registered, further instructions will be sent." });
    }

    private static async Task<IResult> LoginStoreUserAsync(
        LoginCommand command,
        HttpContext httpContext,
        IStoreRequestContextAccessor storeContextAccessor,
        IAccountRateLimiter accountRateLimiter,
        IAuthService authService,
        IDataProtectionProvider dataProtectionProvider,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        if (httpContext.User.Identity?.IsAuthenticated == true)
        {
            return ConflictActiveSessionRequired();
        }

        var store = storeContextAccessor.Current
            ?? throw new InvalidOperationException("Store context was not resolved.");

        await accountRateLimiter.EnforceAsync(
            "login",
            store.StoreSlug,
            command.Email,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        using var activity = RetailFlowTelemetry.StartSecurityActivity("auth.store.login", store.StoreId);
        var logger = loggerFactory.CreateLogger("RetailFlow.Audit.Auth");
        var result = await authService.SignInStoreUserAsync(store.StoreId, command, cancellationToken);
        if (result.Outcome == AuthSignInOutcome.MfaEnrollmentRequired && result.MfaChallenge is not null)
        {
            MfaChallengeCookieHelper.IssueCookie(httpContext, dataProtectionProvider, result.MfaChallenge);
            logger.LogInformation(
                "Audit: MerchantOwnerMfaEnrollmentRequired StoreId={StoreId} ChallengeId={ChallengeId}",
                store.StoreId,
                result.MfaChallenge.ChallengeId);
            return TypedResults.Ok(new
            {
                mfaChallengeRequired = true,
                mfaChallengeType = "enrollment",
                expiresAtUtc = result.MfaChallenge.ExpiresAtUtc
            });
        }

        if (result.Outcome == AuthSignInOutcome.RequiresTwoFactor && result.MfaChallenge is not null)
        {
            MfaChallengeCookieHelper.IssueCookie(httpContext, dataProtectionProvider, result.MfaChallenge);
            logger.LogInformation(
                "Audit: MerchantOwnerMfaVerificationRequired StoreId={StoreId} ChallengeId={ChallengeId}",
                store.StoreId,
                result.MfaChallenge.ChallengeId);
            return TypedResults.Ok(new
            {
                mfaChallengeRequired = true,
                mfaChallengeType = "verification",
                expiresAtUtc = result.MfaChallenge.ExpiresAtUtc
            });
        }

        if (result.Outcome == AuthSignInOutcome.MfaEnrollmentRequired && result.User is not null)
        {
            logger.LogInformation(
                "Audit: MerchantOwnerMfaEnrollmentRequired StoreId={StoreId} UserId={UserId}",
                store.StoreId,
                result.User.UserId);
            return TypedResults.Ok(result.User);
        }

        if (result.Outcome != AuthSignInOutcome.Succeeded || result.User is null)
        {
            logger.LogWarning("Audit: StoreLoginFailed StoreId={StoreId} Outcome={Outcome}", store.StoreId, result.Outcome);
            return MapFailedSignIn(result.Outcome);
        }

        MfaChallengeCookieHelper.DeleteCookie(httpContext);
        logger.LogInformation(
            "Audit: StoreLoginSucceeded StoreId={StoreId} UserId={UserId} Role={Role}",
            store.StoreId,
            result.User.UserId,
            result.User.Role);
        return TypedResults.Ok(result.User);
    }

    private static async Task<IResult> LoginPlatformAdminAsync(
        LoginCommand command,
        HttpContext httpContext,
        IAccountRateLimiter accountRateLimiter,
        IAuthService authService,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        if (httpContext.User.Identity?.IsAuthenticated == true)
        {
            return ConflictActiveSessionRequired();
        }

        await accountRateLimiter.EnforceAsync(
            "login",
            "platform",
            command.Email,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        using var activity = RetailFlowTelemetry.StartSecurityActivity("auth.platform.login");
        var logger = loggerFactory.CreateLogger("RetailFlow.Audit.Auth");
        var result = await authService.SignInPlatformAdminAsync(command, cancellationToken);

        if (result.Outcome == AuthSignInOutcome.MfaEnrollmentRequired && result.User is not null)
        {
            logger.LogInformation("Audit: PlatformAdminMfaEnrollmentRequired UserId={UserId}", result.User.UserId);
            return TypedResults.Ok(result.User);
        }

        if (result.Outcome != AuthSignInOutcome.Succeeded || result.User is null)
        {
            logger.LogWarning("Audit: PlatformAdminLoginFailed Outcome={Outcome}", result.Outcome);
            return MapFailedSignIn(result.Outcome);
        }

        logger.LogInformation("Audit: PlatformAdminLoginSucceeded UserId={UserId}", result.User.UserId);
        return TypedResults.Ok(result.User);
    }

    private static async Task<IResult> LogoutAsync(
        HttpContext httpContext,
        IAuthService authService,
        CancellationToken cancellationToken)
    {
        await authService.SignOutAsync(cancellationToken);
        httpContext.Response.Headers["Clear-Site-Data"] = "\"cookies\", \"storage\"";
        return TypedResults.NoContent();
    }

    private static IResult GetCurrentUserAsync(
        IStoreRequestContextAccessor storeContextAccessor,
        ClaimsPrincipal principal)
    {
        var store = storeContextAccessor.Current
            ?? throw new InvalidOperationException("Store context was not resolved.");

        var storeIdClaim = principal.FindFirstValue("store_id");
        if (!Guid.TryParse(storeIdClaim, out var claimStoreId) || claimStoreId != store.StoreId)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Tenant mismatch",
                detail: "Your active session does not belong to this store.",
                extensions: new Dictionary<string, object?> { ["code"] = "TENANT_MISMATCH" });
        }

        return TypedResults.Ok(new
        {
            UserId = principal.FindFirstValue(ClaimTypes.NameIdentifier),
            StoreId = claimStoreId,
            Email = principal.FindFirstValue(ClaimTypes.Email),
            DisplayName = principal.FindFirstValue(ClaimTypes.Name),
            Role = principal.FindFirstValue(ClaimTypes.Role)
        });
    }

    private static IResult GetCurrentPlatformAdminAsync(ClaimsPrincipal principal)
    {
        return TypedResults.Ok(new
        {
            UserId = principal.FindFirstValue(ClaimTypes.NameIdentifier),
            Email = principal.FindFirstValue(ClaimTypes.Email),
            DisplayName = principal.FindFirstValue(ClaimTypes.Name),
            Role = principal.FindFirstValue(ClaimTypes.Role),
            MfaEnrolled = principal.FindFirstValue("mfa_enrolled")
        });
    }

    private static async Task<IResult> ChangePasswordAsync(
        ChangePasswordCommand command,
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

        var scopeKey = storeContextAccessor.Current?.StoreSlug ?? "platform";
        await accountRateLimiter.EnforceAsync(
            "change_password",
            scopeKey,
            userId.ToString("N"),
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        using var activity = RetailFlowTelemetry.StartSecurityActivity("auth.change_password", storeContextAccessor.Current?.StoreId);
        var changed = await authService.ChangePasswordAsync(userId, command, cancellationToken);
        return changed
            ? TypedResults.NoContent()
            : TypedResults.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Password change failed",
                detail: "Current password is invalid or the new password does not satisfy security requirements.");
    }

    private static async Task<IResult> GetActiveSessionsAsync(
        ClaimsPrincipal principal,
        IAuthService authService,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return TypedResults.Unauthorized();
        }

        var sessions = await authService.GetActiveSessionsAsync(userId, cancellationToken);
        return TypedResults.Ok(sessions);
    }

    private static async Task<IResult> RevokeAllSessionsAsync(
        ClaimsPrincipal principal,
        IAuthService authService,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return TypedResults.Unauthorized();
        }

        using var activity = RetailFlowTelemetry.StartSecurityActivity("auth.sessions.revoke_all");
        var result = await authService.RevokeAllSessionsAsync(userId, cancellationToken);
        return TypedResults.Ok(result);
    }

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
