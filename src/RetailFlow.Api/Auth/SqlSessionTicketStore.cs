using System.Data;
using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.Auth;

/// <summary>
/// SQL Server-backed ITicketStore per ADR-004 and ADR-006,
/// enforcing immutable per-role AbsoluteExpiresAtUtc alongside clamped sliding idle ExpiresAtUtc.
/// </summary>
public sealed class SqlSessionTicketStore : ITicketStore
{
    public const string TicketPayloadPurpose = "RetailFlow.Api.Auth.SqlSessionTicketStore.v1";
    public const string AbsoluteExpirationPropertyKey = "rf_abs_exp";
    public const string SessionMetadataVersionPropertyKey = "rf_session_metadata_version";
    public const string CurrentSessionMetadataVersion = "1";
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

    public static DateTimeOffset NormalizeUtcToWholeSeconds(DateTimeOffset value)
    {
        var utc = value.ToUniversalTime();
        var ticks = utc.Ticks - (utc.Ticks % TimeSpan.TicksPerSecond);
        return new DateTimeOffset(ticks, TimeSpan.Zero);
    }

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

        if (currentScope.ScopeType is not (IdentityScopeType.Store or IdentityScopeType.Platform or IdentityScopeType.Company))
        {
            throw new InvalidOperationException(
                $"IdentityLookupScope '{currentScope.ScopeType}' is not permitted for session ticket issuance.");
        }

        if (currentScope.ScopeType == IdentityScopeType.Store &&
            (!currentScope.StoreId.HasValue || currentScope.StoreId.Value == Guid.Empty))
        {
            throw new InvalidOperationException("Store IdentityLookupScope must specify a valid non-empty StoreId.");
        }

        if (currentScope.ScopeType == IdentityScopeType.Company &&
            (!currentScope.MerchantAccountId.HasValue || currentScope.MerchantAccountId.Value == Guid.Empty))
        {
            throw new InvalidOperationException("Company IdentityLookupScope must specify a valid non-empty MerchantAccountId.");
        }

        var (user, validatedRoles) = await ValidatePrincipalAgainstRequestScopeAsync(
            ticket.Principal,
            httpContext.RequestServices,
            currentScope,
            isRenewal: false);
        ValidatePortalRequestHost(httpContext, user.IdentityCategory);

        var (idleLifetime, absoluteLifetime) = GetLifetimesForValidatedRoles(validatedRoles);
        var now = NormalizeUtcToWholeSeconds(_timeProvider.GetUtcNow());
        var issuedUtc = ticket.Properties.IssuedUtc.HasValue
            ? NormalizeUtcToWholeSeconds(ticket.Properties.IssuedUtc.Value)
            : now;
        var absoluteExpiresAt = NormalizeUtcToWholeSeconds(now.Add(absoluteLifetime));
        var idleExpiresAt = NormalizeUtcToWholeSeconds(now.Add(idleLifetime));
        var effectiveExpiresAt = idleExpiresAt < absoluteExpiresAt ? idleExpiresAt : absoluteExpiresAt;

        var key = Guid.NewGuid().ToString("N");
        ticket.Properties.IssuedUtc = issuedUtc;
        ticket.Properties.ExpiresUtc = effectiveExpiresAt;
        ticket.Properties.Items[AbsoluteExpirationPropertyKey] =
            absoluteExpiresAt.ToString("O", CultureInfo.InvariantCulture);
        ticket.Properties.Items[SessionMetadataVersionPropertyKey] = CurrentSessionMetadataVersion;

        var revokeOthers = ticket.Properties.Items.Remove(RevokeOtherSessionsPropertyKey);
        var serialized = TicketSerializer.Default.Serialize(ticket);
        var protectedPayload = CreateTicketProtector(key).Protect(serialized);
        var stampClaimType = httpContext.RequestServices
            .GetRequiredService<IOptions<IdentityOptions>>()
            .Value.ClaimsIdentity.SecurityStampClaimType;
        var expectedSecurityStamp = ticket.Principal.FindFirstValue(stampClaimType);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

