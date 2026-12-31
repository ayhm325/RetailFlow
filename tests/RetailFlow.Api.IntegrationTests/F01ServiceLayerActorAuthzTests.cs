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

    private static async Task<Guid> SeedUserAsync(
        RetailFlowDbContext db,
        Guid storeId,
        string email,
        IdentityCategory identityCategory = IdentityCategory.StoreManager)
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
            IdentityCategory = identityCategory,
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

        var account = await db.MerchantAccounts.SingleAsync(a => a.Id == accountId);

        // H-04: Member & Admin targeting an Owner while FoundingOwnerMembershipId is NULL
        // MUST receive Forbidden (never leak founding_owner_designation_missing).
        var adminUserId = await SeedUserAsync(db, store1Id, "admin@f01.test");
        var adminAm = (await prov.CreateForSystemProvisioningAsync(accountId, adminUserId, MerchantAccountMembershipRole.Admin, foUserId, "Seed", CancellationToken.None)).Value!;
        var adminSvc = new MerchantMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(adminUserId));
        var memSvc = new MerchantMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(memberUserId));
        var auditCountBefore = await db.MembershipAuditLogs.CountAsync();

        var memberNoFo = await memSvc.RevokeAsync(addAm.Id, memberUserId, "MemberNoFo", CancellationToken.None);
        Assert.False(memberNoFo.Succeeded);
        Assert.Equal("Forbidden", memberNoFo.ErrorCode);

        var adminNoFo = await adminSvc.RevokeAsync(addAm.Id, adminUserId, "AdminNoFo", CancellationToken.None);
        Assert.False(adminNoFo.Succeeded);
        Assert.Equal("Forbidden", adminNoFo.ErrorCode);

        // Designate Founding Owner.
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

        // 6. H-04: Member & Admin cannot mutate Owner (must receive Forbidden, never founding_owner_required).
        var memberRevoke = await memSvc.RevokeAsync(addAm.Id, memberUserId, "MemberAttack", CancellationToken.None);
        Assert.False(memberRevoke.Succeeded);
        Assert.Equal("Forbidden", memberRevoke.ErrorCode);

        var adminRevoke = await adminSvc.RevokeAsync(addAm.Id, adminUserId, "AdminAttack", CancellationToken.None);
        Assert.False(adminRevoke.Succeeded);
        Assert.Equal("Forbidden", adminRevoke.ErrorCode);

        // Verify anonymous/spoofed/unauthorized rejections wrote ZERO audit rows and left memberships Active.
        Assert.Equal(auditCountBefore, await db.MembershipAuditLogs.CountAsync());
        Assert.Equal(MembershipStatus.Active, (await db.MerchantAccountMemberships.AsNoTracking().SingleAsync(m => m.Id == addAm.Id)).Status);
        Assert.Equal(MembershipStatus.Active, (await db.MerchantAccountMemberships.AsNoTracking().SingleAsync(m => m.Id == memAm.Id)).Status);
        Assert.Equal(MembershipStatus.Active, (await db.MerchantAccountMemberships.AsNoTracking().SingleAsync(m => m.Id == adminAm.Id)).Status);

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
        var targetUserId = await SeedUserAsync(db, store1Id, "staff@f01sm.test", IdentityCategory.StoreStaff);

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

        // 5. Under ADR-024, Store 1's StoreStaff UserId cannot be assigned to Store 2;
        //    Founding Owner CAN assign a Store 2-scoped StoreStaff identity even without a StoreManager on Store 2.
        var crossStoreAssign = await foStoreSvc.AssignAsync(accountId, store2Id, targetAm.Id, StoreMembershipRole.StoreStaff, foUserId, "CrossStoreBlocked", CancellationToken.None);
        Assert.False(crossStoreAssign.Succeeded);
        var target2UserId = await SeedUserAsync(db, store2Id, "staff2@f01sm.test", IdentityCategory.StoreStaff);
        var target2Am = (await acctProv.CreateForSystemProvisioningAsync(accountId, target2UserId, MerchantAccountMembershipRole.Member, foUserId, "Seed", CancellationToken.None)).Value!;
        var foAssigned = await foStoreSvc.AssignAsync(accountId, store2Id, target2Am.Id, StoreMembershipRole.StoreStaff, foUserId, "FoAssign", CancellationToken.None);
        Assert.True(foAssigned.Succeeded, foAssigned.ErrorMessage);

        // 6. Anonymous caller fails closed.
        var anonStoreSvc = new StoreMembershipService(db, TimeProvider.System);
        Assert.Equal("Forbidden",
            (await anonStoreSvc.RevokeAsync(assigned.Value!.Id, foUserId, "AnonRevoke", CancellationToken.None)).ErrorCode);
    }

    [Fact]
    public async Task StoreMembershipService_Blocks_PeerStoreManager_And_SelfTarget_WithoutAuditOrStateChange()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, store1Id, _) = await SeedAccountAsync(db, "f01-h01");
        var foUserId = await SeedUserAsync(db, store1Id, "fo@h01.test");
        var mgr1UserId = await SeedUserAsync(db, store1Id, "mgr1@h01.test");
        var mgr2UserId = await SeedUserAsync(db, store1Id, "mgr2@h01.test");
        var staffUserId = await SeedUserAsync(db, store1Id, "staff@h01.test", IdentityCategory.StoreStaff);

        IMerchantMembershipSystemProvisioning acctProv = new MerchantMembershipService(db, TimeProvider.System);
        IStoreMembershipSystemProvisioning storeProv = new StoreMembershipService(db, TimeProvider.System);

        var foAm = (await acctProv.CreateForSystemProvisioningAsync(accountId, foUserId, MerchantAccountMembershipRole.Owner, foUserId, "Seed", CancellationToken.None)).Value!;
        var mgr1Am = (await acctProv.CreateForSystemProvisioningAsync(accountId, mgr1UserId, MerchantAccountMembershipRole.Admin, foUserId, "Seed", CancellationToken.None)).Value!;
        var mgr2Am = (await acctProv.CreateForSystemProvisioningAsync(accountId, mgr2UserId, MerchantAccountMembershipRole.Admin, foUserId, "Seed", CancellationToken.None)).Value!;
        var staffAm = (await acctProv.CreateForSystemProvisioningAsync(accountId, staffUserId, MerchantAccountMembershipRole.Member, foUserId, "Seed", CancellationToken.None)).Value!;

        var account = await db.MerchantAccounts.SingleAsync(a => a.Id == accountId);
        account.DesignateInitialFoundingOwner(foAm);
        await db.SaveChangesAsync();

        var foSm = (await storeProv.AssignForSystemProvisioningAsync(accountId, store1Id, foAm.Id, StoreMembershipRole.StoreManager, foUserId, "Seed", CancellationToken.None)).Value!;
        var mgr1Sm = (await storeProv.AssignForSystemProvisioningAsync(accountId, store1Id, mgr1Am.Id, StoreMembershipRole.StoreManager, foUserId, "Seed", CancellationToken.None)).Value!;
        var mgr2Sm = (await storeProv.AssignForSystemProvisioningAsync(accountId, store1Id, mgr2Am.Id, StoreMembershipRole.StoreManager, foUserId, "Seed", CancellationToken.None)).Value!;
        var staffSm = (await storeProv.AssignForSystemProvisioningAsync(accountId, store1Id, staffAm.Id, StoreMembershipRole.StoreStaff, foUserId, "Seed", CancellationToken.None)).Value!;

        var auditCountBefore = await db.MembershipAuditLogs.CountAsync();
        var mgr1Svc = new StoreMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(mgr1UserId));
        var foSvc = new StoreMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(foUserId));

        // H-01: Non-FO StoreManager MUST NOT demote, suspend, or revoke peer StoreManager or FO's StoreManager row.
        Assert.Equal("Forbidden", (await mgr1Svc.ChangeRoleAsync(mgr2Sm.Id, StoreMembershipRole.StoreStaff, mgr1UserId, "PeerDemote", CancellationToken.None)).ErrorCode);
        Assert.Equal("Forbidden", (await mgr1Svc.SuspendAsync(mgr2Sm.Id, mgr1UserId, "PeerSuspend", CancellationToken.None)).ErrorCode);
        Assert.Equal("Forbidden", (await mgr1Svc.RevokeAsync(mgr2Sm.Id, mgr1UserId, "PeerRevoke", CancellationToken.None)).ErrorCode);
        Assert.Equal("Forbidden", (await mgr1Svc.RevokeAsync(foSm.Id, mgr1UserId, "FoRevoke", CancellationToken.None)).ErrorCode);
        Assert.Equal("Forbidden", (await mgr1Svc.ChangeRoleAsync(foSm.Id, StoreMembershipRole.StoreStaff, mgr1UserId, "FoDemote", CancellationToken.None)).ErrorCode);

        // Self-target MUST be blocked on ChangeRole, Suspend, Revoke, Reactivate.
        Assert.Equal(MerchantGovernanceErrors.SelfGrantForbidden, (await mgr1Svc.ChangeRoleAsync(mgr1Sm.Id, StoreMembershipRole.StoreStaff, mgr1UserId, "SelfDemote", CancellationToken.None)).ErrorCode);
        Assert.Equal(MerchantGovernanceErrors.SelfGrantForbidden, (await mgr1Svc.SuspendAsync(mgr1Sm.Id, mgr1UserId, "SelfSuspend", CancellationToken.None)).ErrorCode);
        Assert.Equal(MerchantGovernanceErrors.SelfGrantForbidden, (await mgr1Svc.RevokeAsync(mgr1Sm.Id, mgr1UserId, "SelfRevoke", CancellationToken.None)).ErrorCode);
        Assert.Equal(MerchantGovernanceErrors.SelfGrantForbidden, (await mgr1Svc.ReactivateAsync(mgr1Sm.Id, mgr1UserId, "SelfReactivate", CancellationToken.None)).ErrorCode);

        // Verify zero audit rows and untouched DB state after all rejected attempts.
        Assert.Equal(auditCountBefore, await db.MembershipAuditLogs.CountAsync());
        Assert.Equal(StoreMembershipRole.StoreManager, (await db.StoreMemberships.AsNoTracking().SingleAsync(s => s.Id == mgr2Sm.Id)).Role);
        Assert.Equal(MembershipStatus.Active, (await db.StoreMemberships.AsNoTracking().SingleAsync(s => s.Id == mgr2Sm.Id)).Status);
        Assert.Equal(MembershipStatus.Active, (await db.StoreMemberships.AsNoTracking().SingleAsync(s => s.Id == foSm.Id)).Status);

        // Founding Owner CAN suspend, revoke, and reactivate a peer StoreManager (and cannot self-revoke).
        Assert.True((await foSvc.SuspendAsync(mgr2Sm.Id, foUserId, "FoSuspendMgr2", CancellationToken.None)).Succeeded);
        // Non-FO StoreManager MUST NOT reactivate a suspended StoreManager either.
        var auditBeforeReactivate = await db.MembershipAuditLogs.CountAsync();
        Assert.Equal("Forbidden", (await mgr1Svc.ReactivateAsync(mgr2Sm.Id, mgr1UserId, "PeerReactivate", CancellationToken.None)).ErrorCode);
        Assert.Equal(auditBeforeReactivate, await db.MembershipAuditLogs.CountAsync());
        Assert.Equal(MembershipStatus.Suspended, (await db.StoreMemberships.AsNoTracking().SingleAsync(s => s.Id == mgr2Sm.Id)).Status);
        Assert.True((await foSvc.ReactivateAsync(mgr2Sm.Id, foUserId, "FoReactivateMgr2", CancellationToken.None)).Succeeded);

        // StoreManager CAN still revoke/reactivate StoreStaff on the same store.
        Assert.True((await mgr1Svc.RevokeAsync(staffSm.Id, mgr1UserId, "ValidStaffRevoke", CancellationToken.None)).Succeeded);
        Assert.True((await mgr1Svc.ReactivateAsync(staffSm.Id, mgr1UserId, "ValidStaffReactivate", CancellationToken.None)).Succeeded);
    }

    [Fact]
    public async Task LockedSystemProvisioning_FailsClosed_WithoutRequiredAppLocks_H02()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, store1Id, _) = await SeedAccountAsync(db, "f01-h02");
        var userId = await SeedUserAsync(db, store1Id, "user@h02.test");

        IMerchantMembershipSystemProvisioning acctProv = new MerchantMembershipService(db, TimeProvider.System);
        IStoreMembershipSystemProvisioning storeProv = new StoreMembershipService(db, TimeProvider.System);

        // Without active transaction -> fails closed.
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            acctProv.CreateForSystemProvisioningWithinLockedTransactionAsync(
                Guid.NewGuid(), accountId, userId, MerchantAccountMembershipRole.Owner, null, "NoTx", CancellationToken.None));

        // With active transaction but WITHOUT L2 Excl / L2b Excl -> fails closed.
        await using var tx = await db.Database.BeginTransactionAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            acctProv.CreateForSystemProvisioningWithinLockedTransactionAsync(
                tx.TransactionId, accountId, userId, MerchantAccountMembershipRole.Owner, null, "NoLocks", CancellationToken.None));

        // Acquire canonical L0 Excl -> L2 Excl -> L2b Excl -> L4 Excl (strictly no L3 under L4!).
        var userNormalizedEmail = await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.NormalizedEmail).SingleAsync();
        await AppLockResourceFactory.AcquireAsync(db, tx, AppLockResourceFactory.IdentityEmail(userNormalizedEmail!), AppLockMode.Exclusive, CancellationToken.None);
        await AppLockResourceFactory.AcquireAsync(db, tx, AppLockResourceFactory.MerchantAccountOwnerSet(accountId), AppLockMode.Exclusive, CancellationToken.None);
        await AppLockResourceFactory.AcquireAsync(db, tx, AppLockResourceFactory.MerchantAccountUser(accountId, userId), AppLockMode.Exclusive, CancellationToken.None);
        await AppLockResourceFactory.AcquireAsync(db, tx, AppLockResourceFactory.StoreLifecycle(store1Id), AppLockMode.Exclusive, CancellationToken.None);

        var am = await acctProv.CreateForSystemProvisioningWithinLockedTransactionAsync(
            tx.TransactionId, accountId, userId, MerchantAccountMembershipRole.Owner, null, "LockedOk", CancellationToken.None);
        Assert.True(am.Succeeded, am.ErrorMessage);

        var scope = new LockedStoreMembershipScope(am.Value!.Id, store1Id, null, tx.TransactionId);
        var sm = await storeProv.AssignForSystemProvisioningWithinLockedTransactionAsync(
            scope, accountId, store1Id, am.Value!.Id, StoreMembershipRole.StoreManager, null, "LockedOk", CancellationToken.None);
        Assert.True(sm.Succeeded, sm.ErrorMessage);

        await tx.CommitAsync();
        Assert.Equal(1, await db.MerchantAccountMemberships.CountAsync(m => m.Id == am.Value!.Id));
        Assert.Equal(1, await db.StoreMemberships.CountAsync(s => s.Id == sm.Value!.Id));
    }

    [Fact]
    public async Task StoreMembershipService_ConcurrentFoRevoke_Vs_StoreManagerStaffAssign_SerializesWithoutDeadlock_H03()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var dbSetup = CreateDbContext(database.TargetConnectionString);
        await dbSetup.Database.MigrateAsync();

        var (accountId, store1Id, _) = await SeedAccountAsync(dbSetup, "f01-h03");
        var foUserId = await SeedUserAsync(dbSetup, store1Id, "fo@h03.test");
        var mgrUserId = await SeedUserAsync(dbSetup, store1Id, "mgr@h03.test");
        var staffUserId = await SeedUserAsync(dbSetup, store1Id, "staff@h03.test", IdentityCategory.StoreStaff);

        IMerchantMembershipSystemProvisioning acctProv = new MerchantMembershipService(dbSetup, TimeProvider.System);
        IStoreMembershipSystemProvisioning storeProv = new StoreMembershipService(dbSetup, TimeProvider.System);

        var foAm = (await acctProv.CreateForSystemProvisioningAsync(accountId, foUserId, MerchantAccountMembershipRole.Owner, foUserId, "Seed", CancellationToken.None)).Value!;
        var mgrAm = (await acctProv.CreateForSystemProvisioningAsync(accountId, mgrUserId, MerchantAccountMembershipRole.Admin, foUserId, "Seed", CancellationToken.None)).Value!;
        var staffAm = (await acctProv.CreateForSystemProvisioningAsync(accountId, staffUserId, MerchantAccountMembershipRole.Member, foUserId, "Seed", CancellationToken.None)).Value!;

        var account = await dbSetup.MerchantAccounts.SingleAsync(a => a.Id == accountId);
        account.DesignateInitialFoundingOwner(foAm);
        await dbSetup.SaveChangesAsync();

        var mgrSm = (await storeProv.AssignForSystemProvisioningAsync(accountId, store1Id, mgrAm.Id, StoreMembershipRole.StoreManager, foUserId, "Seed", CancellationToken.None)).Value!;

        await using var db1 = CreateDbContext(database.TargetConnectionString);
        await using var db2 = CreateDbContext(database.TargetConnectionString);
        var foSvc = new StoreMembershipService(db1, TimeProvider.System, TestCurrentActorAccessor.ForUser(foUserId));
        var mgrSvc = new StoreMembershipService(db2, TimeProvider.System, TestCurrentActorAccessor.ForUser(mgrUserId));

        var revokeTask = foSvc.RevokeAsync(mgrSm.Id, foUserId, "ConcurrentRevoke", CancellationToken.None);
        var assignTask = mgrSvc.AssignAsync(accountId, store1Id, staffAm.Id, StoreMembershipRole.StoreStaff, mgrUserId, "ConcurrentAssign", CancellationToken.None);

        var results = await Task.WhenAll(
            revokeTask.ContinueWith(t => (t.Result.Succeeded, t.Result.ErrorCode)),
            assignTask.ContinueWith(t => (t.Result.Succeeded, t.Result.ErrorCode)));

        // Founding Owner revoke MUST succeed without deadlock.
        Assert.True(results[0].Succeeded, results[0].ErrorCode);
        // Manager's concurrent assign either succeeded before revoke or was cleanly rejected with Forbidden.
        if (!results[1].Succeeded)
        {
            Assert.Equal("Forbidden", results[1].ErrorCode);
            Assert.Equal(0, await dbSetup.StoreMemberships.CountAsync(s => s.StoreId == store1Id && s.MerchantAccountMembershipId == staffAm.Id));
        }

        Assert.Equal(MembershipStatus.Revoked, (await dbSetup.StoreMemberships.AsNoTracking().SingleAsync(s => s.Id == mgrSm.Id)).Status);
    }
}
