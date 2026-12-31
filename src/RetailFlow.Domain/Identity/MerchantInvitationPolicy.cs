using RetailFlow.Domain.Stores;

namespace RetailFlow.Domain.Identity;

/// <summary>
/// Single authoritative policy defining permitted invitation scope and role combinations
/// under the Owner-Approved RetailFlow Invitation &amp; Team Model (updated ADR-024, 2026-12-30/31):
/// 1. AccountScoped + Owner  + null StoreRole  (initial Founding Owner onboarding by PlatformAdmin).
/// 2. StoreScoped   + Member + StoreManager    (StoreManager appointment/replacement by Founding Owner).
/// 3. StoreScoped   + Member + StoreStaff      (StoreStaff onboarding by active StoreManager of that store).
/// All other combinations (including legacy null-scope invitations and Additional Owner) are forbidden.
/// </summary>
public static class MerchantInvitationPolicy
{
    public static bool IsInitialFoundingOwnerContract(
        MerchantInvitationScope? scope,
        MerchantAccountMembershipRole? accountRole,
        StoreMembershipRole? storeRole) =>
        scope == MerchantInvitationScope.Account &&
        accountRole == MerchantAccountMembershipRole.Owner &&
        storeRole is null;

    public static bool IsStoreManagerAppointmentContract(
        MerchantInvitationScope? scope,
        MerchantAccountMembershipRole? accountRole,
        StoreMembershipRole? storeRole) =>
        scope == MerchantInvitationScope.Store &&
        accountRole == MerchantAccountMembershipRole.Member &&
        storeRole == StoreMembershipRole.StoreManager;

    public static bool IsStoreStaffInvitationContract(
        MerchantInvitationScope? scope,
        MerchantAccountMembershipRole? accountRole,
        StoreMembershipRole? storeRole) =>
        scope == MerchantInvitationScope.Store &&
        accountRole == MerchantAccountMembershipRole.Member &&
        storeRole == StoreMembershipRole.StoreStaff;

    public static bool IsAllowedContract(
        MerchantInvitationScope? scope,
        MerchantAccountMembershipRole? accountRole,
        StoreMembershipRole? storeRole) =>
        IsInitialFoundingOwnerContract(scope, accountRole, storeRole) ||
        IsStoreManagerAppointmentContract(scope, accountRole, storeRole) ||
        IsStoreStaffInvitationContract(scope, accountRole, storeRole);
}
