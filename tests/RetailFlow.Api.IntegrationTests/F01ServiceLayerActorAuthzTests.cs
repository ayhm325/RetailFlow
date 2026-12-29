using Microsoft.EntityFrameworkCore;

using RetailFlow.Application.Identity;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// F-01 regression tests proving service-layer Actor Authorization Boundary cannot be
/// bypassed via direct invocation of MerchantMembershipService or StoreMembershipService.
/// </summary>
public sealed class F01ServiceLayerActorAuthzTests
{
    private static RetailFlowDbContext CreateDbContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
            .UseSqlServer(connectionString)
            .Options;
        return new RetailFlowDbContext(options);
    }

    private static async Task<(Guid AccountId, Guid Store1Id, Guid Store2Id)> SeedAccountAsync(
        RetailFlowDbContext db,
        string prefix)
    {
        var now = DateTimeOffset.UtcNow;
        var account = MerchantAccount.Create(Guid.NewGuid(), $"Acct-{prefix}", now);
        var currency = await db.Currencies.FirstAsync(c => c.Code == "JOD");
        var store1 = Store.Create(Guid.NewGuid(), account.Id, $"S1-{prefix}", $"{prefix}-s1", StoreType.OnlineOnly, StoreStatus.Active, now);
        var store2 = Store.Create(Guid.NewGuid(), account.Id, $"S2-{prefix}", $"{prefix}-s2", StoreType.OnlineOnly, StoreStatus.Active, now);
        db.MerchantAccounts.Add(account);
        db.Stores.AddRange(store1, store2);
        db.StoreSettings.AddRange(
            StoreSettings.Create(Guid.NewGuid(), store1, currency, "Asia/Amman", true, false),
            StoreSettings.Create(Guid.NewGuid(), store2, currency, "Asia/Amman", true, false));
        await db.SaveChangesAsync();
        return (account.Id, store1.Id, store2.Id);
    }

    private static async Task<Guid> SeedUserAsync(RetailFlowDbContext db, Guid storeId, string email)
    {
        var userId = Guid.NewGuid();
        db.Users.Add(new RetailFlowIdentityUser
        {
            Id = userId,
            UserName = userId.ToString("N"),
            NormalizedUserName = userId.ToString("N").ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            DisplayName = email,
            StoreId = storeId,
            IsActive = true,
            EmailConfirmed = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        return userId;
    }

    [Fact]
    public async Task MerchantMembershipService_FailsClosed_WithoutAuthenticatedActor_Or_SpoofedActor()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, store1Id, _) = await SeedAccountAsync(db, "f01-mm");
        var foUserId = await SeedUserAsync(db, store1Id, "fo@f01.test");
        var addUserId = await SeedUserAsync(db, store1Id, "add@f01.test");
        var memberUserId = await SeedUserAsync(db, store1Id, "mem@f01.test");
        var otherUserId = await SeedUserAsync(db, store1Id, "other@f01.test");

        IMerchantMembershipSystemProvisioning prov = new MerchantMembershipService(db, TimeProvider.System);
        var foAm = (await prov.CreateForSystemProvisioningAsync(accountId, foUserId, MerchantAccountMembershipRole.Owner, foUserId, "Seed", CancellationToken.None)).Value!;
        var addAm = (await prov.CreateForSystemProvisioningAsync(accountId, addUserId, MerchantAccountMembershipRole.Owner, foUserId, "Seed", CancellationToken.None)).Value!;
        var memAm = (await prov.CreateForSystemProvisioningAsync(accountId, memberUserId, MerchantAccountMembershipRole.Member, foUserId, "Seed", CancellationToken.None)).Value!;

        // 1. Anonymous (no ICurrentActorAccessor) fails closed even if caller passes foUserId!
        var anonSvc = new MerchantMembershipService(db, TimeProvider.System);
        Assert.Equal("Forbidden", (await anonSvc.RevokeAsync(memAm.Id, foUserId, "TryAnon", CancellationToken.None)).ErrorCode);
        Assert.Equal("Forbidden", (await anonSvc.CreateAsync(accountId, otherUserId, MerchantAccountMembershipRole.Member, foUserId, "TryAnon", CancellationToken.None)).ErrorCode);

        // 2. Spoofed actorUserId mismatch fails closed!
        var addSvc = new MerchantMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(addUserId));
        Assert.Equal("Forbidden", (await addSvc.RevokeAsync(memAm.Id, foUserId, "SpoofFo", CancellationToken.None)).ErrorCode);

        // 3. NULL FoundingOwnerMembershipId fails closed with 409 designation missing on Owner mutations!
        var foSvc = new MerchantMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(foUserId));
        Assert.Equal(MerchantGovernanceErrors.FoundingOwnerDesignationMissing,
            (await foSvc.CreateAsync(accountId, otherUserId, MerchantAccountMembershipRole.Owner, foUserId, "NoFo", CancellationToken.None)).ErrorCode);

        // Designate Founding Owner.
        var account = await db.MerchantAccounts.SingleAsync(a => a.Id == accountId);
        account.DesignateInitialFoundingOwner(foAm);
        await db.SaveChangesAsync();

        // 4. Additional Owner CANNOT revoke/suspend/demote/reactivate another Owner or create Owner.
        Assert.Equal(MerchantGovernanceErrors.FoundingOwnerRequired,
            (await addSvc.CreateAsync(accountId, otherUserId, MerchantAccountMembershipRole.Owner, addUserId, "TryAddOwner", CancellationToken.None)).ErrorCode);
        Assert.Equal(MerchantGovernanceErrors.FoundingOwnerRequired,
            (await addSvc.RevokeAsync(foAm.Id, addUserId, "TryRevokeFo", CancellationToken.None)).ErrorCode);

        // 5. PlatformAdmin kind is rejected by merchant-only MerchantMembershipService (ADR-022).
        var paSvc = new MerchantMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForPlatformAdmin(foUserId));
        Assert.Equal("Forbidden", (await paSvc.RevokeAsync(memAm.Id, foUserId, "PaBypass", CancellationToken.None)).ErrorCode);

        // 6. Member cannot mutate any membership (fails closed with founding_owner_required for Owner target).
        var memSvc = new MerchantMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(memberUserId));
        var memberRevoke = await memSvc.RevokeAsync(addAm.Id, memberUserId, "MemberAttack", CancellationToken.None);
        Assert.False(memberRevoke.Succeeded);
        Assert.Equal(MerchantGovernanceErrors.FoundingOwnerRequired, memberRevoke.ErrorCode);

        // 7. Founding Owner CAN revoke Additional Owner.
        Assert.True((await foSvc.RevokeAsync(addAm.Id, foUserId, "ValidRevoke", CancellationToken.None)).Succeeded);
    }

    [Fact]
    public async Task StoreMembershipService_Enforces_StoreStaffOnly_NoSelfGrant_And_ExactStoreManager()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, store1Id, store2Id) = await SeedAccountAsync(db, "f01-sm");
        var foUserId = await SeedUserAsync(db, store1Id, "fo@f01sm.test");
        var mgrUserId = await SeedUserAsync(db, store1Id, "mgr@f01sm.test");
        var targetUserId = await SeedUserAsync(db, store1Id, "staff@f01sm.test");

        IMerchantMembershipSystemProvisioning acctProv = new MerchantMembershipService(db, TimeProvider.System);
        IStoreMembershipSystemProvisioning storeProv = new StoreMembershipService(db, TimeProvider.System);

        var foAm = (await acctProv.CreateForSystemProvisioningAsync(accountId, foUserId, MerchantAccountMembershipRole.Owner, foUserId, "Seed", CancellationToken.None)).Value!;
        var mgrAm = (await acctProv.CreateForSystemProvisioningAsync(accountId, mgrUserId, MerchantAccountMembershipRole.Admin, foUserId, "Seed", CancellationToken.None)).Value!;
        var targetAm = (await acctProv.CreateForSystemProvisioningAsync(accountId, targetUserId, MerchantAccountMembershipRole.Member, foUserId, "Seed", CancellationToken.None)).Value!;

        var account = await db.MerchantAccounts.SingleAsync(a => a.Id == accountId);
        account.DesignateInitialFoundingOwner(foAm);
        await db.SaveChangesAsync();

        Assert.True((await storeProv.AssignForSystemProvisioningAsync(accountId, store1Id, mgrAm.Id, StoreMembershipRole.StoreManager, foUserId, "Seed", CancellationToken.None)).Succeeded);

        var mgrStoreSvc = new StoreMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(mgrUserId));
        var foStoreSvc = new StoreMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(foUserId));

        // 1. StoreManager CANNOT grant StoreManager.
        Assert.Equal(MerchantGovernanceErrors.StoreManagerGrantForbidden,
            (await mgrStoreSvc.AssignAsync(accountId, store1Id, targetAm.Id, StoreMembershipRole.StoreManager, mgrUserId, "Escalate", CancellationToken.None)).ErrorCode);

        // 2. StoreManager CANNOT self-grant on Store 2.
        Assert.Equal(MerchantGovernanceErrors.SelfGrantForbidden,
            (await mgrStoreSvc.AssignAsync(accountId, store2Id, mgrAm.Id, StoreMembershipRole.StoreStaff, mgrUserId, "SelfGrant", CancellationToken.None)).ErrorCode);

        // 3. StoreManager CANNOT assign StoreStaff on unassigned Store 2.
        Assert.Equal("Forbidden",
            (await mgrStoreSvc.AssignAsync(accountId, store2Id, targetAm.Id, StoreMembershipRole.StoreStaff, mgrUserId, "CrossStore", CancellationToken.None)).ErrorCode);

        // 4. StoreManager CAN assign StoreStaff on assigned Store 1.
        var assigned = await mgrStoreSvc.AssignAsync(accountId, store1Id, targetAm.Id, StoreMembershipRole.StoreStaff, mgrUserId, "ValidAssign", CancellationToken.None);
        Assert.True(assigned.Succeeded, assigned.ErrorMessage);

        // 5. Founding Owner CAN assign StoreStaff on Store 2 even without StoreManager on Store 2.
        var foAssigned = await foStoreSvc.AssignAsync(accountId, store2Id, targetAm.Id, StoreMembershipRole.StoreStaff, foUserId, "FoAssign", CancellationToken.None);
        Assert.True(foAssigned.Succeeded, foAssigned.ErrorMessage);

        // 6. Anonymous caller fails closed.
        var anonStoreSvc = new StoreMembershipService(db, TimeProvider.System);
        Assert.Equal("Forbidden",
            (await anonStoreSvc.RevokeAsync(assigned.Value!.Id, foUserId, "AnonRevoke", CancellationToken.None)).ErrorCode);
    }
}
