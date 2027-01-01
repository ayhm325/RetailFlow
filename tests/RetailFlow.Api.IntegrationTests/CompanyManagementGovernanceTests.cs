using RetailFlow.Api.IntegrationTests.Helpers;
using Microsoft.EntityFrameworkCore;

using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;
using RetailFlow.Infrastructure.Stores;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// Isolated SQL Server integration tests for Company (MerchantAccount) Founding Owner management:
/// - Rename company (Active only; rejected for non-FO and suspended company).
/// - Create new Store starting in PendingApproval (approved separately by PlatformAdmin).
/// - Appoint and atomically replace the single active StoreManager for a Store belonging to the account.
/// </summary>
public sealed class CompanyManagementGovernanceTests
{
    private static RetailFlowDbContext CreateDbContext(string connectionString) =>
        new(new DbContextOptionsBuilder<RetailFlowDbContext>()
            .UseSqlServer(connectionString)
            .Options);

    private static async Task<Guid> SeedUserAsync(
        RetailFlowDbContext db,
        string email,
        IdentityCategory category,
        Guid? storeId)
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
            IdentityCategory = category,
            IsActive = true,
            EmailConfirmed = true,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        return userId;
    }

    [Fact]
    public async Task FoundingOwner_CanRename_CreatePendingStore_And_AppointOrReplaceSingleStoreManager()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var foUserId = await SeedUserAsync(db, "fo@company.test", IdentityCategory.FoundingOwner, storeId: null);

        var account = MerchantAccount.Create(Guid.NewGuid(), "Company-DEFAULT", DateTimeOffset.UtcNow);
        db.MerchantAccounts.Add(account);
        await db.SaveChangesAsync();

        IMerchantMembershipSystemProvisioning prov = new MerchantMembershipService(db, TimeProvider.System);
        var foAm = await TestMembershipSeedHelper.SeedFoundingOwnerMembershipOnlyAsync(db, account.Id, foUserId);

        account.DesignateInitialFoundingOwner(foAm);
        await db.SaveChangesAsync();

        var foSvc = new CompanyManagementService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(foUserId));

        // 1. FO renames company from default name.
        var renamed = await foSvc.RenameAccountAsync(account.Id, "ABC Trading Co.", CancellationToken.None);
        Assert.True(renamed.Succeeded, renamed.ErrorMessage);
        Assert.Equal("ABC Trading Co.", renamed.Value!.Name);

        // 2. FO creates new Store -> starts in PendingApproval.
        var storeResult = await foSvc.CreatePendingStoreAsync(
            account.Id,
            new CreateCompanyStoreCommand("ABC Electronics", "abc-elec", StoreType.OnlineOnly, "JOD", "Asia/Amman"),
            CancellationToken.None);
        Assert.True(storeResult.Succeeded, storeResult.ErrorMessage);
        Assert.Equal(StoreStatus.PendingApproval, storeResult.Value!.Status);
        var storeId = storeResult.Value.Id;

        // 3. Create StoreManager identities scoped to the newly created Store (ADR-024).
        var mgr1UserId = await SeedUserAsync(db, "mgr1@company.test", IdentityCategory.StoreManager, storeId);
        var mgr2UserId = await SeedUserAsync(db, "mgr2@company.test", IdentityCategory.StoreManager, storeId);
        var mgr1Am = (await prov.CreateForSystemProvisioningAsync(account.Id, mgr1UserId, MerchantAccountMembershipRole.Member, foUserId, "Seed", CancellationToken.None)).Value!;
        var mgr2Am = (await prov.CreateForSystemProvisioningAsync(account.Id, mgr2UserId, MerchantAccountMembershipRole.Member, foUserId, "Seed", CancellationToken.None)).Value!;
        var nonFoSvc = new CompanyManagementService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(mgr1UserId));

        // 4. Non-FO cannot rename or create store.
        Assert.Equal("Forbidden", (await nonFoSvc.RenameAccountAsync(account.Id, "Hacked", CancellationToken.None)).ErrorCode);
        Assert.Equal("Forbidden", (await nonFoSvc.CreatePendingStoreAsync(account.Id, new CreateCompanyStoreCommand("Bad", "bad-slug", StoreType.OnlineOnly), CancellationToken.None)).ErrorCode);

        // 5. FO appoints first active StoreManager.
        var firstMgr = await foSvc.AppointOrReplaceStoreManagerAsync(
            account.Id, storeId, mgr1Am.Id, expectedPreviousStoreMembershipId: null, "Initial manager", CancellationToken.None);
        Assert.True(firstMgr.Succeeded, firstMgr.ErrorMessage);
        Assert.Equal(StoreMembershipRole.StoreManager, firstMgr.Value!.Role);
        Assert.Equal(MembershipStatus.Active, firstMgr.Value.Status);

        // 5. Appointing a second active StoreManager without expectedPreviousStoreMembershipId fails closed!
        var conflict = await foSvc.AppointOrReplaceStoreManagerAsync(
            account.Id, storeId, mgr2Am.Id, expectedPreviousStoreMembershipId: null, "Duplicate attempt", CancellationToken.None);
        Assert.False(conflict.Succeeded);
        Assert.Equal("StoreManagerAlreadyAssigned", conflict.ErrorCode);

        // 6. Atomic replace revokes previous manager and appoints new manager -> strictly 1 active StoreManager remains.
        var replaced = await foSvc.AppointOrReplaceStoreManagerAsync(
            account.Id, storeId, mgr2Am.Id, expectedPreviousStoreMembershipId: firstMgr.Value.StoreMembershipId, "Manager rotation", CancellationToken.None);
        Assert.True(replaced.Succeeded, replaced.ErrorMessage);
        Assert.Equal(firstMgr.Value.StoreMembershipId, replaced.Value!.ReplacedStoreMembershipId);

        await using var verify = CreateDbContext(database.TargetConnectionString);
        var activeManagers = await verify.StoreMemberships.AsNoTracking()
            .Where(sm => sm.StoreId == storeId && sm.Role == StoreMembershipRole.StoreManager && sm.Status == MembershipStatus.Active)
            .ToListAsync();
        Assert.Single(activeManagers);
        Assert.Equal(mgr2Am.Id, activeManagers[0].MerchantAccountMembershipId);
        Assert.Equal(MembershipStatus.Revoked, (await verify.StoreMemberships.AsNoTracking().SingleAsync(sm => sm.Id == firstMgr.Value.StoreMembershipId)).Status);
    }
}
