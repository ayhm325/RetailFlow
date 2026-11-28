using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

using RetailFlow.Domain.Identity;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.Auth;

/// <summary>
/// SQL Server-backed ITicketStore per AUTH-ADR-01 (Accepted 2026-11-26),
/// enforcing immutable per-role AbsoluteExpiresAtUtc alongside clamped sliding idle ExpiresAtUtc.
/// </summary>
public sealed class SqlSessionTicketStore : ITicketStore
{
    public const string TicketPayloadPurpose = "RetailFlow.Api.Auth.SqlSessionTicketStore.v1";
    public const string AbsoluteExpirationPropertyKey = "rf_abs_exp";
    public const string RevokeOtherSessionsPropertyKey = "rf_revoke_other_sessions";

    private static readonly TimeSpan PlatformAdminIdleLifetime = TimeSpan.FromHours(1);
    private static readonly TimeSpan PlatformAdminAbsoluteLifetime = TimeSpan.FromHours(8);

    private static readonly TimeSpan MerchantIdleLifetime = TimeSpan.FromHours(4);
    private static readonly TimeSpan MerchantAbsoluteLifetime = TimeSpan.FromHours(24);

    private static readonly TimeSpan CustomerIdleLifetime = TimeSpan.FromHours(12);
    private static readonly TimeSpan CustomerAbsoluteLifetime = TimeSpan.FromDays(7);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly ILogger<SqlSessionTicketStore> _logger;

    public SqlSessionTicketStore(
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        IDataProtectionProvider dataProtectionProvider,
        ILogger<SqlSessionTicketStore> logger)
    {
        ArgumentNullException.ThrowIfNull(dataProtectionProvider);
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _dataProtectionProvider = dataProtectionProvider;
        _logger = logger;
    }

    private IDataProtector CreateTicketProtector(string sessionKey) =>
        _dataProtectionProvider.CreateProtector(TicketPayloadPurpose, sessionKey);

