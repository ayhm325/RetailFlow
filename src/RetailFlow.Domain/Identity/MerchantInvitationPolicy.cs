using RetailFlow.Domain.Stores;

namespace RetailFlow.Domain.Identity;

/// <summary>
/// Single authoritative policy defining permitted invitation scope and role combinations
/// under the 2026-12-30 Owner-Approved RetailFlow Invitation &amp; Team Model:
/// 1. AccountScoped + Owner + null StoreRole  (initial Founding Owner onboarding by PlatformAdmin).
/// 2. StoreScoped   + Member + StoreManager   (StoreManager appointment/replacement by Founding Owner).
/// All other combinations (including legacy null-scope invitations, Additional Owner, and StoreStaff) are forbidden.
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

    public static bool IsAllowedContract(
        MerchantInvitationScope? scope,
        MerchantAccountMembershipRole? accountRole,
        StoreMembershipRole? storeRole) =>
        IsInitialFoundingOwnerContract(scope, accountRole, storeRole) ||
        IsStoreManagerAppointmentContract(scope, accountRole, storeRole);
}
