using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

using Microsoft.AspNetCore.DataProtection;

using RetailFlow.Api.Hosting;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;

namespace RetailFlow.Api.Auth;

public static partial class AuthEndpoints
{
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

        var tokenRateLimitId = string.IsNullOrWhiteSpace(command.Token)
            ? null
            : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(command.Token.Trim())))[..32];

        await accountRateLimiter.EnforceAsync(
            "accept_invitation",
            store.StoreSlug,
            tokenRateLimitId,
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

    private static async Task<IResult> LoginStoreTeamUserAsync(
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

        var logger = loggerFactory.CreateLogger("RetailFlow.Audit.Auth");
        var result = await authService.SignInStoreTeamUserAsync(store.StoreId, command, cancellationToken);
        if (result.Outcome == AuthSignInOutcome.MfaEnrollmentRequired && result.MfaChallenge is not null)
        {
            MfaChallengeCookieHelper.IssueCookie(httpContext, dataProtectionProvider, result.MfaChallenge);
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
            return TypedResults.Ok(new
            {
                mfaChallengeRequired = true,
                mfaChallengeType = "verification",
                expiresAtUtc = result.MfaChallenge.ExpiresAtUtc
            });
        }

        if (result.Outcome != AuthSignInOutcome.Succeeded || result.User is null)
        {
            logger.LogWarning("Audit: StoreTeamLoginFailed StoreId={StoreId} Outcome={Outcome}", store.StoreId, result.Outcome);
            return MapFailedSignIn(result.Outcome);
        }

        MfaChallengeCookieHelper.DeleteCookie(httpContext);
        logger.LogInformation("Audit: StoreTeamLoginSucceeded StoreId={StoreId} UserId={UserId}", store.StoreId, result.User.UserId);
        return TypedResults.Ok(result.User);
    }

    private static async Task<IResult> LoginCompanyFoundingOwnerAsync(
        string companySlug,
        LoginCommand command,
        HttpContext httpContext,
        RetailFlow.Infrastructure.Persistence.RetailFlowDbContext db,
        RetailFlow.Infrastructure.Identity.IIdentityLookupScopeAccessor scopeAccessor,
        IAccountRateLimiter accountRateLimiter,
        IAuthService authService,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        if (httpContext.User.Identity?.IsAuthenticated == true)
        {
            return ConflictActiveSessionRequired();
        }

        var normalizedSlug = companySlug?.Trim().ToLowerInvariant() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalizedSlug))
        {
            return TypedResults.NotFound();
        }

        await accountRateLimiter.EnforceAsync(
            "login",
            $"company:{normalizedSlug}",
            command.Email,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        var account = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleOrDefaultAsync(
            Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AsNoTracking(db.MerchantAccounts),
            a => a.Slug == normalizedSlug && a.Status == RetailFlow.Domain.Stores.MerchantAccountStatus.Active,
            cancellationToken);

        if (account is null)
        {
            return MapFailedSignIn(AuthSignInOutcome.Failed);
        }

        scopeAccessor.SetCurrent(RetailFlow.Infrastructure.Identity.IdentityLookupScope.ForCompany(account.Id));

        var logger = loggerFactory.CreateLogger("RetailFlow.Audit.Auth");
        var result = await authService.SignInCompanyFoundingOwnerAsync(account.Id, command, cancellationToken);

        if (result.Outcome == AuthSignInOutcome.MfaEnrollmentRequired && result.User is not null)
        {
            logger.LogInformation(
                "Audit: CompanyFoundingOwnerMfaEnrollmentRequired MerchantAccountId={MerchantAccountId} UserId={UserId}",
                account.Id,
                result.User.UserId);
            return TypedResults.Ok(new
            {
                result.User.UserId,
                MerchantAccountId = account.Id,
                CompanySlug = account.Slug,
                result.User.Email,
                result.User.DisplayName,
                result.User.Role,
                MfaEnrollmentRequired = true
            });
        }

        if (result.Outcome != AuthSignInOutcome.Succeeded || result.User is null)
        {
            logger.LogWarning("Audit: CompanyLoginFailed MerchantAccountId={MerchantAccountId} Outcome={Outcome}", account.Id, result.Outcome);
            return MapFailedSignIn(result.Outcome);
        }

        logger.LogInformation("Audit: CompanyLoginSucceeded MerchantAccountId={MerchantAccountId} UserId={UserId}", account.Id, result.User.UserId);
        return TypedResults.Ok(new
        {
            result.User.UserId,
            MerchantAccountId = account.Id,
            CompanySlug = account.Slug,
            result.User.Email,
            result.User.DisplayName,
            result.User.Role
        });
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
        // SignOutAsync expires this host-only __Host- cookie. Clearing "cookies" would affect
        // sibling subdomains and destroy independent sessions on the other portals.
        httpContext.Response.Headers["Clear-Site-Data"] = "\"storage\"";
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

    private static IResult GetCurrentCompanyOwnerAsync(
        RetailFlow.Infrastructure.Identity.IIdentityLookupScopeAccessor scopeAccessor,
        ClaimsPrincipal principal)
    {
        var scope = scopeAccessor.Current;
        if (scope is null ||
            scope.ScopeType != RetailFlow.Infrastructure.Identity.IdentityScopeType.Company ||
            !scope.MerchantAccountId.HasValue ||
            !Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return TypedResults.Forbid();
        }

        return TypedResults.Ok(new
        {
            UserId = userId,
            MerchantAccountId = scope.MerchantAccountId.Value,
            Email = principal.FindFirstValue(ClaimTypes.Email),
            DisplayName = principal.FindFirstValue(ClaimTypes.Name),
            Role = principal.FindFirstValue(ClaimTypes.Role),
            MfaEnrolled = principal.FindFirstValue("mfa_enrolled")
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
}
