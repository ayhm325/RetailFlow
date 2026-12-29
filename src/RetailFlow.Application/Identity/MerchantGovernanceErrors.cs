namespace RetailFlow.Application.Identity;

/// <summary>
/// Stable error codes for Phase 2.3 Founding Owner and membership governance enforcement.
/// </summary>
public static class MerchantGovernanceErrors
{
    public const string FoundingOwnerDesignationMissing = "founding_owner_designation_missing";
    public const string FoundingOwnerRequired = "founding_owner_required";
    public const string FoundingOwnerProtected = "founding_owner_protected";
    public const string InvalidFoundingOwnerDesignation = "invalid_founding_owner_designation";
    public const string StoreManagerGrantForbidden = "store_manager_grant_forbidden";
    public const string SelfGrantForbidden = "self_grant_forbidden";
    public const string MembershipRevoked = "membership_revoked";
}
