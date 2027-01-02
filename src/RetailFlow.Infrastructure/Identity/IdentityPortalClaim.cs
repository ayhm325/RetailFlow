using RetailFlow.Domain.Identity;

namespace RetailFlow.Infrastructure.Identity;

/// <summary>
/// Canonical portal claim derived from the persisted identity category.
/// This claim is not accepted from the client or treated as an independent source of truth.
/// </summary>
public static class IdentityPortalClaim
{
    public const string ClaimType = "rf:portal";

    public static string For(IdentityCategory category) => category switch
    {
        IdentityCategory.PlatformAdmin => "platform",
        IdentityCategory.FoundingOwner => "company",
        IdentityCategory.StoreManager or IdentityCategory.StoreStaff => "merchant",
        IdentityCategory.Customer => "storefront",
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, "Unsupported IdentityCategory.")
    };

    public static bool IsRecognized(string? value) =>
        value is "platform" or "company" or "merchant" or "storefront";

    public static bool HasExactlyOneRecognizedClaim(System.Security.Claims.ClaimsPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);
        var claims = principal.FindAll(ClaimType).ToArray();
        return claims.Length == 1 && IsRecognized(claims[0].Value);
    }
}
