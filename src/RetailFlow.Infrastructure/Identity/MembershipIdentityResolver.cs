using Microsoft.EntityFrameworkCore;

using RetailFlow.Application.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Identity;

/// <summary>
/// Read-only, fail-closed identity lookup for membership operations.
/// Excludes <c>PlatformAdmin</c> (<c>StoreId == null</c>), deduplicates rows,
/// returns uniform <c>NotFound</c>/<c>AmbiguousCollision</c>, and restores the ambient
/// <see cref="IIdentityLookupScopeAccessor"/> in a <c>try/finally</c> block so
/// <see cref="ScopedUserStore"/> remains intact for Customer and PlatformAdmin flows.
/// </summary>
public sealed class MembershipIdentityResolver : IMembershipIdentityResolver
{
    private readonly RetailFlowDbContext _dbContext;
    private readonly IIdentityLookupScopeAccessor _scopeAccessor;

    public MembershipIdentityResolver(
        RetailFlowDbContext dbContext,
        IIdentityLookupScopeAccessor scopeAccessor)
    {
        _dbContext = dbContext;
        _scopeAccessor = scopeAccessor;
    }

    public async Task<MembershipIdentityLookupResult> ResolveByEmailAsync(
        string email,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return MembershipIdentityLookupResult.NotFound();
        }

        var normalizedEmail = email.Trim().ToUpperInvariant();
        var previousScope = _scopeAccessor.Current;
        try
        {
            _scopeAccessor.SetCurrent(IdentityLookupScope.ForSystemProvisioning());

            var matches = await _dbContext.Users
                .AsNoTracking()
                .Where(u => u.StoreId != null && u.NormalizedEmail == normalizedEmail)
                .Select(u => new
                {
                    u.Id,
                    StoreId = u.StoreId!.Value,
                    u.NormalizedEmail
                })
                .Distinct()
                .Take(2)
                .ToListAsync(cancellationToken);

            return matches.Count switch
            {
                0 => MembershipIdentityLookupResult.NotFound(),
                1 => MembershipIdentityLookupResult.Found(
                    matches[0].Id,
                    matches[0].StoreId,
                    matches[0].NormalizedEmail ?? string.Empty),
                _ => MembershipIdentityLookupResult.AmbiguousCollision()
            };
        }
        finally
        {
            RestoreScope(previousScope);
        }
    }

    public async Task<MembershipIdentityLookupResult> ResolveByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty)
        {
            return MembershipIdentityLookupResult.NotFound();
        }

        var previousScope = _scopeAccessor.Current;
        try
        {
            _scopeAccessor.SetCurrent(IdentityLookupScope.ForSystemProvisioning());

            var matches = await _dbContext.Users
                .AsNoTracking()
                .Where(u => u.StoreId != null && u.Id == userId)
                .Select(u => new
                {
                    u.Id,
                    StoreId = u.StoreId!.Value,
                    u.NormalizedEmail
                })
                .Distinct()
                .Take(2)
                .ToListAsync(cancellationToken);

            return matches.Count switch
            {
                0 => MembershipIdentityLookupResult.NotFound(),
                1 => MembershipIdentityLookupResult.Found(
                    matches[0].Id,
                    matches[0].StoreId,
                    matches[0].NormalizedEmail ?? string.Empty),
                _ => MembershipIdentityLookupResult.AmbiguousCollision()
            };
        }
        finally
        {
            RestoreScope(previousScope);
        }
    }

    private void RestoreScope(IdentityLookupScope? previousScope)
    {
        if (previousScope is null)
        {
            _scopeAccessor.Clear();
        }
        else
        {
            _scopeAccessor.SetCurrent(previousScope);
        }
    }
}
