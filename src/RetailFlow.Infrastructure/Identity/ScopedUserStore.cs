using System.Security.Claims;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

using RetailFlow.Domain.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Identity;

/// <summary>
/// Fail-closed, tenant-aware ASP.NET Core Identity UserStore.
/// Restricts all user queries, lookups, mutations, external logins, tokens, and role assignments to the active IdentityLookupScope.
/// Reserves IdentityOptions.ClaimsIdentity.RoleClaimType strictly for role membership.
/// Also encrypts/decrypts TOTP AuthenticatorKey at rest in AspNetUserTokens via Data Protection.
/// </summary>
public sealed class ScopedUserStore
    : UserStore<RetailFlowIdentityUser, RetailFlowIdentityRole, RetailFlowDbContext, Guid>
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

    public override Task<RetailFlowIdentityUser?> FindByEmailAsync(
        string normalizedEmail,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedEmail);

        return CreateScopedUsers()
            .SingleOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail, cancellationToken);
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
        EnsureUserMatchesCurrentScope(user);
        return base.CreateAsync(user, cancellationToken);
    }

    public override async Task<IdentityResult> UpdateAsync(
        RetailFlowIdentityUser user,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        EnsureUserMatchesCurrentScope(user);
        var result = await base.UpdateAsync(user, cancellationToken);
        if (!result.Succeeded)
        {
            Context.Entry(user).State = EntityState.Detached;
        }

        return result;
    }

    public override Task<IdentityResult> DeleteAsync(
        RetailFlowIdentityUser user,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        EnsureUserMatchesCurrentScope(user);
        return base.DeleteAsync(user, cancellationToken);
    }

    public override async Task SetEmailAsync(
        RetailFlowIdentityUser user,
        string? email,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        EnsureUserMatchesCurrentScope(user);

        var nextNormalized = string.IsNullOrWhiteSpace(email)
            ? null
            : email.Trim().ToUpperInvariant();
        if (!string.Equals(user.NormalizedEmail, nextNormalized, StringComparison.Ordinal))
        {
            var currentTx = Context.Database.CurrentTransaction;
            if (currentTx is null)
            {
                throw new InvalidOperationException(
                    "Changing a user's email requires an active database transaction holding Exclusive L0 IdentityEmail lock(s) for both old and new addresses.");
            }

            if (!string.IsNullOrWhiteSpace(user.NormalizedEmail) &&
                !await AppLockResourceFactory.IsTransactionLockHeldAsync(
                    Context,
                    currentTx,
                    AppLockResourceFactory.IdentityEmail(user.NormalizedEmail),
                    requireExclusive: true,
                    cancellationToken))
            {
                throw new InvalidOperationException(
                    "Changing a user's email requires an Exclusive L0 IdentityEmail lock on the previous email address.");
            }

            if (!string.IsNullOrWhiteSpace(nextNormalized) &&
                !await AppLockResourceFactory.IsTransactionLockHeldAsync(
                    Context,
                    currentTx,
                    AppLockResourceFactory.IdentityEmail(nextNormalized),
                    requireExclusive: true,
                    cancellationToken))
            {
                throw new InvalidOperationException(
                    "Changing a user's email requires an Exclusive L0 IdentityEmail lock on the new email address.");
            }
        }

        await base.SetEmailAsync(user, email, cancellationToken);
    }

    public override Task SetPasswordHashAsync(
        RetailFlowIdentityUser user,
        string? passwordHash,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        EnsureUserMatchesCurrentScope(user);
        return base.SetPasswordHashAsync(user, passwordHash, cancellationToken);
    }

    public override Task AddToRoleAsync(
        RetailFlowIdentityUser user,
        string normalizedRoleName,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedRoleName);

        var scope = EnsureUserMatchesCurrentScope(user);
        EnsureRoleAllowedInScope(scope, user, normalizedRoleName);
        return base.AddToRoleAsync(user, normalizedRoleName, cancellationToken);
    }

    public override Task RemoveFromRoleAsync(
        RetailFlowIdentityUser user,
        string normalizedRoleName,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        EnsureUserMatchesCurrentScope(user);
        return base.RemoveFromRoleAsync(user, normalizedRoleName, cancellationToken);
    }

    public override Task<bool> IsInRoleAsync(
        RetailFlowIdentityUser user,
        string normalizedRoleName,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        EnsureUserMatchesCurrentScope(user);
        return base.IsInRoleAsync(user, normalizedRoleName, cancellationToken);
    }

    public override Task<IList<string>> GetRolesAsync(
        RetailFlowIdentityUser user,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        EnsureUserMatchesCurrentScope(user);
        return base.GetRolesAsync(user, cancellationToken);
    }

    public override Task AddClaimsAsync(
        RetailFlowIdentityUser user,
        IEnumerable<Claim> claims,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(claims);
        var claimList = claims as IList<Claim> ?? claims.ToList();
        EnsureClaimsNotReserved(claimList);
        EnsureUserMatchesCurrentScope(user);
        return base.AddClaimsAsync(user, claimList, cancellationToken);
    }

    public override Task RemoveClaimsAsync(
        RetailFlowIdentityUser user,
        IEnumerable<Claim> claims,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(claims);
        var claimList = claims as IList<Claim> ?? claims.ToList();
        EnsureClaimsNotReserved(claimList);
        EnsureUserMatchesCurrentScope(user);
        return base.RemoveClaimsAsync(user, claimList, cancellationToken);
    }

    public override Task ReplaceClaimAsync(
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
        EnsureUserMatchesCurrentScope(user);
        return base.ReplaceClaimAsync(user, claim, newClaim, cancellationToken);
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

    public override Task AddLoginAsync(
        RetailFlowIdentityUser user,
        UserLoginInfo login,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        EnsureUserMatchesCurrentScope(user);
        return base.AddLoginAsync(user, login, cancellationToken);
    }

    public override Task RemoveLoginAsync(
        RetailFlowIdentityUser user,
        string loginProvider,
        string providerKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        EnsureUserMatchesCurrentScope(user);
        return base.RemoveLoginAsync(user, loginProvider, providerKey, cancellationToken);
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

    public override Task SetTokenAsync(
        RetailFlowIdentityUser user,
        string loginProvider,
        string name,
        string? value,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        EnsureUserMatchesCurrentScope(user);

        var valueToStore = value;
        if (loginProvider == InternalLoginProvider &&
            name == AuthenticatorKeyTokenName &&
            !string.IsNullOrWhiteSpace(value))
        {
            valueToStore = TotpCryptoHelper.ProtectSecret(_dataProtectionProvider, value);
        }

        return base.SetTokenAsync(user, loginProvider, name, valueToStore, cancellationToken);
    }

    public override async Task<string?> GetTokenAsync(
        RetailFlowIdentityUser user,
        string loginProvider,
        string name,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        EnsureUserMatchesCurrentScope(user);

        var stored = await base.GetTokenAsync(user, loginProvider, name, cancellationToken);
        if (loginProvider == InternalLoginProvider &&
            name == AuthenticatorKeyTokenName &&
            !string.IsNullOrWhiteSpace(stored))
        {
            return TotpCryptoHelper.UnprotectSecret(_dataProtectionProvider, stored);
        }

        return stored;
    }

    public override Task RemoveTokenAsync(
        RetailFlowIdentityUser user,
        string loginProvider,
        string name,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        EnsureUserMatchesCurrentScope(user);
        return base.RemoveTokenAsync(user, loginProvider, name, cancellationToken);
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
                Context.MerchantAccountMemberships.Any(m =>
                    m.UserId == u.Id &&
                    m.MerchantAccountId == scope.MerchantAccountId &&
                    m.Role == MerchantAccountMembershipRole.Owner &&
                    m.Status != MembershipStatus.Revoked)),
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