    public Task<string> StoreAsync(AuthenticationTicket ticket)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        throw new InvalidOperationException(
            "Session ticket issuance requires an active HttpContext and verified IdentityLookupScope.");
    }

    public async Task<string> StoreAsync(
        AuthenticationTicket ticket,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        ArgumentNullException.ThrowIfNull(httpContext);
        cancellationToken.ThrowIfCancellationRequested();

        var scopeAccessor = httpContext.RequestServices.GetRequiredService<IIdentityLookupScopeAccessor>();
        var currentScope = scopeAccessor.Current
            ?? throw new InvalidOperationException("IdentityLookupScope is required for session ticket issuance.");

        if (currentScope.ScopeType is not (IdentityScopeType.Store or IdentityScopeType.Platform))
        {
            throw new InvalidOperationException(
                $"IdentityLookupScope '{currentScope.ScopeType}' is not permitted for session ticket issuance.");
        }

        if (currentScope.ScopeType == IdentityScopeType.Store &&
            (!currentScope.StoreId.HasValue || currentScope.StoreId.Value == Guid.Empty))
        {
            throw new InvalidOperationException("Store IdentityLookupScope must specify a valid non-empty StoreId.");
        }

        var (user, validatedRoles) = await ValidatePrincipalAgainstRequestScopeAsync(
            ticket.Principal,
            httpContext.RequestServices,
            currentScope);

        var (idleLifetime, absoluteLifetime) = GetLifetimesForValidatedRoles(validatedRoles);
        var now = _timeProvider.GetUtcNow();
        var absoluteExpiresAt = now.Add(absoluteLifetime);
        var idleExpiresAt = now.Add(idleLifetime);
        var effectiveExpiresAt = idleExpiresAt < absoluteExpiresAt ? idleExpiresAt : absoluteExpiresAt;

        var key = Guid.NewGuid().ToString("N");
        ticket.Properties.IssuedUtc ??= now;
        ticket.Properties.ExpiresUtc = effectiveExpiresAt;
        ticket.Properties.Items[AbsoluteExpirationPropertyKey] =
            absoluteExpiresAt.ToString("O", CultureInfo.InvariantCulture);

        var revokeOthers = ticket.Properties.Items.Remove(RevokeOtherSessionsPropertyKey);
        var serialized = TicketSerializer.Default.Serialize(ticket);
        var protectedPayload = CreateTicketProtector(key).Protect(serialized);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

        db.SessionTickets.Add(SessionTicket.Create(
            key,
            user.Id,
            user.StoreId,
            protectedPayload,
            effectiveExpiresAt,
            now,
            createdAtUtc: now,
            absoluteExpiresAtUtc: absoluteExpiresAt));

        if (revokeOthers && user.Id != Guid.Empty)
        {
            await db.SessionTickets
                .Where(t => t.UserId == user.Id && t.Key != key)
                .ExecuteDeleteAsync(cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Audit: SessionCreated UserId={UserId} StoreId={StoreId} AbsoluteExpiresAtUtc={AbsoluteExpiresAtUtc}",
            user.Id,
            user.StoreId,
            absoluteExpiresAt);

        return key;
    }

    private static async Task<(RetailFlowIdentityUser User, HashSet<string> Roles)> ValidatePrincipalAgainstRequestScopeAsync(
        ClaimsPrincipal principal,
        IServiceProvider requestServices,
        IdentityLookupScope currentScope)
    {
        var userManager = requestServices.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        var userIdClaimType = userManager.Options.ClaimsIdentity.UserIdClaimType;
        var roleClaimType = userManager.Options.ClaimsIdentity.RoleClaimType;

        var userIdClaims = principal.FindAll(userIdClaimType).ToList();
        if (userIdClaims.Count != 1 ||
            !Guid.TryParse(userIdClaims[0].Value, out var parsedUserId) ||
            parsedUserId == Guid.Empty)
        {
            throw new InvalidOperationException("Session ticket principal must contain exactly one valid non-empty user ID claim.");
        }

        var user = await userManager.FindByIdAsync(parsedUserId.ToString());
        if (user is null || !user.IsActive)
        {
            throw new InvalidOperationException("Session ticket user does not exist in the current IdentityLookupScope or is inactive.");
        }

        ValidateScopeAndStoreClaim(principal, currentScope, user);
        var validatedRoles = await ValidateRolesAsync(principal, roleClaimType, currentScope, userManager, user);
        ValidateMfaClaims(principal, user);

        return (user, validatedRoles);
    }

    private static void ValidateScopeAndStoreClaim(
        ClaimsPrincipal principal,
        IdentityLookupScope currentScope,
        RetailFlowIdentityUser user)
    {
        var storeClaims = principal.FindAll("store_id").ToList();

        if (currentScope.ScopeType == IdentityScopeType.Store)
        {
            var scopeStoreId = currentScope.StoreId!.Value;
            if (!user.StoreId.HasValue || user.StoreId.Value != scopeStoreId)
            {
                throw new InvalidOperationException("Persisted user does not belong to the active Store IdentityLookupScope.");
            }

            if (storeClaims.Count != 1 ||
                !Guid.TryParse(storeClaims[0].Value, out var claimStoreId) ||
                claimStoreId == Guid.Empty ||
                claimStoreId != scopeStoreId ||
                claimStoreId != user.StoreId.Value)
            {
                throw new InvalidOperationException("Session ticket principal must contain exactly one store_id claim matching the persisted user and Store scope.");
            }

            return;
        }

        if (user.StoreId.HasValue)
        {
            throw new InvalidOperationException("Store-scoped user cannot be issued a session under Platform IdentityLookupScope.");
        }

        if (storeClaims.Count > 0)
        {
            throw new InvalidOperationException("Platform session ticket principal must not contain a store_id claim.");
        }
    }

    private static async Task<HashSet<string>> ValidateRolesAsync(
        ClaimsPrincipal principal,
        string roleClaimType,
        IdentityLookupScope currentScope,
        UserManager<RetailFlowIdentityUser> userManager,
        RetailFlowIdentityUser user)
    {
        var persistedRoles = await userManager.GetRolesAsync(user);
        if (persistedRoles.Count == 0)
        {
            throw new InvalidOperationException("Persisted user has no assigned roles.");
        }

        var persistedRoleSet = new HashSet<string>(persistedRoles, StringComparer.Ordinal);
        var principalRoleClaims = principal.FindAll(roleClaimType).ToList();
        if (principalRoleClaims.Count == 0)
        {
            throw new InvalidOperationException("Session ticket principal must contain role claims matching persisted membership.");
        }

        var principalRoleSet = new HashSet<string>(StringComparer.Ordinal);
        foreach (var roleClaim in principalRoleClaims)
        {
            if (string.IsNullOrWhiteSpace(roleClaim.Value) || !principalRoleSet.Add(roleClaim.Value))
            {
                throw new InvalidOperationException("Session ticket principal contains empty or duplicate role claims.");
            }
        }

        if (!principalRoleSet.SetEquals(persistedRoleSet))
        {
            throw new InvalidOperationException("Session ticket principal role claims do not match persisted Identity role membership.");
        }

        if (currentScope.ScopeType == IdentityScopeType.Platform)
        {
            if (persistedRoleSet.Count != 1 || !persistedRoleSet.Contains(nameof(AppRole.PlatformAdmin)))
            {
                throw new InvalidOperationException("Platform IdentityLookupScope requires exactly the PlatformAdmin role.");
            }

            return persistedRoleSet;
        }

        foreach (var role in persistedRoleSet)
        {
            if (!string.Equals(role, nameof(AppRole.Customer), StringComparison.Ordinal) &&
                !string.Equals(role, nameof(AppRole.MerchantOwner), StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"Role '{role}' is not permitted for Store IdentityLookupScope session issuance.");
            }
        }

        return persistedRoleSet;
    }

    private static void ValidateMfaClaims(ClaimsPrincipal principal, RetailFlowIdentityUser user)
    {
        var expectedMfaEnrolled = user.TwoFactorEnabled &&
                                  user.MfaEnrollmentStatus is MfaEnrollmentStatus.Enabled or MfaEnrollmentStatus.ReplacementPending;

        var mfaEnrolledClaims = principal.FindAll("mfa_enrolled").ToList();
        if (mfaEnrolledClaims.Count != 1 ||
            !bool.TryParse(mfaEnrolledClaims[0].Value, out var actualMfaEnrolled) ||
            actualMfaEnrolled != expectedMfaEnrolled)
        {
            throw new InvalidOperationException("Session ticket principal must contain exactly one mfa_enrolled claim matching persisted MFA state.");
        }

        var amrMfaClaims = principal.FindAll("amr")
            .Where(c => string.Equals(c.Value, "mfa", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (amrMfaClaims.Count > 1)
        {
            throw new InvalidOperationException("Session ticket principal must not contain duplicate amr=mfa claims.");
        }

        if (amrMfaClaims.Count == 1 && !expectedMfaEnrolled)
        {
            throw new InvalidOperationException("Session ticket principal cannot assert amr=mfa when the persisted user is not MFA-enrolled.");
        }
    }

    private static (TimeSpan IdleLifetime, TimeSpan AbsoluteLifetime) GetLifetimesForValidatedRoles(
        IReadOnlySet<string> validatedRoles)
    {
        if (validatedRoles.Contains(nameof(AppRole.PlatformAdmin)))
        {
            return (PlatformAdminIdleLifetime, PlatformAdminAbsoluteLifetime);
        }

        if (validatedRoles.Contains(nameof(AppRole.MerchantOwner)))
        {
            return (MerchantIdleLifetime, MerchantAbsoluteLifetime);
        }

        if (validatedRoles.Contains(nameof(AppRole.Customer)))
        {
            return (CustomerIdleLifetime, CustomerAbsoluteLifetime);
        }

        throw new InvalidOperationException("Validated role set has no supported session lifetime policy.");
    }

    public Task RenewAsync(string key, AuthenticationTicket ticket) =>
        RenewTicketCoreAsync(key, ticket, CancellationToken.None);

    public async Task RenewAsync(
        string key,
        AuthenticationTicket ticket,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(ticket);
        ArgumentNullException.ThrowIfNull(httpContext);
        cancellationToken.ThrowIfCancellationRequested();

        var scopeAccessor = httpContext.RequestServices.GetRequiredService<IIdentityLookupScopeAccessor>();
        var currentScope = scopeAccessor.Current;
        if (currentScope is not null)
        {
            if (currentScope.ScopeType is not (IdentityScopeType.Store or IdentityScopeType.Platform))
            {
                throw new InvalidOperationException(
                    $"IdentityLookupScope '{currentScope.ScopeType}' is not permitted for session ticket renewal.");
            }

            if (currentScope.ScopeType == IdentityScopeType.Store &&
                (!currentScope.StoreId.HasValue || currentScope.StoreId.Value == Guid.Empty))
            {
                throw new InvalidOperationException("Store IdentityLookupScope must specify a valid non-empty StoreId.");
            }

            await ValidatePrincipalAgainstRequestScopeAsync(
                ticket.Principal,
                httpContext.RequestServices,
                currentScope);
        }

        await RenewTicketCoreAsync(key, ticket, cancellationToken);
    }

    private async Task RenewTicketCoreAsync(
        string key,
        AuthenticationTicket ticket,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(ticket);
        cancellationToken.ThrowIfCancellationRequested();

        var now = _timeProvider.GetUtcNow();

        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

        var existing = await db.SessionTickets.SingleOrDefaultAsync(t => t.Key == key, cancellationToken);
        if (existing is null)
        {
            return;
        }

        if (existing.AbsoluteExpiresAtUtc <= now)
        {
            db.SessionTickets.Remove(existing);
            await db.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Audit: SessionAbsoluteTimeoutReached UserId={UserId}", existing.UserId);
            return;
        }

        ValidateImmutableOwnership(ticket.Principal, existing);

        var (idleLifetime, _) = GetLifetimes(ticket.Principal);
        var idleExpiresAt = now.Add(idleLifetime);
        var clampedExpiresAt = idleExpiresAt < existing.AbsoluteExpiresAtUtc
            ? idleExpiresAt
            : existing.AbsoluteExpiresAtUtc;

        ticket.Properties.ExpiresUtc = clampedExpiresAt;
        ticket.Properties.Items[AbsoluteExpirationPropertyKey] =
            existing.AbsoluteExpiresAtUtc.ToString("O", CultureInfo.InvariantCulture);

        var revokeOthers = ticket.Properties.Items.Remove(RevokeOtherSessionsPropertyKey);

        var serialized = TicketSerializer.Default.Serialize(ticket);
        var protectedPayload = CreateTicketProtector(key).Protect(serialized);
        existing.Renew(protectedPayload, clampedExpiresAt, now);

        if (revokeOthers && existing.UserId != Guid.Empty)
        {
            await db.SessionTickets
                .Where(t => t.UserId == existing.UserId && t.Key != key)
                .ExecuteDeleteAsync(cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static void ValidateImmutableOwnership(ClaimsPrincipal principal, SessionTicket existing)
    {
        if (existing.UserId == Guid.Empty)
        {
            throw new InvalidOperationException("Existing SessionTicket has invalid UserId ownership.");
        }

        var userIdClaims = principal.FindAll(ClaimTypes.NameIdentifier).ToList();
        if (userIdClaims.Count != 1 ||
            !Guid.TryParse(userIdClaims[0].Value, out var parsedUserId) ||
            parsedUserId != existing.UserId)
        {
            throw new InvalidOperationException("Session ticket renewal cannot change persisted UserId ownership.");
        }

        var storeClaims = principal.FindAll("store_id").ToList();
        if (existing.StoreId.HasValue)
        {
            if (storeClaims.Count != 1 ||
                !Guid.TryParse(storeClaims[0].Value, out var parsedStoreId) ||
                parsedStoreId != existing.StoreId.Value)
            {
                throw new InvalidOperationException("Session ticket renewal cannot change persisted StoreId ownership.");
            }
        }
        else if (storeClaims.Count > 0)
        {
            throw new InvalidOperationException("Platform session ticket renewal cannot introduce a store_id claim.");
        }
    }

    public async Task<AuthenticationTicket?> RetrieveAsync(string key)
    {
        var now = _timeProvider.GetUtcNow();

        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

        var entity = await db.SessionTickets
            .AsNoTracking()
            .SingleOrDefaultAsync(t => t.Key == key);

        if (entity is null || entity.ExpiresAtUtc <= now || entity.AbsoluteExpiresAtUtc <= now)
        {
            return null;
        }

        byte[] unprotected;
        try
        {
            unprotected = CreateTicketProtector(entity.Key).Unprotect(entity.Value);
        }
        catch (CryptographicException ex)
        {
            _logger.LogWarning(
                ex,
                "Audit: SessionTicketUnprotectFailed UserId={UserId} StoreId={StoreId}",
                entity.UserId,
                entity.StoreId);
            return null;
        }

        var ticket = TicketSerializer.Default.Deserialize(unprotected);
        if (ticket is null)
        {
            return null;
        }

        if (!ticket.Properties.ExpiresUtc.HasValue || ticket.Properties.ExpiresUtc.Value > entity.AbsoluteExpiresAtUtc)
        {
            ticket.Properties.ExpiresUtc = entity.AbsoluteExpiresAtUtc;
        }

        ticket.Properties.Items[AbsoluteExpirationPropertyKey] =
            entity.AbsoluteExpiresAtUtc.ToString("O", CultureInfo.InvariantCulture);

        return ticket;
    }

    public async Task RemoveAsync(string key)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

        await db.SessionTickets
            .Where(t => t.Key == key)
            .ExecuteDeleteAsync();
    }

    internal static (TimeSpan IdleLifetime, TimeSpan AbsoluteLifetime) GetLifetimes(ClaimsPrincipal principal)
    {
        if (principal.IsInRole(nameof(AppRole.PlatformAdmin)))
        {
            return (PlatformAdminIdleLifetime, PlatformAdminAbsoluteLifetime);
        }

        if (principal.IsInRole(nameof(AppRole.MerchantOwner)))
        {
            return (MerchantIdleLifetime, MerchantAbsoluteLifetime);
        }

        if (principal.IsInRole(nameof(AppRole.Customer)))
        {
            return (CustomerIdleLifetime, CustomerAbsoluteLifetime);
        }

        throw new InvalidOperationException("Session ticket principal has no supported role for lifetime calculation.");
    }
}
