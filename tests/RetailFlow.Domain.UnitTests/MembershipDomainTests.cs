using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Domain.UnitTests;

public sealed class MembershipDomainTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void MerchantAccount_Lifecycle_TransitionsEnforceInvariants()
    {
        var account = MerchantAccount.Create(Guid.NewGuid(), "Acme Commerce", T0);
        Assert.Equal(MerchantAccountStatus.Active, account.Status);

        Assert.Throws<InvalidOperationException>(() => account.Reactivate());
        Assert.Throws<ArgumentException>(() => account.Suspend("bad"));

        account.Suspend("Compliance review in progress");
        Assert.Equal(MerchantAccountStatus.Suspended, account.Status);
        Assert.Throws<InvalidOperationException>(() => account.Suspend("Second suspend"));

        account.Reactivate();
        Assert.Equal(MerchantAccountStatus.Active, account.Status);

        account.Close("Merchant requested closure");
        Assert.Equal(MerchantAccountStatus.Closed, account.Status);
        Assert.Throws<InvalidOperationException>(() => account.Reactivate());
        Assert.Throws<InvalidOperationException>(() => account.Suspend("Cannot suspend closed"));
        Assert.Throws<InvalidOperationException>(() => account.Close("Already closed"));
    }

    [Fact]
    public void MerchantAccountMembership_Create_ValidatesOwnershipKeys()
    {
        Assert.Throws<ArgumentException>(() =>
            MerchantAccountMembership.Create(Guid.Empty, Guid.NewGuid(), Guid.NewGuid(), MerchantAccountMembershipRole.Admin, T0));
        Assert.Throws<ArgumentException>(() =>
            MerchantAccountMembership.Create(Guid.NewGuid(), Guid.Empty, Guid.NewGuid(), MerchantAccountMembershipRole.Admin, T0));
        Assert.Throws<ArgumentException>(() =>
            MerchantAccountMembership.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.Empty, MerchantAccountMembershipRole.Admin, T0));
        Assert.Throws<ArgumentException>(() =>
            MerchantAccountMembership.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), (MerchantAccountMembershipRole)99, T0));
        Assert.Throws<InvalidOperationException>(() =>
            MerchantAccountMembership.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), MerchantAccountMembershipRole.Owner, T0));

        var m = MerchantAccountMembership.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), MerchantAccountMembershipRole.Admin, T0);
        Assert.Equal(MembershipStatus.Active, m.Status);
        Assert.Equal(MerchantAccountMembershipRole.Admin, m.Role);
    }

    [Fact]
    public void MerchantAccountMembership_Transitions_AreIdempotentAndNonDowngrading()
    {
        var m = MerchantAccountMembership.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), MerchantAccountMembershipRole.Admin, T0);

        Assert.False(m.ChangeRole(MerchantAccountMembershipRole.Admin, T0.AddMinutes(1)));
        Assert.True(m.ChangeRole(MerchantAccountMembershipRole.Member, T0.AddMinutes(2), "Demote"));
        Assert.Equal(MerchantAccountMembershipRole.Member, m.Role);

        Assert.True(m.Suspend("Temporary hold", T0.AddMinutes(3)));
        Assert.False(m.Suspend("Repeated hold", T0.AddMinutes(4)));
        Assert.Equal(MembershipStatus.Suspended, m.Status);

        Assert.True(m.Revoke("Offboarded", T0.AddMinutes(5)));
        Assert.False(m.Revoke("Repeated revoke", T0.AddMinutes(6)));
        Assert.Equal(MembershipStatus.Revoked, m.Status);

        // Non-downgrading: cannot suspend or change role while revoked
        Assert.Throws<InvalidOperationException>(() => m.Suspend("Should fail", T0.AddMinutes(7)));
        Assert.Throws<InvalidOperationException>(() => m.ChangeRole(MerchantAccountMembershipRole.Owner, T0.AddMinutes(7)));

        Assert.True(m.Reactivate(T0.AddMinutes(8), "Re-hired"));
        Assert.False(m.Reactivate(T0.AddMinutes(9)));
        Assert.Equal(MembershipStatus.Active, m.Status);
    }

    [Fact]
    public void StoreMembership_ParentRevocation_And_AntiRestoration()
    {
        var sm = StoreMembership.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            StoreMembershipRole.StoreStaff,
            T0);

        Assert.True(sm.RevokeByParent(T0.AddMinutes(1)));
        Assert.Equal(MembershipStatus.Revoked, sm.Status);
        Assert.Equal(StoreMembership.ParentMembershipRevokedReason, sm.StatusReason);
        Assert.False(sm.RevokeByParent(T0.AddMinutes(2)));

        // Anti-restoration: cannot reactivate while parent is not active
        Assert.Throws<InvalidOperationException>(() => sm.Reactivate(isParentMembershipActive: false, T0.AddMinutes(3)));

        // Can reactivate once parent is active
        Assert.True(sm.Reactivate(isParentMembershipActive: true, T0.AddMinutes(4), "Restored"));
        Assert.Equal(MembershipStatus.Active, sm.Status);
        Assert.False(sm.Reactivate(isParentMembershipActive: true, T0.AddMinutes(5)));
    }

    [Fact]
    public void StoreCustomerProfile_AllowsGuestNullAppUserId_RejectsEmptyGuid()
    {
        var guest = StoreCustomerProfile.Create(Guid.NewGuid(), Guid.NewGuid(), null, "Guest Shopper", null, "+962790000000", T0);
        Assert.Null(guest.AppUserId);

        Assert.Throws<ArgumentException>(() =>
            StoreCustomerProfile.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.Empty, "Bad User", null, null, T0));
    }

    [Fact]
    public void MembershipAuditLog_RequiresActorAndAtLeastOneTargetMembership()
    {
        Assert.Throws<ArgumentException>(() =>
            MembershipAuditLog.Create(
                Guid.NewGuid(),
                Guid.NewGuid(),
                null,
                merchantAccountMembershipId: null,
                storeMembershipId: null,
                actorUserId: Guid.NewGuid(),
                action: "Test",
                previousRole: null,
                newRole: null,
                previousStatus: null,
                newStatus: MembershipStatus.Active,
                reason: null,
                createdAtUtc: T0));

        Assert.Throws<ArgumentException>(() =>
            MembershipAuditLog.Create(
                Guid.NewGuid(),
                Guid.NewGuid(),
                null,
                merchantAccountMembershipId: Guid.NewGuid(),
                storeMembershipId: null,
                actorUserId: Guid.Empty,
                action: "Test",
                previousRole: null,
                newRole: null,
                previousStatus: null,
                newStatus: MembershipStatus.Active,
                reason: null,
                createdAtUtc: T0));
    }
}
