using System.Security.Claims;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;

using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Identity;

/// <summary>
/// Fail-closed, tenant-aware ASP.NET Core Identity UserStore.
/// Restricts all user queries, lookups, mutations, external logins, tokens, and role assignments to the active IdentityLookupScope.
/// Reserves IdentityOptions.ClaimsIdentity.RoleClaimType strictly for role membership.
/// Also encrypts/decrypts TOTP AuthenticatorKey at rest in AspNetUserTokens via Data Protection.
/// </summary>
public sealed class ScopedUserStore
    : UserStore<RetailFlowIdentityUser, RetailFlowIdentityRole, RetailFlowDbContext, Guid>,
      ICategoryAwareUserLookup
{
    private const string InternalLoginProvider = "[AspNetUserStore]";
    private const string AuthenticatorKeyTokenName = "AuthenticatorKey";

    private readonly IIdentityLookupScopeAccessor _scopeAccessor;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly string _roleClaimType;

    public ScopedUserStore(
        RetailFlowDbContext context,
        IIdentityLookupScopeAccessor scopeAccessor,
        IDataProtectionProvider dataProtectionProvider,
        IOptions<IdentityOptions> identityOptions,
        IdentityErrorDescriber? describer = null)
        : base(context, describer)
    {
        _scopeAccessor = scopeAccessor
            ?? throw new ArgumentNullException(nameof(scopeAccessor));
        _dataProtectionProvider = dataProtectionProvider
            ?? throw new ArgumentNullException(nameof(dataProtectionProvider));
        ArgumentNullException.ThrowIfNull(identityOptions);
        _roleClaimType = identityOptions.Value.ClaimsIdentity.RoleClaimType;
        if (string.IsNullOrWhiteSpace(_roleClaimType))
        {
            throw new InvalidOperationException("IdentityOptions.ClaimsIdentity.RoleClaimType must be configured.");
        }
    }

    public override IQueryable<RetailFlowIdentityUser> Users => CreateScopedUsers();

    public override Task<RetailFlowIdentityUser?> FindByIdAsync(
        string userId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfDisposed();

        if (!Guid.TryParse(userId, out var parsedId))
        {
            return Task.FromResult<RetailFlowIdentityUser?>(null);
        }

        return CreateScopedUsers()
            .SingleOrDefaultAsync(u => u.Id == parsedId, cancellationToken);
    }

    public override Task<RetailFlowIdentityUser?> FindByNameAsync(
        string normalizedUserName,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedUserName);

        return CreateScopedUsers()
            .SingleOrDefaultAsync(u => u.NormalizedUserName == normalizedUserName, cancellationToken);
    }

    public override async Task<RetailFlowIdentityUser?> FindByEmailAsync(
        string normalizedEmail,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedEmail);

        var scope = RequireCurrentScope();
        var matches = await CreateScopedUsers()
            .Where(u => u.NormalizedEmail == normalizedEmail)
            .Take(2)
            .ToListAsync(cancellationToken);

        return matches.Count switch
        {
            0 => null,
            1 => matches[0],
            _ => throw new AmbiguousIdentityLookupException(scope.ScopeType, matches.Count)
        };
    }

    public Task<RetailFlowIdentityUser?> FindByEmailAndCategoryAsync(
        IdentityLookupScope scope,
        string email,
        IdentityCategory category,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfDisposed();

        var canonical = IdentityExclusivityGuard.CanonicalizeEmail(email);
        IQueryable<RetailFlowIdentityUser> query = scope.ScopeType switch
        {
            IdentityScopeType.Store => Context.Users.Where(u =>
                u.StoreId == scope.StoreId &&
                u.IdentityCategory == category &&
                u.NormalizedEmail == canonical),
            IdentityScopeType.Company => Context.Users.Where(u =>
                u.StoreId == null &&
                u.IdentityCategory == IdentityCategory.FoundingOwner &&
                category == IdentityCategory.FoundingOwner &&
                u.NormalizedEmail == canonical &&
                Context.MerchantAccounts.Any(ma =>
                    ma.Id == scope.MerchantAccountId &&
                    ma.Status == MerchantAccountStatus.Active &&
                    Context.MerchantAccountMemberships.Any(m =>
                        m.Id == ma.FoundingOwnerMembershipId &&
                        m.MerchantAccountId == ma.Id &&
                        m.UserId == u.Id &&
                        m.Role == MerchantAccountMembershipRole.Owner &&
                        m.Status == MembershipStatus.Active))),
            IdentityScopeType.Platform or IdentityScopeType.SystemProvisioning => Context.Users.Where(u =>
                u.StoreId == null &&
                u.IdentityCategory == IdentityCategory.PlatformAdmin &&
                category == IdentityCategory.PlatformAdmin &&
                u.NormalizedEmail == canonical),
            _ => throw new InvalidOperationException($"Unsupported identity scope type: {scope.ScopeType}.")
        };

        return query.SingleOrDefaultAsync(cancellationToken);
    }

    protected override Task<RetailFlowIdentityUser?> FindUserAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfDisposed();

        return CreateScopedUsers()
            .SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);
    }

    public override Task<IdentityResult> CreateAsync(
        RetailFlowIdentityUser user,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        var scope = RequireCurrentScope();
        if (scope.ScopeType == IdentityScopeType.Company)
        {
            throw new InvalidOperationException(
                "Creating a FoundingOwner user directly inside Company scope is forbidden. Use SystemProvisioning or the invitation acceptance flow.");
        }

        EnsureUserMatchesCurrentScope(user);
        return base.CreateAsync(user, cancellationToken);
    }

    public override async Task<IdentityResult> UpdateAsync(
        RetailFlowIdentityUser user,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        await EnsureUserMatchesCurrentScopeAsync(user, cancellationToken);

        // WP-F4: Enforce email-change exclusivity STRICTLY at the persistence boundary (UpdateAsync),
        // reading the currently persisted NormalizedEmail from DB (never relying on OriginalValues,
        // which can match CurrentValues for Detached entities).
        var currentDbEmail = await Context.Users
            .AsNoTracking()
            .Where(u => u.Id == user.Id)
            .Select(u => u.NormalizedEmail)
            .SingleOrDefaultAsync(cancellationToken);

        var nextNormalizedEmail = !string.IsNullOrWhiteSpace(user.NormalizedEmail)
            ? IdentityExclusivityGuard.CanonicalizeEmail(user.NormalizedEmail)
            : !string.IsNullOrWhiteSpace(user.Email)
                ? IdentityExclusivityGuard.CanonicalizeEmail(user.Email)
                : null;

        var emailChanged = !string.Equals(currentDbEmail, nextNormalizedEmail, StringComparison.Ordinal);
        if (!emailChanged)
        {
            var result = await base.UpdateAsync(user, cancellationToken);
            if (!result.Succeeded)
            {
                Context.Entry(user).State = EntityState.Detached;
            }

            return result;
        }

        var emailsToLock = new[] { currentDbEmail, nextNormalizedEmail }
            .Where(e => !string.IsNullOrWhiteSpace(e))
            .Select(e => e!)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var ownsTx = Context.Database.CurrentTransaction is null;
        await using var tx = ownsTx
            ? await Context.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, cancellationToken)
            : null;
        var activeTx = tx ?? Context.Database.CurrentTransaction!;

        try
        {
            if (ownsTx)
            {
                await AppLockResourceFactory.AcquireOrderedIdentityEmailsAsync(
                    Context,
                    activeTx,
                    emailsToLock,
                    AppLockMode.Exclusive,
                    cancellationToken);
            }
            else if (Context.Database.IsSqlServer())
            {
                foreach (var emailKey in emailsToLock)
                {
                    TransactionLockCoordinator.EnsureIdentityEmailLocked(activeTx.GetDbTransaction(), emailKey);
                    if (!await AppLockResourceFactory.IsTransactionLockHeldAsync(
                            Context,
                            activeTx,
                            AppLockResourceFactory.IdentityEmail(emailKey),
                            requireExclusive: true,
                            cancellationToken))
                    {
                        throw new InvalidOperationException(
                            "Changing a user's email inside an existing transaction requires Exclusive L0 IdentityEmail locks for both old and new addresses.");
                    }
                }
            }

            // Re-read persisted NormalizedEmail after L0 locks to detect concurrent email changes.
            var lockedDbEmail = await Context.Users
                .AsNoTracking()
                .Where(u => u.Id == user.Id)
                .Select(u => u.NormalizedEmail)
                .SingleOrDefaultAsync(cancellationToken);

            if (!string.Equals(lockedDbEmail, currentDbEmail, StringComparison.Ordinal))
            {
                if (ownsTx)
                {
                    await activeTx.RollbackAsync(CancellationToken.None);
                }

                Context.Entry(user).State = EntityState.Detached;
                return IdentityResult.Failed(new IdentityError
                {
                    Code = "ConcurrencyConflict",
                    Description = "The user's email changed concurrently. Please retry."
                });
            }

            if (!string.IsNullOrWhiteSpace(nextNormalizedEmail))
            {
                var guardResult = await ValidateEmailForCategoryAsync(user, nextNormalizedEmail, cancellationToken);
                if (!guardResult.Succeeded)
                {
                    if (ownsTx)
                    {
                        await activeTx.RollbackAsync(CancellationToken.None);
                    }

                    Context.Entry(user).State = EntityState.Detached;
                    return IdentityResult.Failed(new IdentityError
                    {
                        Code = guardResult.ErrorCode ?? "EmailExclusivityConflict",
                        Description = guardResult.ErrorMessage ?? "Email address violates ADR-024 identity exclusivity rules."
                    });
                }
            }

            var updateResult = await base.UpdateAsync(user, cancellationToken);
            if (!updateResult.Succeeded)
            {
                if (ownsTx)
                {
                    await activeTx.RollbackAsync(CancellationToken.None);
                }

                Context.Entry(user).State = EntityState.Detached;
                return updateResult;
            }

            if (ownsTx)
            {
                await activeTx.CommitAsync(cancellationToken);
            }

            return updateResult;
        }
        catch (AppLockAcquisitionException ex)
        {
            if (ownsTx)
            {
                await activeTx.RollbackAsync(CancellationToken.None);
            }

            Context.Entry(user).State = EntityState.Detached;
            return IdentityResult.Failed(new IdentityError
            {
                Code = ex.IsTimeout ? "IdentityLockTimeout" : "ConcurrencyConflict",
                Description = "Could not acquire identity lock for email change. Please retry."
            });
        }
    }

    private async Task<IdentityExclusivityGuard.GuardResult> ValidateEmailForCategoryAsync(
        RetailFlowIdentityUser user,
        string normalizedEmail,
        CancellationToken cancellationToken)
    {
        switch (user.IdentityCategory)
        {
            case IdentityCategory.PlatformAdmin:
                return await IdentityExclusivityGuard.EnsureEmailAvailableForPlatformAdminAsync(
                    Context,
                    normalizedEmail,
                    excludingUserId: user.Id,
                    cancellationToken);

            case IdentityCategory.Customer:
                if (!user.StoreId.HasValue)
                {
                    return IdentityExclusivityGuard.GuardResult.Fail("InvalidStoreId", "Customer must have a StoreId.");
                }

                return await IdentityExclusivityGuard.EnsureEmailAvailableForCustomerAsync(
                    Context,
                    user.StoreId.Value,
                    normalizedEmail,
                    cancellationToken,
                    excludingUserId: user.Id);

            case IdentityCategory.FoundingOwner:
            case IdentityCategory.StoreManager:
            case IdentityCategory.StoreStaff:
                var merchantAccountId = await Context.MerchantAccountMemberships
                    .AsNoTracking()
                    .Where(m => m.UserId == user.Id && m.Status != MembershipStatus.Revoked)
                    .Select(m => (Guid?)m.MerchantAccountId)
                    .FirstOrDefaultAsync(cancellationToken) ?? Guid.Empty;

                return await IdentityExclusivityGuard.EnsureEmailAvailableForMerchantRoleAsync(
                    Context,
                    normalizedEmail,
                    merchantAccountId,
                    user.StoreId,
                    user.IdentityCategory,
                    excludingUserId: user.Id,
                    cancellationToken);

            default:
                return IdentityExclusivityGuard.GuardResult.Fail("InvalidIdentityCategory", $"Unsupported category '{user.IdentityCategory}'.");
        }
    }

    public override async Task<IdentityResult> DeleteAsync(
        RetailFlowIdentityUser user,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        await EnsureUserMatchesCurrentScopeAsync(user, cancellationToken);
        return await base.DeleteAsync(user, cancellationToken);
    }

    public override Task SetEmailAsync(
        RetailFlowIdentityUser user,
        string? email,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        // In-memory mutation only; L0 locking + exclusivity validation are enforced at UpdateAsync.
        return base.SetEmailAsync(user, email, cancellationToken);
    }

    public override Task SetNormalizedEmailAsync(
        RetailFlowIdentityUser user,
        string? normalizedEmail,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        // In-memory mutation only; L0 locking + exclusivity validation are enforced at UpdateAsync.
        return base.SetNormalizedEmailAsync(user, normalizedEmail, cancellationToken);
    }

    public override async Task SetPasswordHashAsync(
        RetailFlowIdentityUser user,
        string? passwordHash,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        await EnsureUserMatchesCurrentScopeAsync(user, cancellationToken);
        await base.SetPasswordHashAsync(user, passwordHash, cancellationToken);
    }

    public override async Task SetSecurityStampAsync(
        RetailFlowIdentityUser user,
        string stamp,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        await EnsureUserMatchesCurrentScopeAsync(user, cancellationToken);
        await base.SetSecurityStampAsync(user, stamp, cancellationToken);
    }

    public override async Task SetEmailConfirmedAsync(
        RetailFlowIdentityUser user,
        bool confirmed,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        await EnsureUserMatchesCurrentScopeAsync(user, cancellationToken);
        await base.SetEmailConfirmedAsync(user, confirmed, cancellationToken);
    }

    public override async Task SetPhoneNumberAsync(
        RetailFlowIdentityUser user,
        string? phoneNumber,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        await EnsureUserMatchesCurrentScopeAsync(user, cancellationToken);
        await base.SetPhoneNumberAsync(user, phoneNumber, cancellationToken);
    }

    public override async Task SetPhoneNumberConfirmedAsync(
        RetailFlowIdentityUser user,
        bool confirmed,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        await EnsureUserMatchesCurrentScopeAsync(user, cancellationToken);
        await base.SetPhoneNumberConfirmedAsync(user, confirmed, cancellationToken);
    }

    public override async Task SetTwoFactorEnabledAsync(
        RetailFlowIdentityUser user,
        bool enabled,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        await EnsureUserMatchesCurrentScopeAsync(user, cancellationToken);
        await base.SetTwoFactorEnabledAsync(user, enabled, cancellationToken);
    }

    public override async Task AddToRoleAsync(
        RetailFlowIdentityUser user,
        string normalizedRoleName,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedRoleName);

        var scope = await EnsureUserMatchesCurrentScopeAsync(user, cancellationToken);
        EnsureRoleAllowedInScope(scope, user, normalizedRoleName);
        await base.AddToRoleAsync(user, normalizedRoleName, cancellationToken);
    }

    public override async Task RemoveFromRoleAsync(
        RetailFlowIdentityUser user,
        string normalizedRoleName,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        await EnsureUserMatchesCurrentScopeAsync(user, cancellationToken);
        await base.RemoveFromRoleAsync(user, normalizedRoleName, cancellationToken);
    }

    public override async Task<bool> IsInRoleAsync(
        RetailFlowIdentityUser user,
        string normalizedRoleName,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        await EnsureUserMatchesCurrentScopeAsync(user, cancellationToken);
        return await base.IsInRoleAsync(user, normalizedRoleName, cancellationToken);
    }

    public override async Task<IList<string>> GetRolesAsync(
        RetailFlowIdentityUser user,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        await EnsureUserMatchesCurrentScopeAsync(user, cancellationToken);
        return await base.GetRolesAsync(user, cancellationToken);
    }

    public override async Task AddClaimsAsync(
        RetailFlowIdentityUser user,
        IEnumerable<Claim> claims,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(claims);
        var claimList = claims as IList<Claim> ?? claims.ToList();
        EnsureClaimsNotReserved(claimList);
        await EnsureUserMatchesCurrentScopeAsync(user, cancellationToken);
        await base.AddClaimsAsync(user, claimList, cancellationToken);
    }

    public override async Task RemoveClaimsAsync(
        RetailFlowIdentityUser user,
        IEnumerable<Claim> claims,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(claims);
        var claimList = claims as IList<Claim> ?? claims.ToList();
        EnsureClaimsNotReserved(claimList);
        await EnsureUserMatchesCurrentScopeAsync(user, cancellationToken);
        await base.RemoveClaimsAsync(user, claimList, cancellationToken);
    }

    public override async Task ReplaceClaimAsync(
        RetailFlowIdentityUser user,
        Claim claim,
        Claim newClaim,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(claim);
        ArgumentNullException.ThrowIfNull(newClaim);
        EnsureClaimTypeNotReserved(claim);
        EnsureClaimTypeNotReserved(newClaim);
        await EnsureUserMatchesCurrentScopeAsync(user, cancellationToken);
        await base.ReplaceClaimAsync(user, claim, newClaim, cancellationToken);
    }

    private void EnsureClaimsNotReserved(IEnumerable<Claim> claims)
    {
        foreach (var claim in claims)
        {
            ArgumentNullException.ThrowIfNull(claim);
            EnsureClaimTypeNotReserved(claim);
        }
    }

    private void EnsureClaimTypeNotReserved(Claim claim)
    {
        if (string.Equals(claim.Type, _roleClaimType, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Claim type matching IdentityOptions.ClaimsIdentity.RoleClaimType is reserved for role membership and cannot be mutated via user claims.");
        }

        if (string.Equals(claim.Type, "amr", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Claim type 'amr' is reserved for per-session authentication assurance and cannot be persisted as a user claim.");
        }
    }

    public override async Task AddLoginAsync(
        RetailFlowIdentityUser user,
        UserLoginInfo login,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        await EnsureUserMatchesCurrentScopeAsync(user, cancellationToken);
        await base.AddLoginAsync(user, login, cancellationToken);
    }

    public override async Task RemoveLoginAsync(
        RetailFlowIdentityUser user,
        string loginProvider,
        string providerKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        await EnsureUserMatchesCurrentScopeAsync(user, cancellationToken);
        await base.RemoveLoginAsync(user, loginProvider, providerKey, cancellationToken);
    }

    public override Task<RetailFlowIdentityUser?> FindByLoginAsync(
        string loginProvider,
        string providerKey,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfDisposed();

        return (
            from login in Context.UserLogins
            join user in CreateScopedUsers() on login.UserId equals user.Id
            where login.LoginProvider == loginProvider && login.ProviderKey == providerKey
            select user)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public override async Task SetTokenAsync(
        RetailFlowIdentityUser user,
        string loginProvider,
        string name,
        string? value,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        await EnsureUserMatchesCurrentScopeAsync(user, cancellationToken);

        var valueToStore = value;
        if (loginProvider == InternalLoginProvider &&
            name == AuthenticatorKeyTokenName &&
            !string.IsNullOrWhiteSpace(value))
        {
            valueToStore = TotpCryptoHelper.ProtectSecret(_dataProtectionProvider, value);
        }

        await base.SetTokenAsync(user, loginProvider, name, valueToStore, cancellationToken);
    }

    public override async Task<string?> GetTokenAsync(
        RetailFlowIdentityUser user,
        string loginProvider,
        string name,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        await EnsureUserMatchesCurrentScopeAsync(user, cancellationToken);

        var stored = await base.GetTokenAsync(user, loginProvider, name, cancellationToken);
        if (loginProvider == InternalLoginProvider &&
            name == AuthenticatorKeyTokenName &&
            !string.IsNullOrWhiteSpace(stored))
        {
            return TotpCryptoHelper.UnprotectSecret(_dataProtectionProvider, stored);
        }

        return stored;
    }

    public override async Task RemoveTokenAsync(
        RetailFlowIdentityUser user,
        string loginProvider,
        string name,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        await EnsureUserMatchesCurrentScopeAsync(user, cancellationToken);
        await base.RemoveTokenAsync(user, loginProvider, name, cancellationToken);
    }

    private IQueryable<RetailFlowIdentityUser> CreateScopedUsers()
    {
        var scope = RequireCurrentScope();
        return scope.ScopeType switch
        {
            IdentityScopeType.Store => Context.Users.Where(u => u.StoreId == scope.StoreId),
            IdentityScopeType.Company => Context.Users.Where(u =>
                u.StoreId == null &&
                u.IdentityCategory == IdentityCategory.FoundingOwner &&
                Context.MerchantAccounts.Any(ma =>
                    ma.Id == scope.MerchantAccountId &&
                    ma.Status == MerchantAccountStatus.Active &&
                    Context.MerchantAccountMemberships.Any(m =>
                        m.Id == ma.FoundingOwnerMembershipId &&
                        m.MerchantAccountId == ma.Id &&
                        m.UserId == u.Id &&
                        m.Role == MerchantAccountMembershipRole.Owner &&
                        m.Status == MembershipStatus.Active))),
            IdentityScopeType.Platform => Context.Users.Where(u =>
                u.StoreId == null && u.IdentityCategory == IdentityCategory.PlatformAdmin),
            IdentityScopeType.SystemProvisioning => Context.Users.Where(u =>
                u.StoreId == null && u.IdentityCategory == IdentityCategory.PlatformAdmin),
            _ => throw new InvalidOperationException($"Unsupported identity scope type: {scope.ScopeType}.")
        };
    }

    private IdentityLookupScope RequireCurrentScope()
    {
        return _scopeAccessor.Current
            ?? throw new InvalidOperationException(
                "Identity lookup scope is not established. Unscoped Identity UserStore access is forbidden.");
    }

    private async Task<IdentityLookupScope> EnsureUserMatchesCurrentScopeAsync(
        RetailFlowIdentityUser user,
        CancellationToken cancellationToken)
    {
        var scope = EnsureUserMatchesCurrentScope(user);
        if (scope.ScopeType == IdentityScopeType.Company)
        {
            var isDesignatedActiveFounder = await (
                from ma in Context.MerchantAccounts.AsNoTracking()
                join m in Context.MerchantAccountMemberships.AsNoTracking()
                    on ma.FoundingOwnerMembershipId equals (Guid?)m.Id
                where ma.Id == scope.MerchantAccountId
                      && ma.Status == MerchantAccountStatus.Active
                      && m.MerchantAccountId == ma.Id
                      && m.UserId == user.Id
                      && m.Role == MerchantAccountMembershipRole.Owner
                      && m.Status == MembershipStatus.Active
                select m.Id)
                .AnyAsync(cancellationToken);

            if (!isDesignatedActiveFounder)
            {
                throw new InvalidOperationException(
                    $"Cross-tenant identity operation rejected. User '{user.Id}' is not the active designated FoundingOwner for company '{scope.MerchantAccountId}'.");
            }
        }

        return scope;
    }

    private IdentityLookupScope EnsureUserMatchesCurrentScope(RetailFlowIdentityUser user)
    {
        var scope = RequireCurrentScope();
        var matches = scope.ScopeType switch
        {
            IdentityScopeType.Store => user.StoreId.HasValue && user.StoreId == scope.StoreId,
            IdentityScopeType.Company => user.StoreId is null && user.IdentityCategory == IdentityCategory.FoundingOwner,
            IdentityScopeType.Platform => user.StoreId is null && user.IdentityCategory == IdentityCategory.PlatformAdmin,
            IdentityScopeType.SystemProvisioning => user.StoreId is null && user.IdentityCategory == IdentityCategory.PlatformAdmin,
            _ => false
        };

        if (!matches)
        {
            throw new InvalidOperationException(
                $"Cross-tenant identity operation rejected. User StoreId={user.StoreId}, Category={user.IdentityCategory} does not match active scope {scope.ScopeType} (StoreId={scope.StoreId}, MerchantAccountId={scope.MerchantAccountId}).");
        }

        return scope;
    }

    private static void EnsureRoleAllowedInScope(
        IdentityLookupScope scope,
        RetailFlowIdentityUser user,
        string normalizedRoleName)
    {
        var normalizedPlatformAdmin = IdentityRoleNames.PlatformAdmin.ToUpperInvariant();
        var normalizedCustomer = IdentityRoleNames.Customer.ToUpperInvariant();
        var normalizedMerchantOwner = IdentityRoleNames.MerchantOwner.ToUpperInvariant();

        if (scope.ScopeType == IdentityScopeType.Store)
        {
            if (normalizedRoleName == normalizedPlatformAdmin)
            {
                throw new InvalidOperationException("PlatformAdmin role cannot be assigned within a Store scope.");
            }

            if (user.IdentityCategory == IdentityCategory.Customer)
            {
                if (normalizedRoleName != normalizedCustomer)
                {
                    throw new InvalidOperationException("Only Customer role is allowed for a Customer identity.");
                }
            }
            else if (user.IdentityCategory is IdentityCategory.StoreManager or IdentityCategory.StoreStaff)
            {
                if (normalizedRoleName != normalizedMerchantOwner)
                {
                    throw new InvalidOperationException($"Only MerchantOwner role is allowed for a '{user.IdentityCategory}' identity.");
                }
            }
            else
            {
                throw new InvalidOperationException($"Identity category '{user.IdentityCategory}' is not allowed in Store scope.");
            }
        }
        else if (scope.ScopeType == IdentityScopeType.Company)
        {
            if (user.StoreId is not null ||
                user.IdentityCategory != IdentityCategory.FoundingOwner ||
                normalizedRoleName != normalizedMerchantOwner)
            {
                throw new InvalidOperationException("Only MerchantOwner role with null StoreId and FoundingOwner category is allowed in Company scope.");
            }
        }
        else
        {
            if (user.StoreId is not null || normalizedRoleName != normalizedPlatformAdmin)
            {
                throw new InvalidOperationException("Only PlatformAdmin role with null StoreId is allowed in Platform scope.");
            }
        }
    }
}