        // Consistent lock ordering: always acquire StoreLifecycle BEFORE UserSession.
        if (currentScope.ScopeType == IdentityScopeType.Store)
        {
            var storeId = currentScope.StoreId!.Value;
            await StoreLifecycleLockHelper.AcquireTransactionLockAsync(db, tx, storeId, cancellationToken);

            var lockedStoreStatus = await db.Stores
                .AsNoTracking()
                .Where(s => s.Id == storeId)
                .Select(s => (StoreStatus?)s.Status)
                .SingleOrDefaultAsync(cancellationToken);

            if (lockedStoreStatus != StoreStatus.Active)
            {
                throw new InvalidOperationException(
                    "Session ticket issuance rejected because the store is no longer Active.");
            }
        }

        if (user.Id != Guid.Empty)
        {
            await UserSessionLockHelper.AcquireTransactionLockAsync(db, tx, user.Id, cancellationToken);

            var currentUserState = await db.Users
                .AsNoTracking()
                .Where(u => u.Id == user.Id)
                .Select(u => new { u.IsActive, u.SecurityStamp })
                .SingleOrDefaultAsync(cancellationToken);

            if (currentUserState is null ||
                !currentUserState.IsActive ||
                string.IsNullOrWhiteSpace(currentUserState.SecurityStamp) ||
                !string.Equals(expectedSecurityStamp, currentUserState.SecurityStamp, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "Session ticket issuance rejected because user state or security stamp changed concurrently.");
            }
        }

        var sessionMerchantAccountId = currentScope.ScopeType == IdentityScopeType.Company
            ? currentScope.MerchantAccountId
            : null;

        db.SessionTickets.Add(SessionTicket.Create(
            key,
            user.Id,
            user.StoreId,
            protectedPayload,
            effectiveExpiresAt,
            now,
            createdAtUtc: now,
            absoluteExpiresAtUtc: absoluteExpiresAt,
            merchantAccountId: sessionMerchantAccountId));

        if (revokeOthers && user.Id != Guid.Empty)
        {
            // Keep other stores' sessions alive on store-scoped partial revokes; global deletes happen
            // only for password reset, user deactivation, 2FA disable/replace, and explicit Revoke All.
            await db.SessionTickets
                .Where(t => t.UserId == user.Id && t.StoreId == user.StoreId && t.Key != key)
                .ExecuteDeleteAsync(cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);

        _logger.LogInformation(
            "Audit: SessionCreated UserId={UserId} StoreId={StoreId} AbsoluteExpiresAtUtc={AbsoluteExpiresAtUtc}",
            user.Id,
            user.StoreId,
            absoluteExpiresAt);

        return key;
    }

    private static void ValidatePortalRequestHost(HttpContext httpContext, IdentityCategory identityCategory)
    {
        var options = httpContext.RequestServices.GetRequiredService<IOptions<PortalOriginsOptions>>().Value;
        var environment = httpContext.RequestServices.GetRequiredService<IHostEnvironment>();
        if (!PortalOriginContract.IsHostForCategory(
                httpContext.Request.Host.Host,
                identityCategory,
                options,
                environment.IsDevelopment()))
        {
            throw new InvalidOperationException("Session issuance or renewal is not allowed on this portal hostname.");
        }
    }

    private static async Task<(RetailFlowIdentityUser User, HashSet<string> Roles)> ValidatePrincipalAgainstRequestScopeAsync(
        ClaimsPrincipal principal,
        IServiceProvider requestServices,
        IdentityLookupScope currentScope,
        bool isRenewal)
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

        var portalClaims = principal.FindAll(IdentityPortalClaim.ClaimType).ToArray();
        if (portalClaims.Length != 1 ||
            !string.Equals(portalClaims[0].Value, IdentityPortalClaim.For(user.IdentityCategory), StringComparison.Ordinal))
        {
            var message = "Session ticket rf:portal claim does not match the persisted IdentityCategory.";
            throw isRenewal ? new SessionRenewalRejectedException(message) : new InvalidOperationException(message);
        }

        await ValidateSecurityStampAsync(principal, userManager, user, isRenewal);
        ValidateScopeAndStoreClaim(principal, currentScope, user);
        var validatedRoles = await ValidateRolesAsync(principal, roleClaimType, currentScope, requestServices, userManager, user, isRenewal);
        ValidateMfaClaims(principal, user);

