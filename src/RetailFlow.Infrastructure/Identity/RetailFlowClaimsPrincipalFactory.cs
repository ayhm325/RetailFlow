using System.Security.Claims;

using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

using RetailFlow.Domain.Identity;

namespace RetailFlow.Infrastructure.Identity;

/// <summary>
/// Generates ClaimsPrincipal with RetailFlow claims: NameIdentifier, Email, Name (= DisplayName), Role (from Identity Roles), and store_id.
/// </summary>
public sealed class RetailFlowClaimsPrincipalFactory
    : UserClaimsPrincipalFactory<RetailFlowIdentityUser, RetailFlowIdentityRole>
{
    private readonly IIdentityLookupScopeAccessor? _scopeAccessor;

    public RetailFlowClaimsPrincipalFactory(
        UserManager<RetailFlowIdentityUser> userManager,
        RoleManager<RetailFlowIdentityRole> roleManager,
        IOptions<IdentityOptions> optionsAccessor,
        IIdentityLookupScopeAccessor? scopeAccessor = null)
        : base(userManager, roleManager, optionsAccessor)
    {
        _scopeAccessor = scopeAccessor;
    }

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(RetailFlowIdentityUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);

        // Replace GUID-based UserName claim with human-readable DisplayName while keeping NameIdentifier as Guid Id.
        var existingName = identity.FindFirst(Options.ClaimsIdentity.UserNameClaimType);
        if (existingName is not null)
        {
            identity.RemoveClaim(existingName);
        }

        // The portal discriminator is generated from persisted IdentityCategory, never from request data.
        foreach (var existingPortalClaim in identity.FindAll(IdentityPortalClaim.ClaimType).ToArray())
        {
            identity.RemoveClaim(existingPortalClaim);
        }
        foreach (var legacyPortalClaim in identity.FindAll("portal").ToArray())
        {
            identity.RemoveClaim(legacyPortalClaim);
        }
        identity.AddClaim(new Claim(IdentityPortalClaim.ClaimType, IdentityPortalClaim.For(user.IdentityCategory)));

        identity.AddClaim(new Claim(ClaimTypes.Name, user.DisplayName));

        if (!string.IsNullOrWhiteSpace(user.Email) && !identity.HasClaim(c => c.Type == ClaimTypes.Email))
        {
            identity.AddClaim(new Claim(ClaimTypes.Email, user.Email));
        }

        if (user.StoreId.HasValue)
        {
            identity.AddClaim(new Claim("store_id", user.StoreId.Value.ToString()));
        }
        else if (_scopeAccessor?.Current is { ScopeType: IdentityScopeType.Company, MerchantAccountId: { } merchantAccountId })
        {
            identity.AddClaim(new Claim("merchant_account_id", merchantAccountId.ToString()));
            identity.AddClaim(new Claim("portal", "company"));
        }

        var mfaEnrolled = user.TwoFactorEnabled &&
                          user.MfaEnrollmentStatus is MfaEnrollmentStatus.Enabled or MfaEnrollmentStatus.ReplacementPending;
        identity.AddClaim(new Claim("mfa_enrolled", mfaEnrolled ? "true" : "false"));

        // Never emit amr=mfa from account state or persisted user/role claims;
        // amr=mfa is a per-session assurance claim issued only after MFA verification in that session.
        foreach (var persistedAmr in identity.FindAll(c => string.Equals(c.Type, "amr", StringComparison.OrdinalIgnoreCase)).ToArray())
        {
            identity.RemoveClaim(persistedAmr);
        }

        return identity;
    }
}
