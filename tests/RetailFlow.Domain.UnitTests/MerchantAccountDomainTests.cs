using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Domain.UnitTests;

public sealed class MerchantAccountDomainTests
{
    [Fact]
    public void Create_WithValidInputs_NormalizesNameAndUtcTimestamp()
    {
        var id = Guid.NewGuid();
        var localTime = new DateTimeOffset(2026, 12, 28, 15, 0, 0, TimeSpan.FromHours(3));

        var account = MerchantAccount.Create(id, "  Al-Noor Retail  ", localTime);

        Assert.Equal(id, account.Id);
        Assert.Equal("Al-Noor Retail", account.Name);
        Assert.Equal(MerchantAccountStatus.Active, account.Status);
        Assert.Equal(TimeSpan.Zero, account.CreatedAtUtc.Offset);
        Assert.Equal(localTime.ToUniversalTime(), account.CreatedAtUtc);
    }

    [Fact]
    public void Create_WithEmptyId_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() =>
            MerchantAccount.Create(Guid.Empty, "Valid Name", DateTimeOffset.UtcNow));

        Assert.Equal("id", ex.ParamName);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithBlankName_ThrowsArgumentException(string name)
    {
        var ex = Assert.Throws<ArgumentException>(() =>
            MerchantAccount.Create(Guid.NewGuid(), name, DateTimeOffset.UtcNow));

        Assert.Equal("name", ex.ParamName);
    }

    [Fact]
    public void Create_WithNameExceedingMaxLength_ThrowsArgumentException()
    {
        var tooLong = new string('A', MerchantAccount.MaxNameLength + 1);

        var ex = Assert.Throws<ArgumentException>(() =>
            MerchantAccount.Create(Guid.NewGuid(), tooLong, DateTimeOffset.UtcNow));

        Assert.Equal("name", ex.ParamName);
    }

    [Fact]
    public void Create_WithInvalidStatus_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() =>
            MerchantAccount.Create(Guid.NewGuid(), "Valid Name", DateTimeOffset.UtcNow, (MerchantAccountStatus)99));

        Assert.Equal("status", ex.ParamName);
    }

    [Fact]
    public void StoreCreate_WithExplicitMerchantAccountId_AssignsOwnership()
    {
        var accountId = Guid.NewGuid();
        var storeId = Guid.NewGuid();

        var store = Store.Create(
            storeId,
            accountId,
            "Flagship",
            "flagship",
            StoreType.OnlineOnly,
            StoreStatus.PendingApproval,
            DateTimeOffset.UtcNow);

        Assert.Equal(storeId, store.Id);
        Assert.Equal(accountId, store.MerchantAccountId);
        Assert.Null(store.MerchantAccount);
    }

    [Fact]
    public void StoreCreate_WithEmptyMerchantAccountId_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() =>
            Store.Create(
                Guid.NewGuid(),
                Guid.Empty,
                "Flagship",
                "flagship",
                StoreType.OnlineOnly,
                StoreStatus.PendingApproval,
                DateTimeOffset.UtcNow));

        Assert.Equal("merchantAccountId", ex.ParamName);
    }

    [Fact]
    public void StoreCreate_LegacyOverload_CreatesDistinctMerchantAccountAndPreservesLifecycle()
    {
        var storeId = Guid.NewGuid();
        var createdAt = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);

        var store = Store.Create(
            storeId,
            "Legacy Store",
            "legacy-store",
            StoreType.Physical,
            StoreStatus.PendingApproval,
            createdAt);

        Assert.NotEqual(Guid.Empty, store.MerchantAccountId);
        Assert.NotEqual(store.Id, store.MerchantAccountId);
        Assert.NotNull(store.MerchantAccount);
        Assert.Equal(store.MerchantAccountId, store.MerchantAccount!.Id);

        store.Approve(createdAt.AddMinutes(5));
        Assert.Equal(StoreStatus.Active, store.Status);

        store.Suspend("Temporary review", StoreSuspensionKind.Temporary, createdAt.AddMinutes(10));
        Assert.Equal(StoreStatus.Suspended, store.Status);

        store.Reactivate(createdAt.AddMinutes(15));
        Assert.Equal(StoreStatus.Active, store.Status);
    }

    private static MerchantAccountMembership CreateMembership(
        Guid accountId,
        MerchantAccountMembershipRole role = MerchantAccountMembershipRole.Owner,
        MembershipStatus status = MembershipStatus.Active)
    {
        var t0 = DateTimeOffset.UtcNow;
        var membership = MerchantAccountMembership.Create(
            Guid.NewGuid(),
            accountId,
            Guid.NewGuid(),
            role,
            t0);

        if (status == MembershipStatus.Suspended)
        {
            membership.Suspend("Test suspension", t0.AddMinutes(1));
        }
        else if (status == MembershipStatus.Revoked)
        {
            membership.Revoke("Test revocation", t0.AddMinutes(1));
        }

        return membership;
    }

    [Fact]
    public void Create_LeavesFoundingOwnerMembershipIdNullForBootstrapAndLegacyTransition()
    {
        var account = MerchantAccount.Create(Guid.NewGuid(), "Bootstrap Store", DateTimeOffset.UtcNow);

        Assert.Null(account.FoundingOwnerMembershipId);
    }

    [Fact]
    public void DesignateInitialFoundingOwner_WhenNullAndEligibleOwner_SetsMembershipId()
    {
        var account = MerchantAccount.Create(Guid.NewGuid(), "Al-Noor Retail", DateTimeOffset.UtcNow);
        var owner = CreateMembership(account.Id);

        account.DesignateInitialFoundingOwner(owner);

        Assert.Equal(owner.Id, account.FoundingOwnerMembershipId);
    }

    [Fact]
    public void DesignateInitialFoundingOwner_WithNullMembership_ThrowsArgumentNullException()
    {
        var account = MerchantAccount.Create(Guid.NewGuid(), "Al-Noor Retail", DateTimeOffset.UtcNow);

        var ex = Assert.Throws<ArgumentNullException>(() => account.DesignateInitialFoundingOwner(null!));

        Assert.Equal("membership", ex.ParamName);
        Assert.Null(account.FoundingOwnerMembershipId);
    }

    [Fact]
    public void DesignateInitialFoundingOwner_WithMembershipFromAnotherAccount_ThrowsInvalidOperationException()
    {
        var account = MerchantAccount.Create(Guid.NewGuid(), "Al-Noor Retail", DateTimeOffset.UtcNow);
        var foreignOwner = CreateMembership(Guid.NewGuid());

        Assert.Throws<InvalidOperationException>(() => account.DesignateInitialFoundingOwner(foreignOwner));
        Assert.Null(account.FoundingOwnerMembershipId);
    }

    [Theory]
    [InlineData(MerchantAccountMembershipRole.Admin)]
    [InlineData(MerchantAccountMembershipRole.Member)]
    public void DesignateInitialFoundingOwner_WithNonOwnerRole_ThrowsInvalidOperationException(
        MerchantAccountMembershipRole role)
    {
        var account = MerchantAccount.Create(Guid.NewGuid(), "Al-Noor Retail", DateTimeOffset.UtcNow);
        var nonOwner = CreateMembership(account.Id, role: role);

        Assert.Throws<InvalidOperationException>(() => account.DesignateInitialFoundingOwner(nonOwner));
        Assert.Null(account.FoundingOwnerMembershipId);
    }

    [Theory]
    [InlineData(MembershipStatus.Suspended)]
    [InlineData(MembershipStatus.Revoked)]
    public void DesignateInitialFoundingOwner_WithInactiveOwner_ThrowsInvalidOperationException(
        MembershipStatus status)
    {
        var account = MerchantAccount.Create(Guid.NewGuid(), "Al-Noor Retail", DateTimeOffset.UtcNow);
        var inactiveOwner = CreateMembership(account.Id, status: status);

        Assert.Throws<InvalidOperationException>(() => account.DesignateInitialFoundingOwner(inactiveOwner));
        Assert.Null(account.FoundingOwnerMembershipId);
    }

    [Fact]
    public void DesignateInitialFoundingOwner_WhenAlreadyDesignated_ThrowsInvalidOperationException()
    {
        var account = MerchantAccount.Create(Guid.NewGuid(), "Al-Noor Retail", DateTimeOffset.UtcNow);
        var first = CreateMembership(account.Id);
        var second = CreateMembership(account.Id);
        account.DesignateInitialFoundingOwner(first);

        Assert.Throws<InvalidOperationException>(() => account.DesignateInitialFoundingOwner(second));
        Assert.Equal(first.Id, account.FoundingOwnerMembershipId);
    }

    [Fact]
    public void ReplaceFoundingOwner_WithMatchingPreviousIdAndEligibleOwner_UpdatesDesignation()
    {
        var account = MerchantAccount.Create(Guid.NewGuid(), "Al-Noor Retail", DateTimeOffset.UtcNow);
        var first = CreateMembership(account.Id);
        var second = CreateMembership(account.Id);
        account.DesignateInitialFoundingOwner(first);

        account.ReplaceFoundingOwner(first.Id, second);

        Assert.Equal(second.Id, account.FoundingOwnerMembershipId);
    }

    [Fact]
    public void ReplaceFoundingOwner_WithEmptyPreviousIdOrNullNewMembership_Throws()
    {
        var account = MerchantAccount.Create(Guid.NewGuid(), "Al-Noor Retail", DateTimeOffset.UtcNow);
        var first = CreateMembership(account.Id);
        var second = CreateMembership(account.Id);
        account.DesignateInitialFoundingOwner(first);

        var prevEx = Assert.Throws<ArgumentException>(() => account.ReplaceFoundingOwner(Guid.Empty, second));
        Assert.Equal("expectedPreviousMembershipId", prevEx.ParamName);

        var newEx = Assert.Throws<ArgumentNullException>(() => account.ReplaceFoundingOwner(first.Id, null!));
        Assert.Equal("newMembership", newEx.ParamName);

        Assert.Equal(first.Id, account.FoundingOwnerMembershipId);
    }

    [Fact]
    public void ReplaceFoundingOwner_WithForeignNonOwnerOrInactiveCandidate_ThrowsInvalidOperationException()
    {
        var account = MerchantAccount.Create(Guid.NewGuid(), "Al-Noor Retail", DateTimeOffset.UtcNow);
        var first = CreateMembership(account.Id);
        account.DesignateInitialFoundingOwner(first);

        var foreign = CreateMembership(Guid.NewGuid());
        var admin = CreateMembership(account.Id, role: MerchantAccountMembershipRole.Admin);
        var member = CreateMembership(account.Id, role: MerchantAccountMembershipRole.Member);
        var suspended = CreateMembership(account.Id, status: MembershipStatus.Suspended);
        var revoked = CreateMembership(account.Id, status: MembershipStatus.Revoked);

        Assert.Throws<InvalidOperationException>(() => account.ReplaceFoundingOwner(first.Id, foreign));
        Assert.Throws<InvalidOperationException>(() => account.ReplaceFoundingOwner(first.Id, admin));
        Assert.Throws<InvalidOperationException>(() => account.ReplaceFoundingOwner(first.Id, member));
        Assert.Throws<InvalidOperationException>(() => account.ReplaceFoundingOwner(first.Id, suspended));
        Assert.Throws<InvalidOperationException>(() => account.ReplaceFoundingOwner(first.Id, revoked));
        Assert.Equal(first.Id, account.FoundingOwnerMembershipId);
    }

    [Fact]
    public void ReplaceFoundingOwner_WhenNotYetDesignated_ThrowsInvalidOperationException()
    {
        var account = MerchantAccount.Create(Guid.NewGuid(), "Al-Noor Retail", DateTimeOffset.UtcNow);
        var candidate = CreateMembership(account.Id);

        Assert.Throws<InvalidOperationException>(() => account.ReplaceFoundingOwner(Guid.NewGuid(), candidate));
        Assert.Null(account.FoundingOwnerMembershipId);
    }

    [Fact]
    public void ReplaceFoundingOwner_WithMismatchedPreviousId_ThrowsInvalidOperationException()
    {
        var account = MerchantAccount.Create(Guid.NewGuid(), "Al-Noor Retail", DateTimeOffset.UtcNow);
        var first = CreateMembership(account.Id);
        var second = CreateMembership(account.Id);
        account.DesignateInitialFoundingOwner(first);

        Assert.Throws<InvalidOperationException>(() => account.ReplaceFoundingOwner(Guid.NewGuid(), second));
        Assert.Equal(first.Id, account.FoundingOwnerMembershipId);
    }

    [Fact]
    public void ReplaceFoundingOwner_WithSameMembershipId_ThrowsInvalidOperationException()
    {
        var account = MerchantAccount.Create(Guid.NewGuid(), "Al-Noor Retail", DateTimeOffset.UtcNow);
        var first = CreateMembership(account.Id);
        account.DesignateInitialFoundingOwner(first);

        Assert.Throws<InvalidOperationException>(() => account.ReplaceFoundingOwner(first.Id, first));
        Assert.Equal(first.Id, account.FoundingOwnerMembershipId);
    }

    [Fact]
    public void IsFoundingOwner_WithMembership_ValidatesDesignationAccountRoleAndStatus()
    {
        var account = MerchantAccount.Create(Guid.NewGuid(), "Al-Noor Retail", DateTimeOffset.UtcNow);
        var otherAccountId = Guid.NewGuid();
        var owner = CreateMembership(account.Id);
        var secondOwner = CreateMembership(account.Id);
        var foreignOwner = CreateMembership(otherAccountId);

        Assert.False(account.IsFoundingOwner(owner));
        Assert.False(account.IsFoundingOwner(owner.Id));
        Assert.False(account.IsFoundingOwner(null));
        Assert.False(account.IsFoundingOwner(Guid.Empty));

        account.DesignateInitialFoundingOwner(owner);

        Assert.True(account.IsFoundingOwner(owner));
        Assert.True(account.IsFoundingOwner(owner.Id));
        Assert.False(account.IsFoundingOwner(secondOwner));
        Assert.False(account.IsFoundingOwner(secondOwner.Id));
        Assert.False(account.IsFoundingOwner(foreignOwner));
        Assert.False(account.IsFoundingOwner(null));
        Assert.False(account.IsFoundingOwner(Guid.Empty));

        owner.Suspend("SuspendedForTest", DateTimeOffset.UtcNow);
        Assert.False(account.IsFoundingOwner(owner));
    }

    [Fact]
    public void IsFoundingOwner_WhenMembershipDemotedFromOwner_ReturnsFalse()
    {
        var account = MerchantAccount.Create(Guid.NewGuid(), "Al-Noor Retail", DateTimeOffset.UtcNow);
        var owner = CreateMembership(account.Id);
        account.DesignateInitialFoundingOwner(owner);

        owner.ChangeRole(MerchantAccountMembershipRole.Admin, DateTimeOffset.UtcNow, "Demoted");

        Assert.False(account.IsFoundingOwner(owner));
    }
}
