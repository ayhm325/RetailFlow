using System.Globalization;
using System.Security.Claims;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

using RetailFlow.Api.Hosting;
using RetailFlow.Domain.Identity;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.Auth;

/// <summary>
/// Validates Identity SecurityStamp and RetailFlow-specific IsActive/StoreId invariants on scoped requests.
/// Public routes without an IdentityLookupScope skip tenant-scoped UserStore lookups while preserving the SessionTicket;
/// protected routes without an established scope fail closed.
/// </summary>
public sealed class RetailFlowCookieEvents : CookieAuthenticationEvents
{
    private readonly UserManager<RetailFlowIdentityUser> _userManager;
    private readonly RetailFlowDbContext _dbContext;
    private readonly IIdentityLookupScopeAccessor _scopeAccessor;
    private readonly IOptions<PlatformSecurityOptions> _platformSecurityOptions;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<RetailFlowCookieEvents> _logger;
    private readonly IOptions<PortalOriginsOptions> _portalOrigins;
    private readonly IHostEnvironment _environment;

    public RetailFlowCookieEvents(
        UserManager<RetailFlowIdentityUser> userManager,
        RetailFlowDbContext dbContext,
        IIdentityLookupScopeAccessor scopeAccessor,
        IOptions<PlatformSecurityOptions> platformSecurityOptions,
        TimeProvider timeProvider,
        ILogger<RetailFlowCookieEvents> logger,
        IOptions<PortalOriginsOptions> portalOrigins,
        IHostEnvironment environment)
    {
        _userManager = userManager;
        _dbContext = dbContext;
        _scopeAccessor = scopeAccessor;
        _platformSecurityOptions = platformSecurityOptions;
        _timeProvider = timeProvider;
        _logger = logger;
        _portalOrigins = portalOrigins;
        _environment = environment;
    }

