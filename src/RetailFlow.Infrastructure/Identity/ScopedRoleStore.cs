using System.Security.Claims;

using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.Extensions.Options;

using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Identity;

/// <summary>
/// Custom ASP.NET Core Identity RoleStore that reserves the active RoleClaimType
/// strictly for role membership and rejects role-claim mutations attempting to use it.
/// </summary>
public sealed class ScopedRoleStore
    : RoleStore<RetailFlowIdentityRole, RetailFlowDbContext, Guid>
{
    private readonly string _roleClaimType;

    public ScopedRoleStore(
        RetailFlowDbContext context,
        IOptions<IdentityOptions> identityOptions,
        IdentityErrorDescriber? describer = null)
        : base(context, describer)
    {
        ArgumentNullException.ThrowIfNull(identityOptions);
        _roleClaimType = identityOptions.Value.ClaimsIdentity.RoleClaimType;
        if (string.IsNullOrWhiteSpace(_roleClaimType))
        {
            throw new InvalidOperationException("IdentityOptions.ClaimsIdentity.RoleClaimType must be configured.");
        }
    }

    public override Task AddClaimAsync(
        RetailFlowIdentityRole role,
        Claim claim,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(role);
        ArgumentNullException.ThrowIfNull(claim);
        EnsureClaimTypeNotReserved(claim);
        return base.AddClaimAsync(role, claim, cancellationToken);
    }

    public override Task RemoveClaimAsync(
        RetailFlowIdentityRole role,
        Claim claim,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(role);
        ArgumentNullException.ThrowIfNull(claim);
        EnsureClaimTypeNotReserved(claim);
        return base.RemoveClaimAsync(role, claim, cancellationToken);
    }

    private void EnsureClaimTypeNotReserved(Claim claim)
    {
        if (string.Equals(claim.Type, _roleClaimType, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Claim type matching IdentityOptions.ClaimsIdentity.RoleClaimType is reserved for role membership and cannot be mutated via role claims.");
        }

        if (string.Equals(claim.Type, "amr", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Claim type 'amr' is reserved for per-session authentication assurance and cannot be persisted as a role claim.");
        }
    }
}