        return (user, validatedRoles);
    }

    private static async Task ValidateSecurityStampAsync(
        ClaimsPrincipal principal,
        UserManager<RetailFlowIdentityUser> userManager,
        RetailFlowIdentityUser user,
        bool isRenewal)
    {
        var stampClaimType = userManager.Options.ClaimsIdentity.SecurityStampClaimType;
        var stampClaims = principal.FindAll(stampClaimType).ToList();
        if (stampClaims.Count != 1 || string.IsNullOrWhiteSpace(stampClaims[0].Value))
        {
            const string missingMsg = "Session ticket principal must contain exactly one non-empty security stamp claim.";
            throw isRenewal ? new SessionRenewalRejectedException(missingMsg) : new InvalidOperationException(missingMsg);
        }

        var persistedStamp = await userManager.GetSecurityStampAsync(user);
        if (string.IsNullOrWhiteSpace(persistedStamp) ||
            !string.Equals(stampClaims[0].Value, persistedStamp, StringComparison.Ordinal))
        {
            const string mismatchMsg = "Session ticket principal security stamp does not match persisted Identity state.";
            throw isRenewal ? new SessionRenewalRejectedException(mismatchMsg) : new InvalidOperationException(mismatchMsg);
        }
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

        if (currentScope.ScopeType == IdentityScopeType.Company)
        {
            var scopeAccountId = currentScope.MerchantAccountId!.Value;
            if (user.StoreId.HasValue)
            {
                throw new InvalidOperationException("Store-scoped user cannot be issued a session under Company IdentityLookupScope.");
            }

            if (storeClaims.Count > 0)
            {
                throw new InvalidOperationException("Company session ticket principal must not contain a store_id claim.");
            }

            var accountClaims = principal.FindAll("merchant_account_id").ToList();
            if (accountClaims.Count != 1 ||
                !Guid.TryParse(accountClaims[0].Value, out var claimAccountId) ||
                claimAccountId == Guid.Empty ||
                claimAccountId != scopeAccountId)
            {
                throw new InvalidOperationException("Company session ticket principal must contain exactly one merchant_account_id claim matching the Company scope.");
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
        IServiceProvider requestServices,
        UserManager<RetailFlowIdentityUser> userManager,
        RetailFlowIdentityUser user,
        bool isRenewal)
    {
        var db = requestServices.GetRequiredService<RetailFlowDbContext>();
        var collisionSource = await PersistedRoleClaimCollisionGuard.FindCollisionSourceAsync(db, user.Id, roleClaimType);
        if (collisionSource is not null)
        {
            var collisionMsg = $"Persisted {collisionSource} contain a reserved role claim type collision.";
            throw isRenewal ? new SessionRenewalRejectedException(collisionMsg) : new InvalidOperationException(collisionMsg);
        }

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

        if (currentScope.ScopeType == IdentityScopeType.Company)
        {
            if (persistedRoleSet.Contains(nameof(AppRole.PlatformAdmin)) ||
                !persistedRoleSet.Contains(nameof(AppRole.MerchantOwner)) ||
                user.IdentityCategory != IdentityCategory.FoundingOwner)
            {
                throw new InvalidOperationException("Company IdentityLookupScope requires a FoundingOwner user with MerchantOwner role.");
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
        RenewTicketCoreAsync(key, ticket, allowValidatedSecurityUpgrade: false, CancellationToken.None);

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

        var allowValidatedSecurityUpgrade = false;
        var scopeAccessor = httpContext.RequestServices.GetRequiredService<IIdentityLookupScopeAccessor>();
        var currentScope = scopeAccessor.Current
            ?? throw new SessionRenewalRejectedException("Session renewal requires a verified IdentityLookupScope.");

        if (currentScope.ScopeType is not (IdentityScopeType.Store or IdentityScopeType.Platform or IdentityScopeType.Company))
        {
            throw new SessionRenewalRejectedException(
                $"IdentityLookupScope '{currentScope.ScopeType}' is not permitted for session ticket renewal.");
        }

        if (currentScope.ScopeType == IdentityScopeType.Company &&
            (!currentScope.MerchantAccountId.HasValue || currentScope.MerchantAccountId.Value == Guid.Empty))
        {
            throw new SessionRenewalRejectedException("Company IdentityLookupScope must specify a valid non-empty MerchantAccountId.");
        }

        if (currentScope.ScopeType == IdentityScopeType.Store &&
            (!currentScope.StoreId.HasValue || currentScope.StoreId.Value == Guid.Empty))
        {
            throw new SessionRenewalRejectedException("Store IdentityLookupScope must specify a valid non-empty StoreId.");
        }

        var (renewedUser, _) = await ValidatePrincipalAgainstRequestScopeAsync(
            ticket.Principal,
            httpContext.RequestServices,
            currentScope,
            isRenewal: true);
        ValidatePortalRequestHost(httpContext, renewedUser.IdentityCategory);
        allowValidatedSecurityUpgrade = true;

        await RenewTicketCoreAsync(key, ticket, allowValidatedSecurityUpgrade, cancellationToken);
    }

    private async Task RenewTicketCoreAsync(
        string key,
        AuthenticationTicket ticket,
        bool allowValidatedSecurityUpgrade,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(ticket);
        cancellationToken.ThrowIfCancellationRequested();

        var now = NormalizeUtcToWholeSeconds(_timeProvider.GetUtcNow());
        var revokeOthers = ticket.Properties.Items.Remove(RevokeOtherSessionsPropertyKey);
        var (idleLifetime, _) = GetLifetimes(ticket.Principal);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

        var existing = await db.SessionTickets.SingleOrDefaultAsync(t => t.Key == key, cancellationToken);
        if (existing is null)
        {
            throw new SessionRenewalRejectedException("Session ticket no longer exists or has been revoked.");
        }

        var storedTicket = TryUnprotectAndDeserialize(existing);
        if (storedTicket is null)
        {
            throw new SessionRenewalRejectedException("Stored session ticket payload could not be verified.");
        }

        var validation = ValidateProtectedTicketAndSqlMetadata(existing, storedTicket);
        if (!validation.IsValid)
        {
            _logger.LogWarning(
                "Audit: SessionMetadataIntegrityFailedOnRenew UserId={UserId} StoreId={StoreId} Reason={Reason}",
                existing.UserId,
                existing.StoreId,
                validation.FailureReason);
            throw new SessionRenewalRejectedException("Stored session ticket metadata integrity check failed.");
        }

        if (existing.AbsoluteExpiresAtUtc <= now || validation.ProtectedAbsExp <= now)
        {
            db.SessionTickets.Remove(existing);
            await db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
            _logger.LogInformation("Audit: SessionAbsoluteTimeoutReached UserId={UserId}", existing.UserId);
            throw new SessionRenewalRejectedException("Session absolute lifetime has expired.");
        }

        if (existing.ExpiresAtUtc <= now || validation.ProtectedExpiresUtc <= now)
        {
            db.SessionTickets.Remove(existing);
            await db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
            throw new SessionRenewalRejectedException("Session idle lifetime has expired.");
        }

        ValidateImmutableOwnership(ticket.Principal, existing);

        if (!allowValidatedSecurityUpgrade && !AreSecurityEquivalentTickets(storedTicket, ticket))
        {
            await tx.RollbackAsync(cancellationToken);
            throw new SessionRenewalConflictException(
                "Session renewal cannot alter security-relevant claims or properties without scoped principal validation.");
        }

        if (!revokeOthers &&
            existing.LastSeenAtUtc > now &&
            AreSecurityEquivalentTickets(storedTicket, ticket))
        {
            await tx.RollbackAsync(cancellationToken);
            return;
        }

        var canonicalAbsExp = validation.IsLegacy
            ? NormalizeUtcToWholeSeconds(validation.ProtectedAbsExp)
            : validation.ProtectedAbsExp;

        var issuedUtc = ticket.Properties.IssuedUtc.HasValue
            ? NormalizeUtcToWholeSeconds(ticket.Properties.IssuedUtc.Value)
            : now;

        var idleExpiresAt = NormalizeUtcToWholeSeconds(now.Add(idleLifetime));
        var clampedExpiresAt = idleExpiresAt < canonicalAbsExp
            ? idleExpiresAt
            : canonicalAbsExp;

        ticket.Properties.IssuedUtc = issuedUtc;
        ticket.Properties.ExpiresUtc = clampedExpiresAt;
        ticket.Properties.Items[AbsoluteExpirationPropertyKey] =
            canonicalAbsExp.ToString("O", CultureInfo.InvariantCulture);
        ticket.Properties.Items[SessionMetadataVersionPropertyKey] = CurrentSessionMetadataVersion;

        var serialized = TicketSerializer.Default.Serialize(ticket);
        var protectedPayload = CreateTicketProtector(key).Protect(serialized);

        if (validation.IsLegacy && canonicalAbsExp != existing.AbsoluteExpiresAtUtc)
        {
            existing.RenewWithCanonicalAbsoluteExpiration(protectedPayload, clampedExpiresAt, now, canonicalAbsExp);
        }
        else
        {
            existing.Renew(protectedPayload, clampedExpiresAt, now);
        }

        if (revokeOthers && existing.UserId != Guid.Empty)
        {
            // Keep other stores' sessions alive on store-scoped partial revokes.
            await db.SessionTickets
                .Where(t => t.UserId == existing.UserId && t.StoreId == existing.StoreId && t.Key != key)
                .ExecuteDeleteAsync(cancellationToken);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync(cancellationToken);
            await HandleRenewConcurrencyConflictAsync(key, ticket, revokeOthers, cancellationToken);
        }
    }

    private async Task HandleRenewConcurrencyConflictAsync(
        string key,
        AuthenticationTicket incomingTicket,
        bool revokeOthers,
        CancellationToken cancellationToken)
    {
        await using var freshScope = _scopeFactory.CreateAsyncScope();
        var freshDb = freshScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

        var current = await freshDb.SessionTickets
            .AsNoTracking()
            .SingleOrDefaultAsync(t => t.Key == key, cancellationToken);

        if (current is null)
        {
            throw new SessionRenewalRejectedException("Session was revoked or deleted during concurrent renewal.");
        }

        var currentTicket = TryUnprotectAndDeserialize(current);
        if (currentTicket is null)
        {
            throw new SessionRenewalRejectedException("Concurrent session payload could not be verified.");
        }

        var validation = ValidateProtectedTicketAndSqlMetadata(current, currentTicket);
        if (!validation.IsValid)
        {
            throw new SessionRenewalRejectedException("Concurrent session metadata integrity check failed.");
        }

        var now = _timeProvider.GetUtcNow();
        if (now >= validation.ProtectedExpiresUtc ||
            now >= validation.ProtectedAbsExp ||
            current.ExpiresAtUtc <= now ||
            current.AbsoluteExpiresAtUtc <= now)
        {
            throw new SessionRenewalRejectedException("Concurrent session expired during renewal.");
        }

        if (revokeOthers)
        {
            throw new SessionRenewalConflictException(
                "Session renewal requesting RevokeOtherSessions encountered a concurrency conflict.");
        }

        if (!AreSecurityEquivalentTickets(currentTicket, incomingTicket))
        {
            throw new SessionRenewalConflictException(
                "Session security state changed during concurrent renewal.");
        }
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

    /// <summary>
    /// Contextless ticket retrieval is not permitted for HTTP authentication because portal host validation requires <see cref="HttpContext"/>.
    /// </summary>
    [Obsolete("Use RetrieveAsync(string key, HttpContext httpContext, CancellationToken cancellationToken) for HTTP authentication so portal host validation is enforced.", error: false)]
    public Task<AuthenticationTicket?> RetrieveAsync(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        throw new InvalidOperationException(
            "Session ticket retrieval requires an active HttpContext so portal host validation is enforced.");
    }

    public Task<AuthenticationTicket?> RetrieveAsync(
        string key,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        return RetrieveCoreAsync(key, httpContext, cancellationToken);
    }

    private async Task<AuthenticationTicket?> RetrieveCoreAsync(
        string key,
        HttpContext? httpContext,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var now = _timeProvider.GetUtcNow();

        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

        var entity = await db.SessionTickets
            .AsNoTracking()
            .SingleOrDefaultAsync(t => t.Key == key, cancellationToken);

        if (entity is null)
        {
            return null;
        }

        var ticket = TryUnprotectAndDeserialize(entity);
        if (ticket is null || !IdentityPortalClaim.HasExactlyOneRecognizedClaim(ticket.Principal))
        {
            return null;
        }

        if (httpContext is not null)
        {
            var options = httpContext.RequestServices.GetRequiredService<IOptions<PortalOriginsOptions>>().Value;
            var environment = httpContext.RequestServices.GetRequiredService<IHostEnvironment>();
            var portalClaim = ticket.Principal.FindFirst(IdentityPortalClaim.ClaimType)?.Value;
            if (!PortalOriginContract.IsHostForClaim(
                    httpContext.Request.Host.Host,
                    portalClaim,
                    options,
                    environment.IsDevelopment()))
            {
                _logger.LogWarning(
                    "Audit: SessionPortalHostMismatch UserId={UserId} StoreId={StoreId} PortalClaim={PortalClaim} Host={Host}",
                    entity.UserId,
                    entity.StoreId,
                    portalClaim,
                    httpContext.Request.Host.Host);
                return null;
            }
        }

        var validation = ValidateProtectedTicketAndSqlMetadata(entity, ticket);
        if (!validation.IsValid)
        {
            _logger.LogWarning(
                "Audit: SessionMetadataIntegrityFailed UserId={UserId} StoreId={StoreId} Reason={Reason}",
                entity.UserId,
                entity.StoreId,
                validation.FailureReason);
            return null;
        }

        if (now >= validation.ProtectedExpiresUtc ||
            now >= validation.ProtectedAbsExp ||
            entity.ExpiresAtUtc <= now ||
            entity.AbsoluteExpiresAtUtc <= now)
        {
            return null;
        }

        return ticket;
    }

    private AuthenticationTicket? TryUnprotectAndDeserialize(SessionTicket entity)
    {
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

        return TicketSerializer.Default.Deserialize(unprotected);
    }

    private readonly record struct MetadataValidationResult(
        bool IsValid,
        bool IsLegacy,
        DateTimeOffset ProtectedExpiresUtc,
        DateTimeOffset ProtectedAbsExp,
        string? FailureReason)
    {
        public static MetadataValidationResult Fail(string reason) =>
            new(false, false, default, default, reason);
    }

    private static MetadataValidationResult ValidateProtectedTicketAndSqlMetadata(
        SessionTicket entity,
        AuthenticationTicket ticket)
    {
        bool isLegacy;
        if (!ticket.Properties.Items.TryGetValue(SessionMetadataVersionPropertyKey, out var rawVersion))
        {
            isLegacy = true;
        }
        else if (string.Equals(rawVersion, CurrentSessionMetadataVersion, StringComparison.Ordinal))
        {
            isLegacy = false;
        }
        else
        {
            return MetadataValidationResult.Fail("UnknownOrMalformedMetadataVersion");
        }

        if (entity.UserId == Guid.Empty)
        {
            return MetadataValidationResult.Fail("InvalidSqlUserId");
        }

        var userIdClaims = ticket.Principal.FindAll(ClaimTypes.NameIdentifier).ToList();
        if (userIdClaims.Count != 1 ||
            !Guid.TryParse(userIdClaims[0].Value, out var parsedUserId) ||
            parsedUserId != entity.UserId)
        {
            return MetadataValidationResult.Fail("UserIdOwnershipMismatch");
        }

        var storeClaims = ticket.Principal.FindAll("store_id").ToList();
        if (entity.StoreId.HasValue)
        {
            if (entity.StoreId.Value == Guid.Empty ||
                storeClaims.Count != 1 ||
                !Guid.TryParse(storeClaims[0].Value, out var parsedStoreId) ||
                parsedStoreId != entity.StoreId.Value)
            {
                return MetadataValidationResult.Fail("StoreIdOwnershipMismatch");
            }
        }
        else if (storeClaims.Count > 0)
        {
            return MetadataValidationResult.Fail("UnexpectedStoreClaimOnPlatformSession");
        }

        if (!ticket.Properties.Items.TryGetValue(AbsoluteExpirationPropertyKey, out var absRaw) ||
            string.IsNullOrWhiteSpace(absRaw) ||
            !DateTimeOffset.TryParseExact(absRaw, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsedAbs))
        {
            return MetadataValidationResult.Fail("MissingOrInvalidProtectedAbsoluteExpiration");
        }

        var protectedAbsUtc = parsedAbs.ToUniversalTime();
        var sqlAbsUtc = entity.AbsoluteExpiresAtUtc.ToUniversalTime();

        if (!ticket.Properties.ExpiresUtc.HasValue)
        {
            return MetadataValidationResult.Fail("MissingProtectedExpiresUtc");
        }

        var protectedExpUtc = ticket.Properties.ExpiresUtc.Value.ToUniversalTime();
        var sqlExpUtc = entity.ExpiresAtUtc.ToUniversalTime();

        if (protectedExpUtc > protectedAbsUtc)
        {
            return MetadataValidationResult.Fail("ProtectedExpiresExceedsAbsolute");
        }

        if (!isLegacy)
        {
            if (protectedAbsUtc.UtcTicks % TimeSpan.TicksPerSecond != 0 ||
                protectedAbsUtc != sqlAbsUtc)
            {
                return MetadataValidationResult.Fail("Version1AbsoluteExpirationMismatch");
            }

            if (protectedExpUtc.UtcTicks % TimeSpan.TicksPerSecond != 0 ||
                protectedExpUtc != sqlExpUtc)
            {
                return MetadataValidationResult.Fail("Version1IdleExpirationMismatch");
            }

            return new MetadataValidationResult(true, false, protectedExpUtc, protectedAbsUtc, null);
        }

        // Bounded legacy compatibility rules (experimentally verified against EF Core 10.0.15 + datetimeoffset(3))
        if (sqlExpUtc < protectedExpUtc || (sqlExpUtc - protectedExpUtc) >= TimeSpan.FromSeconds(1))
        {
            return MetadataValidationResult.Fail("LegacyIdleExpirationOutOfBounds");
        }

        if (sqlAbsUtc > protectedAbsUtc || (protectedAbsUtc - sqlAbsUtc) >= TimeSpan.FromMilliseconds(1))
        {
            return MetadataValidationResult.Fail("LegacyAbsoluteExpirationOutOfBounds");
        }

        return new MetadataValidationResult(true, true, protectedExpUtc, protectedAbsUtc, null);
    }

    private static bool AreSecurityEquivalentTickets(
        AuthenticationTicket left,
        AuthenticationTicket right)
    {
        if (!string.Equals(left.AuthenticationScheme, right.AuthenticationScheme, StringComparison.Ordinal))
        {
            return false;
        }

        var leftClaims = left.Principal.Claims
            .Select(c => $"{c.Type}\0{c.Value}\0{c.ValueType}\0{c.Issuer}")
            .OrderBy(s => s, StringComparer.Ordinal)
            .ToArray();
        var rightClaims = right.Principal.Claims
            .Select(c => $"{c.Type}\0{c.Value}\0{c.ValueType}\0{c.Issuer}")
            .OrderBy(s => s, StringComparer.Ordinal)
            .ToArray();

        if (!leftClaims.AsSpan().SequenceEqual(rightClaims))
        {
            return false;
        }

        static Dictionary<string, string?> GetNonTemporalItems(AuthenticationProperties props)
        {
            var dict = new Dictionary<string, string?>(StringComparer.Ordinal);
            foreach (var kvp in props.Items)
            {
                if (kvp.Key is ".issued" or ".expires" or AbsoluteExpirationPropertyKey or SessionMetadataVersionPropertyKey)
                {
                    continue;
                }

                dict[kvp.Key] = kvp.Value;
            }
            return dict;
        }

        var leftItems = GetNonTemporalItems(left.Properties);
        var rightItems = GetNonTemporalItems(right.Properties);
        if (leftItems.Count != rightItems.Count)
        {
            return false;
        }

        foreach (var kvp in leftItems)
        {
            if (!rightItems.TryGetValue(kvp.Key, out var otherVal) ||
                !string.Equals(kvp.Value, otherVal, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    public async Task RemoveAsync(string key)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

        await db.SessionTickets
            .Where(t => t.Key == key)
            .ExecuteDeleteAsync(CancellationToken.None);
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
