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
        MembershipStatus status = MembershipStatus.Active,
        Guid? userId = null)
    {
        var t0 = DateTimeOffset.UtcNow;
        var resolvedUserId = userId ?? Guid.NewGuid();
        var membership = role == MerchantAccountMembershipRole.Owner
            ? MerchantAccountMembership.CreateInitialFoundingOwner(
                Guid.NewGuid(),
                accountId,
                resolvedUserId,
                t0)
            : MerchantAccountMembership.Create(
                Guid.NewGuid(),
                accountId,
                resolvedUserId,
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
    public void FourBoundaryReplacement_WithEligibleAdminCandidate_CompletesAtomically()
    {
        var now = DateTimeOffset.UtcNow;
        var account = MerchantAccount.Create(Guid.NewGuid(), "Al-Noor Retail", now);
        var previous = CreateMembership(account.Id, role: MerchantAccountMembershipRole.Owner);
        var candidate = CreateMembership(account.Id, role: MerchantAccountMembershipRole.Admin);
        account.DesignateInitialFoundingOwner(previous);

        // Boundary 1: Clear designation
        account.ClearFoundingOwnerDesignationForReplacement(previous.Id, previous);
        Assert.Null(account.FoundingOwnerMembershipId);

        // Boundary 2: Revoke previous owner
        account.RevokePreviousFoundingOwnerForReplacement(previous, now.AddMinutes(1), "ReplacedByAdmin");
        Assert.Equal(MembershipStatus.Revoked, previous.Status);
        Assert.Equal(MerchantAccountMembershipRole.Owner, previous.Role);

        // Boundary 3: Promote candidate
        account.PromoteCandidateForFoundingOwnerReplacement(previous, candidate, now.AddMinutes(2), "PromotedByAdmin");
        Assert.Equal(MerchantAccountMembershipRole.Owner, candidate.Role);
        Assert.Equal(MembershipStatus.Active, candidate.Status);

        // Boundary 4: Complete designation
        account.CompleteFoundingOwnerDesignationForReplacement(previous, candidate);
        Assert.Equal(candidate.Id, account.FoundingOwnerMembershipId);
    }

    [Fact]
    public void FourBoundaryReplacement_EnforcesStrictPreconditionsAcrossAllFourMethods()
    {
        var now = DateTimeOffset.UtcNow;
        var account = MerchantAccount.Create(Guid.NewGuid(), "Al-Noor Retail", now);
        var sameUserId = Guid.NewGuid();
        var previous = CreateMembership(account.Id, role: MerchantAccountMembershipRole.Owner, userId: sameUserId);
        var sameUserCandidate = CreateMembership(account.Id, role: MerchantAccountMembershipRole.Admin, userId: sameUserId);
        var foreignCandidate = CreateMembership(Guid.NewGuid(), role: MerchantAccountMembershipRole.Admin);
        var inactiveCandidate = CreateMembership(account.Id, role: MerchantAccountMembershipRole.Member, status: MembershipStatus.Suspended);
        var ownerCandidate = CreateMembership(account.Id, role: MerchantAccountMembershipRole.Owner);
        var revokedPrevNotDesignated = CreateMembership(account.Id, role: MerchantAccountMembershipRole.Owner, status: MembershipStatus.Revoked);
        var validCandidate = CreateMembership(account.Id, role: MerchantAccountMembershipRole.Member);

        // Clear requires current designation, matching expected id, same account, Owner, Active
        Assert.Throws<InvalidOperationException>(() => account.ClearFoundingOwnerDesignationForReplacement(previous.Id, previous));
        account.DesignateInitialFoundingOwner(previous);
        Assert.Throws<ArgumentException>(() => account.ClearFoundingOwnerDesignationForReplacement(Guid.Empty, previous));
        Assert.Throws<InvalidOperationException>(() => account.ClearFoundingOwnerDesignationForReplacement(Guid.NewGuid(), previous));
        Assert.Throws<InvalidOperationException>(() => account.ClearFoundingOwnerDesignationForReplacement(previous.Id, revokedPrevNotDesignated));

        // Revoke requires cleared designation first
        Assert.Throws<InvalidOperationException>(() => account.RevokePreviousFoundingOwnerForReplacement(previous, now.AddMinutes(1), "TooEarly"));
        account.ClearFoundingOwnerDesignationForReplacement(previous.Id, previous);

        // Promote/Complete reject unrevoked previous
        Assert.Throws<InvalidOperationException>(() => account.PromoteCandidateForFoundingOwnerReplacement(previous, validCandidate, now.AddMinutes(1), "TooEarly"));
        account.RevokePreviousFoundingOwnerForReplacement(previous, now.AddMinutes(1), "Revoked");

        // Promote rejects same UserId, foreign account, inactive candidate, and already-Owner candidate
        Assert.Throws<InvalidOperationException>(() => account.PromoteCandidateForFoundingOwnerReplacement(previous, sameUserCandidate, now.AddMinutes(2), "SameUser"));
        Assert.Throws<InvalidOperationException>(() => account.PromoteCandidateForFoundingOwnerReplacement(previous, foreignCandidate, now.AddMinutes(2), "Foreign"));
        Assert.Throws<InvalidOperationException>(() => account.PromoteCandidateForFoundingOwnerReplacement(previous, inactiveCandidate, now.AddMinutes(2), "Inactive"));
        Assert.Throws<InvalidOperationException>(() => account.PromoteCandidateForFoundingOwnerReplacement(previous, ownerCandidate, now.AddMinutes(2), "AlreadyOwner"));
        Assert.Throws<InvalidOperationException>(() => account.PromoteCandidateForFoundingOwnerReplacement(previous, previous, now.AddMinutes(2), "SameId"));

        // Complete rejects non-Owner candidate
        Assert.Throws<InvalidOperationException>(() => account.CompleteFoundingOwnerDesignationForReplacement(previous, validCandidate));

        account.PromoteCandidateForFoundingOwnerReplacement(previous, validCandidate, now.AddMinutes(2), "Promote");
        Assert.Throws<InvalidOperationException>(() => account.CompleteFoundingOwnerDesignationForReplacement(previous, sameUserCandidate));
        account.CompleteFoundingOwnerDesignationForReplacement(previous, validCandidate);
        Assert.Equal(validCandidate.Id, account.FoundingOwnerMembershipId);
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
    public void OwnerMembership_RejectsGenericCreateChangeRoleAndReactivate()
    {
        var now = DateTimeOffset.UtcNow;
        var account = MerchantAccount.Create(Guid.NewGuid(), "Al-Noor Retail", now);

        // B-09: Generic Create rejects Owner
        var createEx = Assert.Throws<InvalidOperationException>(() =>
            MerchantAccountMembership.Create(Guid.NewGuid(), account.Id, Guid.NewGuid(), MerchantAccountMembershipRole.Owner, now));
        Assert.Contains("AdditionalOwnerDisabled", createEx.Message);

        // Explicit CreateInitialFoundingOwner succeeds
        var owner = CreateMembership(account.Id, role: MerchantAccountMembershipRole.Owner);
        var admin = CreateMembership(account.Id, role: MerchantAccountMembershipRole.Admin);
        account.DesignateInitialFoundingOwner(owner);

        // ChangeRole to or from Owner rejected
        var demoteEx = Assert.Throws<InvalidOperationException>(() =>
            owner.ChangeRole(MerchantAccountMembershipRole.Admin, now.AddMinutes(1), "Demote"));
        Assert.Contains("AdditionalOwnerDisabled", demoteEx.Message);
        var promoteEx = Assert.Throws<InvalidOperationException>(() =>
            admin.ChangeRole(MerchantAccountMembershipRole.Owner, now.AddMinutes(1), "Promote"));
        Assert.Contains("AdditionalOwnerDisabled", promoteEx.Message);

        // B-09: Reactivate on revoked/suspended Owner rejected in Domain
        owner.Revoke("RevokedForTest", now.AddMinutes(2));
        var reactivateEx = Assert.Throws<InvalidOperationException>(() =>
            owner.Reactivate(now.AddMinutes(3), "Reactivate"));
        Assert.Contains("AdditionalOwnerDisabled", reactivateEx.Message);
        Assert.False(account.IsFoundingOwner(owner));
    }
}
