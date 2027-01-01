using System.Data;
using System.Net;
using System.Net.Http.Json;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using RetailFlow.Api.IntegrationTests.Helpers;
using RetailFlow.Application.Identity;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// Plan v4 verification suite for PORTAL-F02:
/// - Centralized IsActorUserActive check in MerchantGovernanceAuthorization.AuthorizeStoreMembershipMutationAsync
/// - Zero new L6 Shared lock; relies on existing L2 Shared / L2 Exclusive (MerchantAccountOwnerSet)
/// - Direct service-layer rejections leave StoreMemberships and MembershipAuditLogs untouched
/// - SQL Server sys.dm_tran_locks proofs for GRANT and WAIT ordering
/// - Separate HTTP auth-contract rejection assertion (401 or 403)
/// </summary>
public sealed class PortalF02ActiveActorAuthorizationTests
{
    private const string Password = "Str0ngPassphrase!2026";

    private static RetailFlowDbContext CreateDbContext(string connectionString) =>
        new(new DbContextOptionsBuilder<RetailFlowDbContext>()
            .UseSqlServer(connectionString)
            .Options);

    private static WebApplicationFactory<Program> CreateFactory(string connectionString) =>
        new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseSetting("environment", "Development");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var settings = new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:RetailFlow"] = connectionString,
                        ["RETAILFLOW_CONNECTION"] = connectionString,
                        ["Email:RequireConfiguredInProduction"] = "false",
                        ["RateLimiting:UseRedis"] = "false",
                        ["BreachedPassword:Enabled"] = "false"
                    };
                    TestDataProtectionCertHelper.ApplyTestCertificate(settings);
                    config.AddInMemoryCollection(settings);
                });
                builder.ConfigureTestServices(services =>
                {
                    services.Configure<PlatformSecurityOptions>(o => o.RequireMerchantMfa = false);
                });
            });

    private static async Task<(Guid AccountId, Guid Store1Id, Guid Store2Id, string Store1Slug)> SeedAccountAndTwoStoresAsync(
        RetailFlowDbContext db,
        string prefix)
    {
        var currency = await db.Currencies.FirstAsync(c => c.Code == "JOD");
        var now = DateTimeOffset.UtcNow;
        var account = MerchantAccount.Create(Guid.NewGuid(), $"{prefix}-co", now);
        var slug1 = $"{prefix}-s1";
        var store1 = Store.Create(Guid.NewGuid(), account.Id, $"{prefix} S1", slug1, StoreType.OnlineOnly, StoreStatus.Active, now);
        var store2 = Store.Create(Guid.NewGuid(), account.Id, $"{prefix} S2", $"{prefix}-s2", StoreType.OnlineOnly, StoreStatus.Active, now);

        db.MerchantAccounts.Add(account);
        db.Stores.AddRange(store1, store2);
        db.StoreSettings.AddRange(
            StoreSettings.Create(Guid.NewGuid(), store1, currency, "Asia/Amman", true, false),
            StoreSettings.Create(Guid.NewGuid(), store2, currency, "Asia/Amman", true, false));
        await db.SaveChangesAsync();

        return (account.Id, store1.Id, store2.Id, slug1);
    }

    private static async Task<(Guid FoUserId, Guid FoAccountMembershipId)> SeedFoundingOwnerAsync(
        RetailFlowDbContext db,
        Guid accountId,
        string email)
    {
        var now = DateTimeOffset.UtcNow;
        var user = new RetailFlowIdentityUser
        {
            Id = Guid.NewGuid(),
            UserName = $"{Guid.NewGuid():N}",
            NormalizedUserName = $"{Guid.NewGuid():N}".ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            EmailConfirmed = true,
            DisplayName = email,
            StoreId = null,
            IdentityCategory = IdentityCategory.FoundingOwner,
            IsActive = true,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            ConcurrencyStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = now
        };
        db.Users.Add(user);

        var membership = MerchantAccountMembership.CreateInitialFoundingOwner(Guid.NewGuid(), accountId, user.Id, now);
        db.MerchantAccountMemberships.Add(membership);
        await db.SaveChangesAsync();

        var account = await db.MerchantAccounts.SingleAsync(a => a.Id == accountId);
        account.DesignateInitialFoundingOwner(membership);
        await db.SaveChangesAsync();

        return (user.Id, membership.Id);
    }

    private static async Task<(Guid UserId, Guid AccountMembershipId)> SeedStoreScopedUserWithParentAsync(
        RetailFlowDbContext db,
        Guid accountId,
        Guid storeId,
        string email,
        IdentityCategory category,
        bool isActive = true)
    {
        var now = DateTimeOffset.UtcNow;
        var user = new RetailFlowIdentityUser
        {
            Id = Guid.NewGuid(),
            UserName = $"{Guid.NewGuid():N}",
            NormalizedUserName = $"{Guid.NewGuid():N}".ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            EmailConfirmed = true,
            DisplayName = email,
            StoreId = storeId,
            IdentityCategory = category,
            IsActive = isActive,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            ConcurrencyStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = now
        };
        db.Users.Add(user);

        var parent = MerchantAccountMembership.Create(Guid.NewGuid(), accountId, user.Id, MerchantAccountMembershipRole.Member, now);
        db.MerchantAccountMemberships.Add(parent);
        await db.SaveChangesAsync();

        return (user.Id, parent.Id);
    }

    private static async Task<StoreMembership> SeedStoreMembershipAsync(
        RetailFlowDbContext db,
        Guid accountId,
        Guid storeId,
        Guid parentMembershipId,
        StoreMembershipRole role,
        MembershipStatus status = MembershipStatus.Active)
    {
        var now = DateTimeOffset.UtcNow;
        var sm = StoreMembership.Create(Guid.NewGuid(), accountId, storeId, parentMembershipId, role, now);
        if (status == MembershipStatus.Suspended)
        {
            sm.Suspend("Seed suspended", now);
        }
        else if (status == MembershipStatus.Revoked)
        {
            sm.Revoke("Seed revoked", now);
        }

        db.StoreMemberships.Add(sm);
        await db.SaveChangesAsync();
        return sm;
    }

    private static async Task WaitForAppLockStateAsync(
        string connectionString,
        string expectedFullResource,
        string expectedMode,
        string expectedStatus,
        int timeoutSeconds = 10)
    {
        var prefix = expectedFullResource.Length > 32 ? expectedFullResource[..32] : expectedFullResource;
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);

        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync();

        while (DateTime.UtcNow < deadline)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT COUNT(1)
                FROM sys.dm_tran_locks AS l
                WHERE l.resource_database_id = DB_ID()
                  AND l.resource_type = N'APPLICATION'
                  AND l.request_mode = @mode
                  AND l.request_status = @status
                  AND l.resource_description LIKE @prefix;
                """;
            cmd.Parameters.AddWithValue("@mode", expectedMode);
            cmd.Parameters.AddWithValue("@status", expectedStatus);
            cmd.Parameters.AddWithValue("@prefix", "%" + prefix + "%");

            if (Convert.ToInt32(await cmd.ExecuteScalarAsync()) > 0)
            {
                return;
            }

            await Task.Delay(25);
        }

        throw new TimeoutException(
            $"Timed out waiting for APPLICATION lock '{expectedFullResource}' (mode={expectedMode}, status={expectedStatus}).");
    }

    private static async Task AcquireBarrierLockAsync(
        SqlConnection conn,
        SqlTransaction tx,
        string resource,
        string lockMode)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            DECLARE @rc int;
            EXEC @rc = sys.sp_getapplock
                @Resource = @res,
                @LockMode = @mode,
                @LockOwner = 'Transaction',
                @LockTimeout = 10000;
            SELECT @rc;
            """;
        cmd.Parameters.AddWithValue("@res", resource);
        cmd.Parameters.AddWithValue("@mode", lockMode);
        var rc = Convert.ToInt32(await cmd.ExecuteScalarAsync());
        Assert.True(rc >= 0, $"Barrier lock acquisition failed for '{resource}' ({lockMode}) with code {rc}.");
    }

    [Fact]
    public async Task ActiveStoreManager_CanAssignSuspendAndReactivateStoreStaff_OnAssignedStore()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, store1Id, _, _) = await SeedAccountAndTwoStoresAsync(db, "f02-actsm");
        var (mgrUserId, mgrParentId) = await SeedStoreScopedUserWithParentAsync(db, accountId, store1Id, "mgr@f02act.test", IdentityCategory.StoreManager, isActive: true);
        _ = await SeedStoreMembershipAsync(db, accountId, store1Id, mgrParentId, StoreMembershipRole.StoreManager);
        var (_, staffParentId) = await SeedStoreScopedUserWithParentAsync(db, accountId, store1Id, "staff@f02act.test", IdentityCategory.StoreStaff, isActive: true);

        var svc = new StoreMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(mgrUserId));

        var assigned = await svc.AssignAsync(accountId, store1Id, staffParentId, StoreMembershipRole.StoreStaff, mgrUserId, "Assign", CancellationToken.None);
        Assert.True(assigned.Succeeded, $"{assigned.ErrorCode}: {assigned.ErrorMessage}");

        var suspended = await svc.SuspendAsync(assigned.Value!.Id, mgrUserId, "Suspend", CancellationToken.None);
        Assert.True(suspended.Succeeded, $"{suspended.ErrorCode}: {suspended.ErrorMessage}");
        Assert.Equal(MembershipStatus.Suspended, suspended.Value!.Status);

        var reactivated = await svc.ReactivateAsync(assigned.Value.Id, mgrUserId, "Reactivate", CancellationToken.None);
        Assert.True(reactivated.Succeeded, $"{reactivated.ErrorCode}: {reactivated.ErrorMessage}");
        Assert.Equal(MembershipStatus.Active, reactivated.Value!.Status);
    }

    [Fact]
    public async Task InactiveStoreManager_RejectedAcrossAllMutations_WithZeroSideEffects()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, store1Id, _, _) = await SeedAccountAndTwoStoresAsync(db, "f02-inact");
        var (mgrUserId, mgrParentId) = await SeedStoreScopedUserWithParentAsync(db, accountId, store1Id, "mgr@f02inact.test", IdentityCategory.StoreManager, isActive: false);
        _ = await SeedStoreMembershipAsync(db, accountId, store1Id, mgrParentId, StoreMembershipRole.StoreManager);

        var (_, assignStaffParentId) = await SeedStoreScopedUserWithParentAsync(db, accountId, store1Id, "s-assign@f02inact.test", IdentityCategory.StoreStaff);
        var (_, activeStaffParentId) = await SeedStoreScopedUserWithParentAsync(db, accountId, store1Id, "s-active@f02inact.test", IdentityCategory.StoreStaff);
        var (_, suspStaffParentId) = await SeedStoreScopedUserWithParentAsync(db, accountId, store1Id, "s-susp@f02inact.test", IdentityCategory.StoreStaff);

        var activeStaffSm = await SeedStoreMembershipAsync(db, accountId, store1Id, activeStaffParentId, StoreMembershipRole.StoreStaff, MembershipStatus.Active);
        var suspStaffSm = await SeedStoreMembershipAsync(db, accountId, store1Id, suspStaffParentId, StoreMembershipRole.StoreStaff, MembershipStatus.Suspended);

        var initialMembershipCount = await db.StoreMemberships.AsNoTracking().CountAsync();
        var initialAuditCount = await db.MembershipAuditLogs.AsNoTracking().CountAsync();

        var svc = new StoreMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(mgrUserId));

        var assignRes = await svc.AssignAsync(accountId, store1Id, assignStaffParentId, StoreMembershipRole.StoreStaff, mgrUserId, "TryAssign", CancellationToken.None);
        Assert.False(assignRes.Succeeded);
        Assert.Equal("Forbidden", assignRes.ErrorCode);

        var changeRoleRes = await svc.ChangeRoleAsync(activeStaffSm.Id, StoreMembershipRole.StoreStaff, mgrUserId, "TryChangeRole", CancellationToken.None);
        Assert.False(changeRoleRes.Succeeded);
        Assert.Equal("Forbidden", changeRoleRes.ErrorCode);

        var suspendRes = await svc.SuspendAsync(activeStaffSm.Id, mgrUserId, "TrySuspend", CancellationToken.None);
        Assert.False(suspendRes.Succeeded);
        Assert.Equal("Forbidden", suspendRes.ErrorCode);

        var revokeRes = await svc.RevokeAsync(activeStaffSm.Id, mgrUserId, "TryRevoke", CancellationToken.None);
        Assert.False(revokeRes.Succeeded);
        Assert.Equal("Forbidden", revokeRes.ErrorCode);

        var reactivateRes = await svc.ReactivateAsync(suspStaffSm.Id, mgrUserId, "TryReactivate", CancellationToken.None);
        Assert.False(reactivateRes.Succeeded);
        Assert.Equal("Forbidden", reactivateRes.ErrorCode);

        await using var verifyDb = CreateDbContext(database.TargetConnectionString);
        Assert.Equal(initialMembershipCount, await verifyDb.StoreMemberships.AsNoTracking().CountAsync());
        Assert.Equal(initialAuditCount, await verifyDb.MembershipAuditLogs.AsNoTracking().CountAsync());
        Assert.Equal(MembershipStatus.Active, (await verifyDb.StoreMemberships.AsNoTracking().SingleAsync(s => s.Id == activeStaffSm.Id)).Status);
        Assert.Equal(MembershipStatus.Suspended, (await verifyDb.StoreMemberships.AsNoTracking().SingleAsync(s => s.Id == suspStaffSm.Id)).Status);
    }

    /// <summary>
    /// Synthetic Defense-in-Depth Test (Plan v4 Scenario #7):
    /// Bypassing normal IdentityExclusivityGuard rules, inserts a synthetic active StoreManager membership
    /// for an inactive Founding Owner to prove !context.IsActorUserActive blocks BEFORE falling through
    /// to StoreManager authorization.
    /// </summary>
    [Fact]
    public async Task InactiveFoundingOwner_WithSyntheticActiveStoreManagerMembership_DefenseInDepth_ReturnsForbidden()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, store1Id, _, _) = await SeedAccountAndTwoStoresAsync(db, "f02-synthfo");
        var (foUserId, foAmId) = await SeedFoundingOwnerAsync(db, accountId, "fo@f02synth.test");

        // Synthetic state bypassing IdentityExclusivityGuard (not a normal business scenario).
        _ = await SeedStoreMembershipAsync(db, accountId, store1Id, foAmId, StoreMembershipRole.StoreManager, MembershipStatus.Active);

        // Mark Founding Owner inactive.
        await db.Users.Where(u => u.Id == foUserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false));

        var (_, staffParentId) = await SeedStoreScopedUserWithParentAsync(db, accountId, store1Id, "staff@f02synth.test", IdentityCategory.StoreStaff);
        var staffSm = await SeedStoreMembershipAsync(db, accountId, store1Id, staffParentId, StoreMembershipRole.StoreStaff, MembershipStatus.Active);

        var initialAuditCount = await db.MembershipAuditLogs.AsNoTracking().CountAsync();

        var svc = new StoreMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(foUserId));
        var suspendRes = await svc.SuspendAsync(staffSm.Id, foUserId, "TrySuspendInactiveFo", CancellationToken.None);

        Assert.False(suspendRes.Succeeded);
        Assert.Equal("Forbidden", suspendRes.ErrorCode);

        await using var verifyDb = CreateDbContext(database.TargetConnectionString);
        Assert.Equal(MembershipStatus.Active, (await verifyDb.StoreMemberships.AsNoTracking().SingleAsync(s => s.Id == staffSm.Id)).Status);
        Assert.Equal(initialAuditCount, await verifyDb.MembershipAuditLogs.AsNoTracking().CountAsync());
    }

    [Fact]
    public async Task CrossStoreStoreManager_And_ActiveFoundingOwner_PreserveExpectedBoundaries()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, store1Id, store2Id, _) = await SeedAccountAndTwoStoresAsync(db, "f02-xstore");
        var (foUserId, _) = await SeedFoundingOwnerAsync(db, accountId, "fo@f02xs.test");
        var (mgr1UserId, mgr1ParentId) = await SeedStoreScopedUserWithParentAsync(db, accountId, store1Id, "mgr1@f02xs.test", IdentityCategory.StoreManager);
        _ = await SeedStoreMembershipAsync(db, accountId, store1Id, mgr1ParentId, StoreMembershipRole.StoreManager);

        var (_, staff2ParentId) = await SeedStoreScopedUserWithParentAsync(db, accountId, store2Id, "staff2@f02xs.test", IdentityCategory.StoreStaff);
        var staff2Sm = await SeedStoreMembershipAsync(db, accountId, store2Id, staff2ParentId, StoreMembershipRole.StoreStaff, MembershipStatus.Active);

        var initialAuditCount = await db.MembershipAuditLogs.AsNoTracking().CountAsync();

        // Cross-store StoreManager rejected.
        var mgrSvc = new StoreMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(mgr1UserId));
        var crossStoreRes = await mgrSvc.SuspendAsync(staff2Sm.Id, mgr1UserId, "CrossStoreTry", CancellationToken.None);
        Assert.False(crossStoreRes.Succeeded);
        Assert.Equal("Forbidden", crossStoreRes.ErrorCode);
        Assert.Equal(initialAuditCount, await db.MembershipAuditLogs.AsNoTracking().CountAsync());

        // Active Founding Owner succeeds unchanged.
        var foSvc = new StoreMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(foUserId));
        var foRes = await foSvc.SuspendAsync(staff2Sm.Id, foUserId, "FoSuspend", CancellationToken.None);
        Assert.True(foRes.Succeeded, $"{foRes.ErrorCode}: {foRes.ErrorMessage}");
        Assert.Equal(MembershipStatus.Suspended, foRes.Value!.Status);
    }

    [Fact]
    public async Task L2_MutationWins_DeactivationWaitsOnExclusive_ThenCompletes()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using (var initDb = CreateDbContext(database.TargetConnectionString))
        {
            await initDb.Database.MigrateAsync();
        }

        Guid accountId, store1Id, targetMgrId, paId;
        await using var factory = CreateFactory(database.TargetConnectionString);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
            (accountId, store1Id, _, _) = await SeedAccountAndTwoStoresAsync(db, "f02-l2mw");
            _ = await SeedFoundingOwnerAsync(db, accountId, "fo@f02l2mw.test");
            var mgrDto = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider, store1Id, new CreateMerchantUserCommand("mgr@f02l2mw.test", "Mgr", Password), CancellationToken.None);
            _ = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider, store1Id, new CreateMerchantUserCommand("mgr2@f02l2mw.test", "Mgr2", Password), CancellationToken.None);
            targetMgrId = mgrDto.UserId;
            paId = (await auth.EnsurePlatformAdminAsync("pa@f02l2mw.test", "PA", Password, CancellationToken.None))!.Value;
        }

        var l2Resource = AppLockResourceFactory.MerchantAccountOwnerSet(accountId);

        // Hold L2 Shared (exact mode acquired by StoreMembershipService mutations).
        await using var barrierConn = new SqlConnection(database.TargetConnectionString);
        await barrierConn.OpenAsync();
        await using var barrierTx = (SqlTransaction)await barrierConn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await AcquireBarrierLockAsync(barrierConn, barrierTx, l2Resource, "Shared");
        await WaitForAppLockStateAsync(database.TargetConnectionString, l2Resource, "S", "GRANT");

        // Start real DeactivateMerchantOwnerAsync on a separate scope; it must WAIT on L2 Exclusive.
        var deactivateTask = Task.Run(async () =>
        {
            await using var deactScope = factory.Services.CreateAsyncScope();
            var paAuth = ActivatorUtilities.CreateInstance<AuthService>(
                deactScope.ServiceProvider,
                TestCurrentActorAccessor.ForPlatformAdmin(paId));
            return await paAuth.DeactivateMerchantOwnerAsync(
                store1Id,
                targetMgrId,
                paId,
                "pa@f02l2mw.test",
                CancellationToken.None,
                reason: "L2MutationWinsTest");
        });

        await WaitForAppLockStateAsync(database.TargetConnectionString, l2Resource, "X", "WAIT");
        Assert.False(deactivateTask.IsCompleted);

        // Release L2 Shared -> deactivation completes afterward.
        await barrierTx.CommitAsync();
        var status = await deactivateTask;
        Assert.Equal(AccountGovernanceStatus.Succeeded, status);

        await using var verifyDb = CreateDbContext(database.TargetConnectionString);
        Assert.False((await verifyDb.Users.AsNoTracking().SingleAsync(u => u.Id == targetMgrId)).IsActive);
    }

    [Fact]
    public async Task L2_DeactivationWins_MutationWaitsOnShared_ThenRejectsInactiveActor()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        Guid accountId, store1Id, mgrUserId;
        StoreMembership staffSm;

        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            await db.Database.MigrateAsync();
            (accountId, store1Id, _, _) = await SeedAccountAndTwoStoresAsync(db, "f02-l2dw");
            var (mUserId, mParentId) = await SeedStoreScopedUserWithParentAsync(db, accountId, store1Id, "mgr@f02l2dw.test", IdentityCategory.StoreManager, isActive: true);
            mgrUserId = mUserId;
            _ = await SeedStoreMembershipAsync(db, accountId, store1Id, mParentId, StoreMembershipRole.StoreManager);
            var (_, staffParentId) = await SeedStoreScopedUserWithParentAsync(db, accountId, store1Id, "staff@f02l2dw.test", IdentityCategory.StoreStaff, isActive: true);
            staffSm = await SeedStoreMembershipAsync(db, accountId, store1Id, staffParentId, StoreMembershipRole.StoreStaff, MembershipStatus.Active);
        }

        var l2Resource = AppLockResourceFactory.MerchantAccountOwnerSet(accountId);

        // Hold L2 Exclusive (exact mode acquired by DeactivateMerchantOwnerAsync).
        await using var barrierConn = new SqlConnection(database.TargetConnectionString);
        await barrierConn.OpenAsync();
        await using var barrierTx = (SqlTransaction)await barrierConn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await AcquireBarrierLockAsync(barrierConn, barrierTx, l2Resource, "Exclusive");
        await WaitForAppLockStateAsync(database.TargetConnectionString, l2Resource, "X", "GRANT");

        // Start real StoreMembershipService.SuspendAsync; it must WAIT on L2 Shared.
        var mutationTask = Task.Run(async () =>
        {
            await using var mutDb = CreateDbContext(database.TargetConnectionString);
            var svc = new StoreMembershipService(mutDb, TimeProvider.System, TestCurrentActorAccessor.ForUser(mgrUserId));
            return await svc.SuspendAsync(staffSm.Id, mgrUserId, "RaceSuspend", CancellationToken.None);
        });

        await WaitForAppLockStateAsync(database.TargetConnectionString, l2Resource, "S", "WAIT");
        Assert.False(mutationTask.IsCompleted);

        // Deactivate actor inside the barrier transaction and COMMIT.
        await using (var cmd = barrierConn.CreateCommand())
        {
            cmd.Transaction = barrierTx;
            cmd.CommandText = "UPDATE [dbo].[AspNetUsers] SET [IsActive] = 0 WHERE [Id] = @id;";
            cmd.Parameters.AddWithValue("@id", mgrUserId);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }
        await barrierTx.CommitAsync();

        var result = await mutationTask;
        Assert.False(result.Succeeded);
        Assert.Equal("Forbidden", result.ErrorCode);

        await using var verifyDb = CreateDbContext(database.TargetConnectionString);
        Assert.Equal(MembershipStatus.Active, (await verifyDb.StoreMemberships.AsNoTracking().SingleAsync(s => s.Id == staffSm.Id)).Status);
        Assert.Equal(0, await verifyDb.MembershipAuditLogs.AsNoTracking().CountAsync(a => a.StoreMembershipId == staffSm.Id));
    }

    [Fact]
    public async Task Http_InactiveActor_CannotMutateStoreMembership_PerAuthContract()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using (var initDb = CreateDbContext(database.TargetConnectionString))
        {
            await initDb.Database.MigrateAsync();
        }

        Guid accountId, store1Id, mgrUserId, staffParentId;
        string store1Slug;
        await using var factory = CreateFactory(database.TargetConnectionString);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            (accountId, store1Id, _, store1Slug) = await SeedAccountAndTwoStoresAsync(db, "f02-http");
            var mgrDto = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider, store1Id, new CreateMerchantUserCommand("mgr@f02http.test", "Mgr", Password), CancellationToken.None);
            mgrUserId = mgrDto.UserId;
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(scope.ServiceProvider, store1Id, "mgr@f02http.test");
            (_, staffParentId) = await SeedStoreScopedUserWithParentAsync(db, accountId, store1Id, "staff@f02http.test", IdentityCategory.StoreStaff);
        }

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        client.DefaultRequestHeaders.Add("X-CSRF", "1");
        client.DefaultRequestHeaders.Add("Origin", "https://localhost");

        var loginResp = await client.PostAsJsonAsync($"/api/stores/{store1Slug}/merchant/auth/login", new LoginCommand("mgr@f02http.test", Password));
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

        // Deactivate actor after cookie issuance.
        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            await db.Users.Where(u => u.Id == mgrUserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false));
        }

        var resp = await client.PostAsJsonAsync(
            $"/api/merchant-accounts/{accountId}/stores/{store1Id}/memberships",
            new { MerchantAccountMembershipId = staffParentId, Role = StoreMembershipRole.StoreStaff, TwoFactorCode = "000000" });

        // Separate HTTP contract: cookie auth may reject early with 401 or service layer returns 403.
        Assert.True(
            resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401 or 403 for inactive actor HTTP mutation, got {(int)resp.StatusCode} ({resp.StatusCode}).");

        await using var verifyDb = CreateDbContext(database.TargetConnectionString);
        Assert.False(await verifyDb.StoreMemberships.AsNoTracking().AnyAsync(s => s.StoreId == store1Id && s.MerchantAccountMembershipId == staffParentId));
    }
}
