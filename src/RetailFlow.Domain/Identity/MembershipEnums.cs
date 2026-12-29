namespace RetailFlow.Domain.Identity;

public enum MerchantAccountMembershipRole : short
{
    Owner = 1,
    Admin = 2,
    Member = 3
}

public enum MembershipStatus : short
{
    Active = 1,
    Suspended = 2,
    Revoked = 3
}

public enum StoreMembershipRole : short
{
    StoreManager = 1,
    StoreStaff = 2
}

public enum MerchantInvitationScope : short
{
    Account = 1,
    Store = 2
}