    public override Task CheckSlidingExpiration(CookieSlidingExpirationContext context)
    {
        var currentScope = _scopeAccessor.Current;
        if (currentScope is null ||
            context.Principal is null ||
            !IsScopeCompatibleWithPrincipal(currentScope, context.Principal))
        {
            // Never schedule sliding renewal on unscoped or cross-tenant requests;
            // prevents FinishResponseAsync -> SqlSessionTicketStore.RenewAsync from throwing inside Response.OnStarting.
            context.ShouldRenew = false;
        }

        return Task.CompletedTask;
    }

    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        var userIdClaim = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdClaim, out var parsedUserId))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
            return;
        }

        // The ticket claim is only a signed snapshot. Re-check the current SQL category and active state
        // for every request so category changes invalidate all existing portal sessions immediately.
        var portalClaims = context.Principal?.FindAll(IdentityPortalClaim.ClaimType).ToArray() ?? [];
        var persistedPortalState = await _dbContext.Users
            .AsNoTracking()
            .Where(user => user.Id == parsedUserId)
            .Select(user => new { user.IdentityCategory, user.IsActive })
            .SingleOrDefaultAsync(context.HttpContext.RequestAborted);

        var portalMatchesPersistedIdentity =
            portalClaims.Length == 1 &&
            persistedPortalState is { IsActive: true } &&
            string.Equals(
                portalClaims[0].Value,
                IdentityPortalClaim.For(persistedPortalState.IdentityCategory),
                StringComparison.Ordinal) &&
            PortalOriginContract.IsHostForCategory(
                context.HttpContext.Request.Host.Host,
                persistedPortalState.IdentityCategory,
                _portalOrigins.Value,
                _environment.IsDevelopment());

        if (!portalMatchesPersistedIdentity)
        {
            _logger.LogWarning(
                "Audit: SessionPortalBoundaryRejected UserId={UserId} Host={Host}",
                parsedUserId,
                context.HttpContext.Request.Host.Host);
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
            return;
        }

        var now = _timeProvider.GetUtcNow();
        if (context.Properties.Items.TryGetValue(SqlSessionTicketStore.AbsoluteExpirationPropertyKey, out var absRaw) &&
            DateTimeOffset.TryParse(absRaw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var absExpiresAt))
        {
            if (now >= absExpiresAt)
            {
                _logger.LogInformation("Audit: SessionAbsoluteTimeoutReached UserId={UserId}", parsedUserId);
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                return;
            }

            if (context.Properties.ExpiresUtc.HasValue && context.Properties.ExpiresUtc.Value > absExpiresAt)
            {
                context.Properties.ExpiresUtc = absExpiresAt;
            }
        }

        var currentScope = _scopeAccessor.Current;
        if (currentScope is null)
        {
            var endpointMetadata = context.HttpContext.GetEndpoint()?.Metadata;
            if (endpointMetadata?.GetMetadata<RetailFlow.Api.Merchant.MerchantAccountEndpointMetadata>() is not null &&
                !context.Principal!.IsInRole(nameof(AppRole.PlatformAdmin)) &&
                Guid.TryParse(context.Principal!.FindFirstValue("store_id"), out var principalHomeStoreId) &&
                principalHomeStoreId != Guid.Empty)
            {
                currentScope = IdentityLookupScope.ForStore(principalHomeStoreId);
                _scopeAccessor.SetCurrent(currentScope);
            }
            else
            {
                var requiresAuthorization = endpointMetadata?.GetMetadata<IAuthorizeData>() is not null;
                if (requiresAuthorization)
                {
                    // Fail closed: never allow a protected endpoint without an established tenant/platform scope.
                    context.RejectPrincipal();
                }

                // General public route (/health/*, static assets, SPA fallback): skip unscoped UserStore lookup
                // without destroying the user's SessionTicket or scheduling cross-scope sliding renewal.
                context.ShouldRenew = false;
                return;
            }
        }

        var storeIdClaim = context.Principal!.FindFirstValue("store_id");
        var hasStoreClaim = Guid.TryParse(storeIdClaim, out var claimStoreId);

        // Multi-store compatibility (WP-02-07 / WP-02-09):
        // - Valid authenticated Merchant cookies (non-PlatformAdmin, non-Customer-only) are allowed onto
        //   other authorized Store routes with ShouldRenew = false; home-store identity invariants
        //   (collision guard, SecurityStamp, IsActive, StoreId binding, MFA) are still enforced against
        //   claimStoreId inside try/finally before restoring the route store scope (A2) for Layer 3.
        // - Customer-only cookies remain strictly Store-bound (do not destroy Store A's ticket, do not renew;
        //   authorization / TenantClaimMatchEndpointFilter returns 403 Forbidden).
        var isCrossStoreRequest = !IsScopeCompatibleWithPrincipal(currentScope, context.Principal!);
        var isCrossStoreMerchantCandidate =
            isCrossStoreRequest &&
            currentScope.ScopeType == IdentityScopeType.Store &&
            hasStoreClaim &&
            claimStoreId != Guid.Empty &&
            !context.Principal!.IsInRole(nameof(AppRole.PlatformAdmin)) &&
            !IsCustomerOnlyPrincipal(context.Principal!);

        if (isCrossStoreRequest && !isCrossStoreMerchantCandidate)
        {
            context.ShouldRenew = false;
            return;
        }

        if (isCrossStoreMerchantCandidate)
        {
            context.ShouldRenew = false;
            _scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(claimStoreId));
        }

        try
        {
            var validationScope = _scopeAccessor.Current ?? currentScope;

            // Detect persisted RoleClaimType collisions BEFORE SecurityStampValidator can rebuild
            // a principal from AspNetUserClaims/AspNetRoleClaims that reaches Authorization.
            var roleClaimType = _userManager.Options.ClaimsIdentity.RoleClaimType;
            var collisionSource = await PersistedRoleClaimCollisionGuard.FindCollisionSourceAsync(
                _dbContext,
                parsedUserId,
                roleClaimType,
                context.HttpContext.RequestAborted);
            if (collisionSource is not null)
            {
                _logger.LogWarning(
                    "Audit: PersistedRoleClaimCollisionDetected UserId={UserId} Scope={ScopeType} StoreId={StoreId} Source={CollisionSource}",
                    parsedUserId,
                    validationScope.ScopeType,
                    validationScope.StoreId,
                    collisionSource);
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                return;
            }

            var originalPrincipalHadMfa =
                context.Principal!.HasClaim("amr", "mfa");

            await SecurityStampValidator.ValidatePrincipalAsync(context);
            if (context.Principal is null)
            {
                await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                return;
            }

            // UserManager uses ScopedUserStore, enforcing tenant scope before returning the user.
            var user = await _userManager.FindByIdAsync(userIdClaim);
            if (user is null || !user.IsActive)
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                return;
            }

            if (hasStoreClaim && user.StoreId != claimStoreId)
            {
                RetailFlowTelemetry.TenantBoundaryViolations.Add(1);
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                return;
            }

            var isMerchantMfaRequired =
                _platformSecurityOptions.Value.RequireMerchantMfa &&
                context.Principal.IsInRole(nameof(AppRole.MerchantOwner));

            if (isMerchantMfaRequired && !originalPrincipalHadMfa)
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                return;
            }

            var mfaRequiredForPrincipal =
                (_platformSecurityOptions.Value.RequireAdminMfa && context.Principal.IsInRole(nameof(AppRole.PlatformAdmin))) ||
                isMerchantMfaRequired;

            if (mfaRequiredForPrincipal &&
                originalPrincipalHadMfa &&
                (!user.TwoFactorEnabled ||
                 user.MfaEnrollmentStatus is not (MfaEnrollmentStatus.Enabled or MfaEnrollmentStatus.ReplacementPending)))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
            }
        }
        finally
        {
            if (isCrossStoreMerchantCandidate)
            {
                // Restore route store scope (A2) so Layer 3 evaluates A2 membership and never renew cross-scope.
                _scopeAccessor.SetCurrent(currentScope);
                context.ShouldRenew = false;
            }
        }
    }

    private static bool IsCustomerOnlyPrincipal(ClaimsPrincipal principal) =>
        principal.IsInRole(nameof(AppRole.Customer)) &&
        !principal.IsInRole(nameof(AppRole.MerchantOwner));

    private static bool IsScopeCompatibleWithPrincipal(IdentityLookupScope currentScope, ClaimsPrincipal principal)
    {
        var storeIdClaim = principal.FindFirstValue("store_id");
        var hasStoreClaim = Guid.TryParse(storeIdClaim, out var claimStoreId);
        var accountIdClaim = principal.FindFirstValue("merchant_account_id");
        var hasAccountClaim = Guid.TryParse(accountIdClaim, out var claimAccountId);

        if (currentScope.ScopeType == IdentityScopeType.Store)
        {
            return hasStoreClaim && claimStoreId == currentScope.StoreId;
        }

        if (currentScope.ScopeType == IdentityScopeType.Company)
        {
            return !hasStoreClaim &&
                   hasAccountClaim &&
                   claimAccountId == currentScope.MerchantAccountId;
        }

        if (currentScope.ScopeType == IdentityScopeType.Platform)
        {
            return !hasStoreClaim && !hasAccountClaim;
        }

        return false;
    }

    public override Task RedirectToLogin(RedirectContext<CookieAuthenticationOptions> context)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    }

    public override Task RedirectToAccessDenied(RedirectContext<CookieAuthenticationOptions> context)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    }
}
