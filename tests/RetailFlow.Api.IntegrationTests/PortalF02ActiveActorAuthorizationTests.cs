using System.Collections.Concurrent;
using System.Data;
using System.Diagnostics;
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

    private static async Task<Guid> SeedAdditionalActiveStoreMerchantOwnerAsync(
        IServiceProvider services,
        Guid accountId,
        Guid storeId,
        string email)
    {
        var db = services.GetRequiredService<RetailFlowDbContext>();
        var roleManager = services.GetRequiredService<Microsoft.AspNetCore.Identity.RoleManager<RetailFlowIdentityRole>>();
        if (!await roleManager.RoleExistsAsync(IdentityRoleNames.MerchantOwner))
        {
            await roleManager.CreateAsync(new RetailFlowIdentityRole
            {
                Id = RetailFlowIdentityRole.GetSystemRoleId(AppRole.MerchantOwner),
                Name = IdentityRoleNames.MerchantOwner,
                NormalizedName = IdentityRoleNames.MerchantOwner.ToUpperInvariant()
            });
        }

        var (userId, parentId) = await SeedStoreScopedUserWithParentAsync(
            db,
            accountId,
            storeId,
            email,
            IdentityCategory.StoreStaff,
            isActive: true);
        var roleId = await db.Roles
            .Where(r => r.NormalizedName == IdentityRoleNames.MerchantOwner.ToUpperInvariant())
            .Select(r => r.Id)
            .SingleAsync();
        db.UserRoles.Add(new Microsoft.AspNetCore.Identity.IdentityUserRole<Guid> { UserId = userId, RoleId = roleId });
        await db.SaveChangesAsync();
        _ = await SeedStoreMembershipAsync(db, accountId, storeId, parentId, StoreMembershipRole.StoreStaff, MembershipStatus.Active);
        return userId;
    }

    /// <summary>
    /// New local helper (not present in F01R1CloseoutConcurrencyTests): waits until the exact
    /// SQL Server SPID holds an APPLICATION lock in the requested mode and status = GRANT,
    /// returning the full resource_description (including SQL Server's hash suffix).
    /// </summary>
    private static async Task<string> WaitForExactSessionAppLockGrantAsync(
        string connectionString,
        string expectedFullResource,
        int expectedSpid,
        string expectedMode,
        int timeoutSeconds = 4)
    {
        var prefix = expectedFullResource.Length > 32 ? expectedFullResource[..32] : expectedFullResource;
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);

        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync();

        while (DateTime.UtcNow < deadline)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT TOP (1) l.resource_description
                FROM sys.dm_tran_locks AS l
                WHERE l.resource_database_id = DB_ID()
                  AND l.resource_type = N'APPLICATION'
                  AND l.request_session_id = @spid
                  AND l.request_mode = @mode
                  AND l.request_status = N'GRANT'
                  AND l.resource_description LIKE @prefix;
                """;
            cmd.Parameters.AddWithValue("@spid", expectedSpid);
            cmd.Parameters.AddWithValue("@mode", expectedMode);
            cmd.Parameters.AddWithValue("@prefix", "%" + prefix + "%");

            var result = await cmd.ExecuteScalarAsync();
            if (result is string desc && !string.IsNullOrEmpty(desc))
            {
                return desc;
            }

            await Task.Delay(20);
        }

        throw new TimeoutException(
            $"Timed out waiting for SPID={expectedSpid} GRANT ({expectedMode}) on APPLICATION lock '{expectedFullResource}' (prefix='{prefix}').");
    }

    /// <summary>
    /// New local single-SPID waiter helper: joins waiter's sys.dm_tran_locks row with
    /// sys.dm_os_waiting_tasks and the blocker's GRANT row in sys.dm_tran_locks, requiring
    /// exact resource_description equality (including SQL Server's hash suffix).
    /// </summary>
    private static async Task<string> WaitForExactSessionAppLockWaiterAsync(
        string connectionString,
        string expectedFullResource,
        int expectedWaiterSpid,
        string expectedWaiterMode,
        int expectedBlockingSpid,
        string? expectedResourceDescription = null,
        int timeoutSeconds = 4)
    {
        var prefix = expectedFullResource.Length > 32 ? expectedFullResource[..32] : expectedFullResource;
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
        string lastObserved = "<none>";

        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync();

        while (DateTime.UtcNow < deadline)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT TOP (1)
                    waiter.resource_description
                FROM sys.dm_tran_locks AS waiter
                INNER JOIN sys.dm_os_waiting_tasks AS w
                    ON w.resource_address = waiter.lock_owner_address
                INNER JOIN sys.dm_tran_locks AS blocker
                    ON blocker.resource_database_id = waiter.resource_database_id
                   AND blocker.resource_type = N'APPLICATION'
                   AND blocker.request_session_id = w.blocking_session_id
                   AND blocker.request_status = N'GRANT'
                   AND blocker.resource_description = waiter.resource_description
                WHERE waiter.resource_database_id = DB_ID()
                  AND waiter.resource_type = N'APPLICATION'
                  AND waiter.request_session_id = @waiterSpid
                  AND waiter.request_mode = @waiterMode
                  AND waiter.request_status = N'WAIT'
                  AND w.blocking_session_id = @blockerSpid
                  AND waiter.resource_description LIKE @prefix;
                """;
            cmd.Parameters.AddWithValue("@waiterSpid", expectedWaiterSpid);
            cmd.Parameters.AddWithValue("@waiterMode", expectedWaiterMode);
            cmd.Parameters.AddWithValue("@blockerSpid", expectedBlockingSpid);
            cmd.Parameters.AddWithValue("@prefix", "%" + prefix + "%");

            var result = await cmd.ExecuteScalarAsync();
            if (result is string desc && !string.IsNullOrEmpty(desc))
            {
                if (expectedResourceDescription is null || string.Equals(desc, expectedResourceDescription, StringComparison.Ordinal))
                {
                    return desc;
                }

                lastObserved = $"Matched waiter/blocker hash '{desc}' but expected '{expectedResourceDescription}'.";
            }

            await Task.Delay(20);
        }

        throw new TimeoutException(
            $"Timed out waiting for SPID={expectedWaiterSpid} ({expectedWaiterMode}, WAIT) blocked by SPID={expectedBlockingSpid} on APPLICATION lock '{expectedFullResource}' (prefix='{prefix}', expectedDesc='{expectedResourceDescription ?? "<any>"}'). Last: {lastObserved}");
    }

    private static async Task<ExternalAppLockBarrier> AcquireExternalAppLockAsync(
        string connectionString,
        string resource,
        string mode = "Exclusive")
    {
        var conn = new SqlConnection(connectionString);
        await conn.OpenAsync();
        var tx = (SqlTransaction)await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.CommandText = "sys.sp_getapplock";
        cmd.Parameters.AddWithValue("@Resource", resource);
        cmd.Parameters.AddWithValue("@LockMode", mode);
        cmd.Parameters.AddWithValue("@LockOwner", "Transaction");
        cmd.Parameters.AddWithValue("@DbPrincipal", "public");
        cmd.Parameters.AddWithValue("@LockTimeout", 5000);
        var rc = cmd.Parameters.Add("@ReturnCode", SqlDbType.Int);
        rc.Direction = ParameterDirection.ReturnValue;
        await cmd.ExecuteNonQueryAsync();
        if (rc.Value is not int code || code < 0)
        {
            await tx.DisposeAsync();
            await conn.DisposeAsync();
            throw new InvalidOperationException($"Failed to acquire external app lock '{resource}' ({mode}) with code {rc.Value}.");
        }

        return new ExternalAppLockBarrier(conn, tx);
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
        StoreMembership staffSm;
        int initialAuditCount;
        await using var factory = CreateFactory(database.TargetConnectionString);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
            (accountId, store1Id, _, _) = await SeedAccountAndTwoStoresAsync(db, "f02-l2mw");
            _ = await SeedFoundingOwnerAsync(db, accountId, "fo@f02l2mw.test");
            var mgrDto = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider, store1Id, new CreateMerchantUserCommand("mgr@f02l2mw.test", "Mgr", Password), CancellationToken.None);
            _ = await SeedAdditionalActiveStoreMerchantOwnerAsync(scope.ServiceProvider, accountId, store1Id, "mgr2@f02l2mw.test");
            Assert.Equal(
                1,
                await db.StoreMemberships.CountAsync(x =>
                    x.StoreId == store1Id &&
                    x.Role == StoreMembershipRole.StoreManager &&
                    x.Status == MembershipStatus.Active));
            Assert.Equal(
                2,
                await (
                    from u in db.Users
                    join ur in db.UserRoles on u.Id equals ur.UserId
                    join r in db.Roles on ur.RoleId equals r.Id
                    where u.StoreId == store1Id
                          && u.IsActive
                          && r.NormalizedName == IdentityRoleNames.MerchantOwner.ToUpperInvariant()
                    select u.Id
                ).Distinct().CountAsync());
            var (_, staffParentId) = await SeedStoreScopedUserWithParentAsync(db, accountId, store1Id, "staff@f02l2mw.test", IdentityCategory.StoreStaff, isActive: true);
            staffSm = await SeedStoreMembershipAsync(db, accountId, store1Id, staffParentId, StoreMembershipRole.StoreStaff, MembershipStatus.Active);
            targetMgrId = mgrDto.UserId;
            paId = (await auth.EnsurePlatformAdminAsync("pa@f02l2mw.test", "PA", Password, CancellationToken.None))!.Value;
            initialAuditCount = await db.MembershipAuditLogs.AsNoTracking().CountAsync();
        }

        var l2Resource = AppLockResourceFactory.MerchantAccountOwnerSet(accountId);
        var l5Resource = AppLockResourceFactory.StoreMembership(staffSm.Id);
        var dbName = new SqlConnectionStringBuilder(database.TargetConnectionString).InitialCatalog;

        // Pause the REAL mutation strictly BELOW L2 using an external L5 Exclusive barrier.
        await using var barrier = await AcquireExternalAppLockAsync(database.TargetConnectionString, l5Resource, "Exclusive");
        using var observer = new SqlClientAppLockObserver(dbName);

        var mutConnReady = new TaskCompletionSource<(int Spid, Guid ClientId)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var mutationTask = Task.Run(async () =>
        {
            await using var mutDb = CreateDbContext(database.TargetConnectionString);
            await mutDb.Database.OpenConnectionAsync();
            var sqlConn = (SqlConnection)mutDb.Database.GetDbConnection();
            mutConnReady.SetResult((sqlConn.ServerProcessId, sqlConn.ClientConnectionId));
            var svc = new StoreMembershipService(mutDb, TimeProvider.System, TestCurrentActorAccessor.ForUser(targetMgrId));
            return await svc.SuspendAsync(staffSm.Id, targetMgrId, "L2MutationWinsSuspend", CancellationToken.None);
        });

        var (mutSpid, mutClientId) = await mutConnReady.Task;
        Assert.NotEqual(barrier.ServerProcessId, mutSpid);
        Assert.NotEqual(barrier.ClientConnectionId, mutClientId);

        // Proof 1 & 2: REAL mutation holds L2 Shared (GRANT) and waits on L5 Exclusive blocked by barrier.
        var l2Desc = await WaitForExactSessionAppLockGrantAsync(database.TargetConnectionString, l2Resource, mutSpid, "S");
        _ = await WaitForExactSessionAppLockWaiterAsync(database.TargetConnectionString, l5Resource, mutSpid, "X", barrier.ServerProcessId);

        // Start REAL DeactivateMerchantOwnerAsync on a separate scope; it must WAIT on L2 Exclusive behind mutSpid.
        var deactConnReady = new TaskCompletionSource<(int Spid, Guid ClientId)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var deactivateTask = Task.Run(async () =>
        {
            await using var deactScope = factory.Services.CreateAsyncScope();
            var deactDb = deactScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            await deactDb.Database.OpenConnectionAsync();
            var sqlConn = (SqlConnection)deactDb.Database.GetDbConnection();
            deactConnReady.SetResult((sqlConn.ServerProcessId, sqlConn.ClientConnectionId));
            var paAuth = ActivatorUtilities.CreateInstance<AuthService>(
                deactScope.ServiceProvider,
                TestCurrentActorAccessor.ForPlatformAdmin(paId));
            return await paAuth.DeactivateMerchantOwnerAsync(
                store1Id,
                targetMgrId,
                paId,
                "pa@f02l2mw.test",
                CancellationToken.None,
                reason: "L2MutationWinsDeactivate");
        });

        var (deactSpid, deactClientId) = await deactConnReady.Task;
        Assert.NotEqual(barrier.ServerProcessId, deactSpid);
        Assert.NotEqual(mutSpid, deactSpid);
        Assert.NotEqual(barrier.ClientConnectionId, deactClientId);
        Assert.NotEqual(mutClientId, deactClientId);

        // Proof 3: REAL deactivation waits on L2 Exclusive directly blocked by mutSpid with EXACT hash match.
        _ = await WaitForExactSessionAppLockWaiterAsync(
            database.TargetConnectionString,
            l2Resource,
            deactSpid,
            "X",
            mutSpid,
            expectedResourceDescription: l2Desc);

        Assert.False(mutationTask.IsCompleted);
        Assert.False(deactivateTask.IsCompleted);

        // Release L5 -> mutation commits Suspend first, releases L2 Shared, then deactivation commits.
        await barrier.CommitAsync();
        var mutResult = await mutationTask;
        var deactStatus = await deactivateTask;

        Assert.True(mutResult.Succeeded, $"{mutResult.ErrorCode}: {mutResult.ErrorMessage}");
        Assert.Equal(MembershipStatus.Suspended, mutResult.Value!.Status);
        Assert.Equal(AccountGovernanceStatus.Succeeded, deactStatus);

        var mutL2 = Assert.Single(observer.Events, e =>
            e.ServerProcessId == mutSpid
            && e.ConnectionClientId == mutClientId
            && e.Resource == l2Resource);
        Assert.Equal("Shared", mutL2.Mode);
        Assert.True(mutL2.Completed && mutL2.ReturnCode is >= 0, $"Mutation L2 lock failed: Completed={mutL2.Completed}, ReturnCode={mutL2.ReturnCode}");

        var deactL2 = Assert.Single(observer.Events, e =>
            e.ServerProcessId == deactSpid
            && e.ConnectionClientId == deactClientId
            && e.Resource == l2Resource);
        Assert.Equal("Exclusive", deactL2.Mode);
        Assert.True(deactL2.Completed && deactL2.ReturnCode is >= 0, $"Deactivation L2 lock failed: Completed={deactL2.Completed}, ReturnCode={deactL2.ReturnCode}");

        await using var verifyDb = CreateDbContext(database.TargetConnectionString);
        Assert.Equal(MembershipStatus.Suspended, (await verifyDb.StoreMemberships.AsNoTracking().SingleAsync(s => s.Id == staffSm.Id)).Status);
        Assert.Equal(initialAuditCount + 1, await verifyDb.MembershipAuditLogs.AsNoTracking().CountAsync());
        Assert.False((await verifyDb.Users.AsNoTracking().SingleAsync(u => u.Id == targetMgrId)).IsActive);
    }

    [Fact]
    public async Task L2_DeactivationWins_MutationWaitsOnShared_ThenRejectsInactiveActor()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using (var initDb = CreateDbContext(database.TargetConnectionString))
        {
            await initDb.Database.MigrateAsync();
        }

        Guid accountId, store1Id, targetMgrId, paId;
        StoreMembership staffSm;
        await using var factory = CreateFactory(database.TargetConnectionString);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
            (accountId, store1Id, _, _) = await SeedAccountAndTwoStoresAsync(db, "f02-l2dw");
            _ = await SeedFoundingOwnerAsync(db, accountId, "fo@f02l2dw.test");
            var mgrDto = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider, store1Id, new CreateMerchantUserCommand("mgr@f02l2dw.test", "Mgr", Password), CancellationToken.None);
            _ = await SeedAdditionalActiveStoreMerchantOwnerAsync(scope.ServiceProvider, accountId, store1Id, "mgr2@f02l2dw.test");
            Assert.Equal(
                1,
                await db.StoreMemberships.CountAsync(x =>
                    x.StoreId == store1Id &&
                    x.Role == StoreMembershipRole.StoreManager &&
                    x.Status == MembershipStatus.Active));
            Assert.Equal(
                2,
                await (
                    from u in db.Users
                    join ur in db.UserRoles on u.Id equals ur.UserId
                    join r in db.Roles on ur.RoleId equals r.Id
                    where u.StoreId == store1Id
                          && u.IsActive
                          && r.NormalizedName == IdentityRoleNames.MerchantOwner.ToUpperInvariant()
                    select u.Id
                ).Distinct().CountAsync());
            var (_, staffParentId) = await SeedStoreScopedUserWithParentAsync(db, accountId, store1Id, "staff@f02l2dw.test", IdentityCategory.StoreStaff, isActive: true);
            staffSm = await SeedStoreMembershipAsync(db, accountId, store1Id, staffParentId, StoreMembershipRole.StoreStaff, MembershipStatus.Active);
            targetMgrId = mgrDto.UserId;
            paId = (await auth.EnsurePlatformAdminAsync("pa@f02l2dw.test", "PA", Password, CancellationToken.None))!.Value;
        }

        var l2Resource = AppLockResourceFactory.MerchantAccountOwnerSet(accountId);
        var l6Resource = AppLockResourceFactory.UserSession(targetMgrId);
        var dbName = new SqlConnectionStringBuilder(database.TargetConnectionString).InitialCatalog;

        // Pause the REAL deactivation strictly BELOW L2 using an external L6 Exclusive barrier.
        await using var barrier = await AcquireExternalAppLockAsync(database.TargetConnectionString, l6Resource, "Exclusive");
        using var observer = new SqlClientAppLockObserver(dbName);

        var deactConnReady = new TaskCompletionSource<(int Spid, Guid ClientId)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var deactivateTask = Task.Run(async () =>
        {
            await using var deactScope = factory.Services.CreateAsyncScope();
            var deactDb = deactScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            await deactDb.Database.OpenConnectionAsync();
            var sqlConn = (SqlConnection)deactDb.Database.GetDbConnection();
            deactConnReady.SetResult((sqlConn.ServerProcessId, sqlConn.ClientConnectionId));
            var paAuth = ActivatorUtilities.CreateInstance<AuthService>(
                deactScope.ServiceProvider,
                TestCurrentActorAccessor.ForPlatformAdmin(paId));
            return await paAuth.DeactivateMerchantOwnerAsync(
                store1Id,
                targetMgrId,
                paId,
                "pa@f02l2dw.test",
                CancellationToken.None,
                reason: "L2DeactivationWinsDeactivate");
        });

        var (deactSpid, deactClientId) = await deactConnReady.Task;
        Assert.NotEqual(barrier.ServerProcessId, deactSpid);
        Assert.NotEqual(barrier.ClientConnectionId, deactClientId);

        // Proof 1 & 2: REAL deactivation holds L2 Exclusive (GRANT) and waits on L6 Exclusive blocked by barrier.
        var l2Desc = await WaitForExactSessionAppLockGrantAsync(database.TargetConnectionString, l2Resource, deactSpid, "X");
        _ = await WaitForExactSessionAppLockWaiterAsync(database.TargetConnectionString, l6Resource, deactSpid, "X", barrier.ServerProcessId);

        // Start REAL StoreMembershipService.SuspendAsync; it must WAIT on L2 Shared behind deactSpid.
        var mutConnReady = new TaskCompletionSource<(int Spid, Guid ClientId)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var mutationTask = Task.Run(async () =>
        {
            await using var mutDb = CreateDbContext(database.TargetConnectionString);
            await mutDb.Database.OpenConnectionAsync();
            var sqlConn = (SqlConnection)mutDb.Database.GetDbConnection();
            mutConnReady.SetResult((sqlConn.ServerProcessId, sqlConn.ClientConnectionId));
            var svc = new StoreMembershipService(mutDb, TimeProvider.System, TestCurrentActorAccessor.ForUser(targetMgrId));
            return await svc.SuspendAsync(staffSm.Id, targetMgrId, "RaceSuspend", CancellationToken.None);
        });

        var (mutSpid, mutClientId) = await mutConnReady.Task;
        Assert.NotEqual(barrier.ServerProcessId, mutSpid);
        Assert.NotEqual(deactSpid, mutSpid);
        Assert.NotEqual(barrier.ClientConnectionId, mutClientId);
        Assert.NotEqual(deactClientId, mutClientId);

        // Proof 3: REAL mutation waits on L2 Shared directly blocked by deactSpid with EXACT hash match.
        _ = await WaitForExactSessionAppLockWaiterAsync(
            database.TargetConnectionString,
            l2Resource,
            mutSpid,
            "S",
            deactSpid,
            expectedResourceDescription: l2Desc);

        Assert.False(deactivateTask.IsCompleted);
        Assert.False(mutationTask.IsCompleted);

        // Release L6 -> deactivation commits IsActive=false first, then mutation reads false and rejects.
        await barrier.CommitAsync();
        var deactStatus = await deactivateTask;
        var mutResult = await mutationTask;

        Assert.Equal(AccountGovernanceStatus.Succeeded, deactStatus);
        Assert.False(mutResult.Succeeded);
        Assert.Equal("Forbidden", mutResult.ErrorCode);

        var deactL2 = Assert.Single(observer.Events, e =>
            e.ServerProcessId == deactSpid
            && e.ConnectionClientId == deactClientId
            && e.Resource == l2Resource);
        Assert.Equal("Exclusive", deactL2.Mode);
        Assert.True(deactL2.Completed && deactL2.ReturnCode is >= 0, $"Deactivation L2 lock failed: Completed={deactL2.Completed}, ReturnCode={deactL2.ReturnCode}");

        var mutL2 = Assert.Single(observer.Events, e =>
            e.ServerProcessId == mutSpid
            && e.ConnectionClientId == mutClientId
            && e.Resource == l2Resource);
        Assert.Equal("Shared", mutL2.Mode);
        Assert.True(mutL2.Completed && mutL2.ReturnCode is >= 0, $"Mutation L2 lock failed: Completed={mutL2.Completed}, ReturnCode={mutL2.ReturnCode}");

        await using var verifyDb = CreateDbContext(database.TargetConnectionString);
        Assert.False((await verifyDb.Users.AsNoTracking().SingleAsync(u => u.Id == targetMgrId)).IsActive);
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

    private sealed class CapturedAppLockEvent(
        int serverProcessId,
        Guid connectionClientId,
        string resource,
        string mode)
    {
        public int ServerProcessId { get; } = serverProcessId;
        public Guid ConnectionClientId { get; } = connectionClientId;
        public string Resource { get; } = resource;
        public string Mode { get; } = mode;
        public bool Completed { get; set; }
        public int? ReturnCode { get; set; }
    }

    private sealed class SqlClientAppLockObserver : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
    {
        private readonly string _databaseName;
        private readonly IDisposable _allListenersSubscription;
        private readonly ConcurrentQueue<IDisposable> _listenerSubscriptions = new();
        private readonly ConcurrentQueue<CapturedAppLockEvent> _events = new();
        private readonly ConcurrentDictionary<Guid, CapturedAppLockEvent> _inFlight = new();

        public SqlClientAppLockObserver(string databaseName)
        {
            _databaseName = databaseName;
            _allListenersSubscription = DiagnosticListener.AllListeners.Subscribe(this);
        }

        public IReadOnlyList<CapturedAppLockEvent> Events => _events.ToArray();

        public void OnNext(DiagnosticListener listener)
        {
            if (string.Equals(listener.Name, "SqlClientDiagnosticListener", StringComparison.Ordinal))
            {
                _listenerSubscriptions.Enqueue(listener.Subscribe(this));
            }
        }

        public void OnNext(KeyValuePair<string, object?> pair)
        {
            if (pair.Value is null)
            {
                return;
            }

            if (pair.Key == "Microsoft.Data.SqlClient.WriteCommandBefore")
            {
                var cmd = pair.Value.GetType().GetProperty("Command")?.GetValue(pair.Value) as SqlCommand;
                if (cmd is null || !string.Equals(cmd.Connection?.Database, _databaseName, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                if (!cmd.CommandText.Contains("sp_getapplock", StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                var opId = pair.Value.GetType().GetProperty("OperationId")?.GetValue(pair.Value) is Guid g ? g : Guid.Empty;
                var resource = cmd.Parameters.Contains("@Resource") ? cmd.Parameters["@Resource"]?.Value?.ToString() ?? string.Empty : string.Empty;
                var mode = cmd.Parameters.Contains("@LockMode") ? cmd.Parameters["@LockMode"]?.Value?.ToString() ?? string.Empty : string.Empty;
                if (opId != Guid.Empty && !string.IsNullOrEmpty(resource))
                {
                    var ev = new CapturedAppLockEvent(
                        cmd.Connection!.ServerProcessId,
                        cmd.Connection!.ClientConnectionId,
                        resource,
                        mode);
                    _inFlight[opId] = ev;
                    _events.Enqueue(ev);
                }
            }
            else if (pair.Key == "Microsoft.Data.SqlClient.WriteCommandAfter")
            {
                var opId = pair.Value.GetType().GetProperty("OperationId")?.GetValue(pair.Value) is Guid g ? g : Guid.Empty;
                if (opId != Guid.Empty && _inFlight.TryRemove(opId, out var ev))
                {
                    var cmd = pair.Value.GetType().GetProperty("Command")?.GetValue(pair.Value) as SqlCommand;
                    ev.Completed = true;
                    if (cmd is not null && cmd.Parameters.Contains("@ReturnCode") && cmd.Parameters["@ReturnCode"]?.Value is int rc)
                    {
                        ev.ReturnCode = rc;
                    }
                }
            }
        }

        public void OnError(Exception error) { }
        public void OnCompleted() { }

        public void Dispose()
        {
            _allListenersSubscription.Dispose();
            while (_listenerSubscriptions.TryDequeue(out var sub))
            {
                sub.Dispose();
            }
        }
    }

    private sealed class ExternalAppLockBarrier(
        SqlConnection connection,
        SqlTransaction transaction) : IAsyncDisposable
    {
        private bool _completed;

        public int ServerProcessId => connection.ServerProcessId;
        public Guid ClientConnectionId => connection.ClientConnectionId;

        public async Task CommitAsync()
        {
            await transaction.CommitAsync();
            _completed = true;
        }

        public async ValueTask DisposeAsync()
        {
            if (!_completed)
            {
                try { await transaction.RollbackAsync(); } catch { }
            }

            await transaction.DisposeAsync();
            await connection.DisposeAsync();
        }
    }
}
