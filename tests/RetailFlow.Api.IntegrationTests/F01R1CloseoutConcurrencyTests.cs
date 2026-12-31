using System.Collections.Concurrent;
using System.Data;
using System.Diagnostics;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using RetailFlow.Application.Identity;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// F-01-R1 final corrective pass regression and deterministic SQL Server concurrency suite:
/// - Finding A: Unconditional pre-actor validation in AssignForSystemProvisioningWithinLockedTransactionAsync
///   (tx, scope, store/parent existence &amp; ownership, Exclusive L4, L3 or Exclusive L2b) with fresh-DbContext proof.
/// - Finding B: Genuine opposing Shared/Exclusive L3 &lt;-&gt; L3 contention via MerchantMembershipService.SuspendAsync
///   (both operations hold L2 Shared and collide on the same GUID-ordered L3 resources).
/// - Finding C: Exact-resource H-03 L5 contention via sys.dm_tran_locks plus actual StoreMembershipService.RevokeAsync proof.
/// - Finding D (H-02): Actual AuthService.AcceptMerchantInvitationAsync sp_getapplock sequence &amp; return codes (&gt;= 0)
///   with exact background-resource exclusions only.
/// - SystemProvisioningActor invariants, valid human vs. fallback attribution, and no premature flush.
/// </summary>
public sealed class F01R1CloseoutConcurrencyTests
{
    private const string StrongPassword = "Str0ngPassphrase!2026";

    private static readonly HashSet<string> ExactBackgroundClaimResources = new(StringComparer.Ordinal)
    {
        "RetailFlow:EmailOutbox:Claim",
        "RetailFlow:EmailOutbox:Retention",
        "RetailFlow:MerchantNotificationOutbox:Claim",
        "RetailFlow:MerchantNotificationOutbox:Retention"
    };

    private static RetailFlowDbContext CreateDbContext(string connectionString) =>
        new(new DbContextOptionsBuilder<RetailFlowDbContext>()
            .UseSqlServer(connectionString)
            .Options);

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
        IdentityCategory identityCategory)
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
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        return userId;
    }

    private static async Task<ExternalAppLockBarrier> AcquireExternalAppLockAsync(
        string connectionString,
        string resource,
        string mode = "Exclusive")
    {
        var conn = new Microsoft.Data.SqlClient.SqlConnection(connectionString);
        await conn.OpenAsync();
        var tx = (Microsoft.Data.SqlClient.SqlTransaction)await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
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
            throw new InvalidOperationException($"Failed to acquire external app lock '{resource}' (ReturnCode={rc.Value}).");
        }

        return new ExternalAppLockBarrier(conn, tx);
    }

    /// <summary>
    /// Queries sys.dm_tran_locks joined with sys.dm_os_waiting_tasks for APPLICATION lock waiters
    /// matching the EXACT expected SQL Server session IDs, request modes, and blocking barrier SPID.
    /// Uses the documented 32-char resource_description prefix ONLY as secondary server-side
    /// confirmation (never as sole identity of a full application lock resource name).
    /// </summary>
    private static async Task<IReadOnlyList<DmTranLockWaitInfo>> WaitForExactSessionAppLockWaitersAsync(
        string connectionString,
        string expectedFullResource,
        IReadOnlyDictionary<int, string> expectedModeBySpid,
        int expectedBlockingSpid,
        int timeoutSeconds = 5)
    {
        var prefix = expectedFullResource.Length > 32 ? expectedFullResource[..32] : expectedFullResource;
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
        await using var conn = new Microsoft.Data.SqlClient.SqlConnection(connectionString);
        await conn.OpenAsync();
        List<DmTranLockWaitInfo> lastObserved = new();

        while (DateTime.UtcNow < deadline)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT
                    l.request_session_id,
                    l.request_mode,
                    l.request_status,
                    l.resource_description,
                    w.blocking_session_id
                FROM sys.dm_tran_locks AS l
                LEFT JOIN sys.dm_os_waiting_tasks AS w
                    ON w.resource_address = l.lock_owner_address
                WHERE l.resource_database_id = DB_ID()
                  AND l.resource_type = N'APPLICATION'
                  AND l.request_status = N'WAIT';
                """;

            var waiters = new List<DmTranLockWaitInfo>();
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                waiters.Add(new DmTranLockWaitInfo(
                    reader.GetInt32(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.IsDBNull(4) ? null : reader.GetInt16(4)));
            }

            lastObserved = waiters;

            // In SQL Server's FIFO lock wait queue, when barrier holds X, the first waiter (S) reports
            // blocking_session_id = barrierSpid and a second queued waiter (X) may report blocking_session_id
            // = firstWaiterSpid (forming a chain barrier <- first <- second). Verify every expected SPID is
            // waiting with its exact mode and prefix, all blockers lie in {barrier} U expectedSpids, and
            // at least one expected SPID is directly blocked by the barrier itself.
            var allowedBlockers = new HashSet<int>(expectedModeBySpid.Keys) { expectedBlockingSpid };
            var matched = expectedModeBySpid.All(kvp =>
                waiters.Any(w =>
                    w.RequestSessionId == kvp.Key
                    && string.Equals(w.RequestMode, kvp.Value, StringComparison.Ordinal)
                    && w.BlockingSessionId.HasValue
                    && allowedBlockers.Contains(w.BlockingSessionId.Value)
                    && w.BlockingSessionId.Value != kvp.Key
                    && w.ResourceDescription.Contains(prefix, StringComparison.Ordinal)))
                && waiters.Any(w =>
                    expectedModeBySpid.ContainsKey(w.RequestSessionId)
                    && w.BlockingSessionId == expectedBlockingSpid);

            if (matched)
            {
                return waiters.Where(w => expectedModeBySpid.ContainsKey(w.RequestSessionId)).ToList();
            }

            await Task.Yield();
        }

        var expectedDesc = string.Join(", ", expectedModeBySpid.Select(k => $"SPID={k.Key}:{k.Value}"));
        var observedDesc = lastObserved.Count == 0
            ? "<none>"
            : string.Join("; ", lastObserved.Select(w => $"SPID={w.RequestSessionId} Mode={w.RequestMode} Status={w.RequestStatus} Blocker={w.BlockingSessionId} Desc='{w.ResourceDescription}'"));
        throw new TimeoutException(
            $"Timed out waiting for SQL Server APPLICATION lock waiter(s) [{expectedDesc}] blocked by SPID={expectedBlockingSpid} for full resource '{expectedFullResource}' (32-char prefix '{prefix}'). Last observed DMV rows: {observedDesc}");
    }

    private static int GetCanonicalLockRank(string resource)
    {
        if (resource.StartsWith("RetailFlow:IdentityEmail:", StringComparison.Ordinal)) return 0; // L0
        if (resource.StartsWith("RetailFlow:MerchantAccountLifecycle:", StringComparison.Ordinal)) return 1;
        if (resource.StartsWith("RetailFlow:MerchantAccountOwnerSet:", StringComparison.Ordinal)) return 2;
        if (resource.StartsWith("RetailFlow:MerchantAccountUser:", StringComparison.Ordinal)) return 3; // L2b
        if (resource.StartsWith("RetailFlow:MerchantAccountMembership:", StringComparison.Ordinal)) return 4; // L3
        if (resource.StartsWith("RetailFlow:StoreLifecycle:", StringComparison.Ordinal)) return 5; // L4
        if (resource.StartsWith("RetailFlow:StoreMembership:", StringComparison.Ordinal)) return 6; // L5
        if (resource.StartsWith("RetailFlow:UserSession:", StringComparison.Ordinal)) return 7; // L6
        return -1;
    }

    private static async Task AssertNoSideEffectsAsync(string connectionString, int expectedAuditCount)
    {
        await using var verify = CreateDbContext(connectionString);
        Assert.False(await verify.Users.AsNoTracking().AnyAsync(u => u.Id == SystemProvisioningActor.UserId));
        Assert.Equal(0, await verify.StoreMemberships.AsNoTracking().CountAsync());
        Assert.Equal(expectedAuditCount, await verify.MembershipAuditLogs.AsNoTracking().CountAsync());
    }

    [Fact]
    public async Task LockedSystemProvisioning_FailsClosed_WithoutPersistingSystemActor_Or_SideEffects()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (account1Id, store1Id, store2Id) = await SeedAccountAsync(db, "f01r1-sidefx-a");
        var (account2Id, account2StoreId, _) = await SeedAccountAsync(db, "f01r1-sidefx-b");
        var owner1UserId = await SeedUserAsync(db, store1Id, "owner1@sidefx.test", IdentityCategory.StoreManager);
        var owner2UserId = await SeedUserAsync(db, account2StoreId, "owner2@sidefx.test", IdentityCategory.StoreManager);

        IMerchantMembershipSystemProvisioning acctProv = new MerchantMembershipService(db, TimeProvider.System);
        IStoreMembershipSystemProvisioning storeProv = new StoreMembershipService(db, TimeProvider.System);

        var parent1Am = (await acctProv.CreateForSystemProvisioningAsync(
            account1Id, owner1UserId, MerchantAccountMembershipRole.Owner, owner1UserId, "Seed", CancellationToken.None)).Value!;
        var parent2Am = (await acctProv.CreateForSystemProvisioningAsync(
            account2Id, owner2UserId, MerchantAccountMembershipRole.Owner, owner2UserId, "Seed", CancellationToken.None)).Value!;
        var missingCandidateActorId = Guid.NewGuid();
        var auditCountBefore = await db.MembershipAuditLogs.AsNoTracking().CountAsync();

        // 1. Missing active transaction
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            storeProv.AssignForSystemProvisioningWithinLockedTransactionAsync(
                new LockedStoreMembershipScope(parent1Am.Id, store1Id, null, Guid.NewGuid()),
                account1Id, store1Id, parent1Am.Id, StoreMembershipRole.StoreManager, missingCandidateActorId, "NoTx", CancellationToken.None));
        await AssertNoSideEffectsAsync(database.TargetConnectionString, auditCountBefore);

        // 2. Wrong transaction ID
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                storeProv.AssignForSystemProvisioningWithinLockedTransactionAsync(
                    new LockedStoreMembershipScope(parent1Am.Id, store1Id, null, Guid.NewGuid()),
                    account1Id, store1Id, parent1Am.Id, StoreMembershipRole.StoreManager, missingCandidateActorId, "WrongTx", CancellationToken.None));
            await tx.RollbackAsync();
        }
        await AssertNoSideEffectsAsync(database.TargetConnectionString, auditCountBefore);

        // 3. Wrong StoreId in scope
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                storeProv.AssignForSystemProvisioningWithinLockedTransactionAsync(
                    new LockedStoreMembershipScope(parent1Am.Id, store2Id, null, tx.TransactionId),
                    account1Id, store1Id, parent1Am.Id, StoreMembershipRole.StoreManager, missingCandidateActorId, "WrongStoreScope", CancellationToken.None));
            await tx.RollbackAsync();
        }
        await AssertNoSideEffectsAsync(database.TargetConnectionString, auditCountBefore);

        // 4. Null MerchantAccountMembershipId in scope
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                storeProv.AssignForSystemProvisioningWithinLockedTransactionAsync(
                    new LockedStoreMembershipScope(null, store1Id, null, tx.TransactionId),
                    account1Id, store1Id, parent1Am.Id, StoreMembershipRole.StoreManager, missingCandidateActorId, "NullParentScope", CancellationToken.None));
            await tx.RollbackAsync();
        }
        await AssertNoSideEffectsAsync(database.TargetConnectionString, auditCountBefore);

        // 5. Wrong MerchantAccountMembershipId in scope
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                storeProv.AssignForSystemProvisioningWithinLockedTransactionAsync(
                    new LockedStoreMembershipScope(Guid.NewGuid(), store1Id, null, tx.TransactionId),
                    account1Id, store1Id, parent1Am.Id, StoreMembershipRole.StoreManager, missingCandidateActorId, "WrongParentScope", CancellationToken.None));
            await tx.RollbackAsync();
        }
        await AssertNoSideEffectsAsync(database.TargetConnectionString, auditCountBefore);

        // 6. Active tx without L4
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                storeProv.AssignForSystemProvisioningWithinLockedTransactionAsync(
                    new LockedStoreMembershipScope(parent1Am.Id, store1Id, null, tx.TransactionId),
                    account1Id, store1Id, parent1Am.Id, StoreMembershipRole.StoreManager, missingCandidateActorId, "NoL4", CancellationToken.None));
            await tx.RollbackAsync();
        }
        await AssertNoSideEffectsAsync(database.TargetConnectionString, auditCountBefore);

        // 7. L4 Shared (non-exclusive) rejected for system provisioning
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            await AppLockResourceFactory.AcquireAsync(
                db, tx, AppLockResourceFactory.MerchantAccountUser(account1Id, owner1UserId), AppLockMode.Exclusive, CancellationToken.None);
            await AppLockResourceFactory.AcquireAsync(
                db, tx, AppLockResourceFactory.StoreLifecycle(store1Id), AppLockMode.Shared, CancellationToken.None);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                storeProv.AssignForSystemProvisioningWithinLockedTransactionAsync(
                    new LockedStoreMembershipScope(parent1Am.Id, store1Id, null, tx.TransactionId),
                    account1Id, store1Id, parent1Am.Id, StoreMembershipRole.StoreManager, missingCandidateActorId, "SharedL4", CancellationToken.None));
            await tx.RollbackAsync();
        }
        await AssertNoSideEffectsAsync(database.TargetConnectionString, auditCountBefore);

        // 8. L4 Exclusive ONLY (missing both L3 and L2b Excl)
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            await AppLockResourceFactory.AcquireAsync(
                db, tx, AppLockResourceFactory.StoreLifecycle(store1Id), AppLockMode.Exclusive, CancellationToken.None);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                storeProv.AssignForSystemProvisioningWithinLockedTransactionAsync(
                    new LockedStoreMembershipScope(parent1Am.Id, store1Id, null, tx.TransactionId),
                    account1Id, store1Id, parent1Am.Id, StoreMembershipRole.StoreManager, missingCandidateActorId, "NoL3OrL2b", CancellationToken.None));
            await tx.RollbackAsync();
        }
        await AssertNoSideEffectsAsync(database.TargetConnectionString, auditCountBefore);

        // 9. L2b Shared (non-exclusive) + L4 Excl (no L3)
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            await AppLockResourceFactory.AcquireAsync(
                db, tx, AppLockResourceFactory.MerchantAccountUser(account1Id, owner1UserId), AppLockMode.Shared, CancellationToken.None);
            await AppLockResourceFactory.AcquireAsync(
                db, tx, AppLockResourceFactory.StoreLifecycle(store1Id), AppLockMode.Exclusive, CancellationToken.None);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                storeProv.AssignForSystemProvisioningWithinLockedTransactionAsync(
                    new LockedStoreMembershipScope(parent1Am.Id, store1Id, null, tx.TransactionId),
                    account1Id, store1Id, parent1Am.Id, StoreMembershipRole.StoreManager, missingCandidateActorId, "SharedL2b", CancellationToken.None));
            await tx.RollbackAsync();
        }
        await AssertNoSideEffectsAsync(database.TargetConnectionString, auditCountBefore);

        // 10. Nonexistent parent MerchantAccountMembershipId WITH L4 Excl only (no L3) -> MUST throw (never skip lock check!)
        var missingParentId = Guid.NewGuid();
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            await AppLockResourceFactory.AcquireAsync(
                db, tx, AppLockResourceFactory.StoreLifecycle(store1Id), AppLockMode.Exclusive, CancellationToken.None);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                storeProv.AssignForSystemProvisioningWithinLockedTransactionAsync(
                    new LockedStoreMembershipScope(missingParentId, store1Id, null, tx.TransactionId),
                    account1Id, store1Id, missingParentId, StoreMembershipRole.StoreManager, missingCandidateActorId, "MissingParentNoL3", CancellationToken.None));
            await tx.RollbackAsync();
        }
        await AssertNoSideEffectsAsync(database.TargetConnectionString, auditCountBefore);

        // 11. Nonexistent parent MerchantAccountMembershipId WITH L3 + L4 Excl -> returns ParentMembershipNotFound with ZERO SystemProvisioningActor!
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            await AppLockResourceFactory.AcquireAsync(
                db, tx, AppLockResourceFactory.MerchantAccountMembership(missingParentId), AppLockMode.Shared, CancellationToken.None);
            await AppLockResourceFactory.AcquireAsync(
                db, tx, AppLockResourceFactory.StoreLifecycle(store1Id), AppLockMode.Exclusive, CancellationToken.None);

            var missingParentResult = await storeProv.AssignForSystemProvisioningWithinLockedTransactionAsync(
                new LockedStoreMembershipScope(missingParentId, store1Id, null, tx.TransactionId),
                account1Id, store1Id, missingParentId, StoreMembershipRole.StoreManager, missingCandidateActorId, "MissingParentWithL3", CancellationToken.None);
            Assert.False(missingParentResult.Succeeded);
            Assert.Equal("ParentMembershipNotFound", missingParentResult.ErrorCode);
            await tx.RollbackAsync();
        }
        await AssertNoSideEffectsAsync(database.TargetConnectionString, auditCountBefore);

        // 12. Parent membership belonging to ANOTHER MerchantAccount -> ParentMembershipNotFound with ZERO SystemProvisioningActor!
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            await AppLockResourceFactory.AcquireAsync(
                db, tx, AppLockResourceFactory.MerchantAccountMembership(parent2Am.Id), AppLockMode.Shared, CancellationToken.None);
            await AppLockResourceFactory.AcquireAsync(
                db, tx, AppLockResourceFactory.StoreLifecycle(store1Id), AppLockMode.Exclusive, CancellationToken.None);

            var crossAcctParent = await storeProv.AssignForSystemProvisioningWithinLockedTransactionAsync(
                new LockedStoreMembershipScope(parent2Am.Id, store1Id, null, tx.TransactionId),
                account1Id, store1Id, parent2Am.Id, StoreMembershipRole.StoreManager, missingCandidateActorId, "CrossAcctParent", CancellationToken.None);
            Assert.False(crossAcctParent.Succeeded);
            Assert.Equal("ParentMembershipNotFound", crossAcctParent.ErrorCode);
            await tx.RollbackAsync();
        }
        await AssertNoSideEffectsAsync(database.TargetConnectionString, auditCountBefore);

        // 13. Nonexistent StoreId -> StoreNotFound with ZERO SystemProvisioningActor!
        var missingStoreId = Guid.NewGuid();
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            await AppLockResourceFactory.AcquireAsync(
                db, tx, AppLockResourceFactory.MerchantAccountUser(account1Id, owner1UserId), AppLockMode.Exclusive, CancellationToken.None);
            await AppLockResourceFactory.AcquireAsync(
                db, tx, AppLockResourceFactory.StoreLifecycle(missingStoreId), AppLockMode.Exclusive, CancellationToken.None);

            var missingStoreResult = await storeProv.AssignForSystemProvisioningWithinLockedTransactionAsync(
                new LockedStoreMembershipScope(parent1Am.Id, missingStoreId, null, tx.TransactionId),
                account1Id, missingStoreId, parent1Am.Id, StoreMembershipRole.StoreManager, missingCandidateActorId, "MissingStore", CancellationToken.None);
            Assert.False(missingStoreResult.Succeeded);
            Assert.Equal("StoreNotFound", missingStoreResult.ErrorCode);
            await tx.RollbackAsync();
        }
        await AssertNoSideEffectsAsync(database.TargetConnectionString, auditCountBefore);

        // 14. Store belonging to ANOTHER MerchantAccount -> StoreNotFound with ZERO SystemProvisioningActor!
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            await AppLockResourceFactory.AcquireAsync(
                db, tx, AppLockResourceFactory.MerchantAccountUser(account1Id, owner1UserId), AppLockMode.Exclusive, CancellationToken.None);
            await AppLockResourceFactory.AcquireAsync(
                db, tx, AppLockResourceFactory.StoreLifecycle(account2StoreId), AppLockMode.Exclusive, CancellationToken.None);

            var crossAcctStoreResult = await storeProv.AssignForSystemProvisioningWithinLockedTransactionAsync(
                new LockedStoreMembershipScope(parent1Am.Id, account2StoreId, null, tx.TransactionId),
                account1Id, account2StoreId, parent1Am.Id, StoreMembershipRole.StoreManager, missingCandidateActorId, "CrossAcctStore", CancellationToken.None);
            Assert.False(crossAcctStoreResult.Succeeded);
            Assert.Equal("StoreNotFound", crossAcctStoreResult.ErrorCode);
            await tx.RollbackAsync();
        }
        await AssertNoSideEffectsAsync(database.TargetConnectionString, auditCountBefore);

        // 15. Valid locked provisioning (L2b Excl -> L4 Excl) with missing candidate actor -> fallback attribution succeeds.
        Guid createdSm1Id;
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            await AppLockResourceFactory.AcquireAsync(
                db, tx, AppLockResourceFactory.MerchantAccountUser(account1Id, owner1UserId), AppLockMode.Exclusive, CancellationToken.None);
            await AppLockResourceFactory.AcquireAsync(
                db, tx, AppLockResourceFactory.StoreLifecycle(store1Id), AppLockMode.Exclusive, CancellationToken.None);

            var ok = await storeProv.AssignForSystemProvisioningWithinLockedTransactionAsync(
                new LockedStoreMembershipScope(parent1Am.Id, store1Id, null, tx.TransactionId),
                account1Id, store1Id, parent1Am.Id, StoreMembershipRole.StoreManager, missingCandidateActorId, reason: null, CancellationToken.None);
            Assert.True(ok.Succeeded, ok.ErrorMessage);
            createdSm1Id = ok.Value!.Id;
            await tx.CommitAsync();
        }

        // 16. Valid locked provisioning with existing human actor on a Store 2-scoped identity -> preserves human actor attribution.
        var owner1Store2UserId = await SeedUserAsync(db, store2Id, "owner1-s2@sidefx.test", IdentityCategory.StoreManager);
        Guid createdSm2Id;
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            var owner1Store2Email = await db.Users.AsNoTracking().Where(u => u.Id == owner1Store2UserId).Select(u => u.NormalizedEmail).SingleAsync();
            await AppLockResourceFactory.AcquireAsync(
                db, tx, AppLockResourceFactory.IdentityEmail(owner1Store2Email!), AppLockMode.Exclusive, CancellationToken.None);
            await AppLockResourceFactory.AcquireAsync(
                db, tx, AppLockResourceFactory.MerchantAccountOwnerSet(account1Id), AppLockMode.Exclusive, CancellationToken.None);
            await AppLockResourceFactory.AcquireAsync(
                db, tx, AppLockResourceFactory.MerchantAccountUser(account1Id, owner1Store2UserId), AppLockMode.Exclusive, CancellationToken.None);
            await AppLockResourceFactory.AcquireAsync(
                db, tx, AppLockResourceFactory.StoreLifecycle(store2Id), AppLockMode.Exclusive, CancellationToken.None);

            var parent1Store2Am = await acctProv.CreateForSystemProvisioningWithinLockedTransactionAsync(
                tx.TransactionId, account1Id, owner1Store2UserId, MerchantAccountMembershipRole.Member, owner1UserId, "SeedS2", CancellationToken.None);
            Assert.True(parent1Store2Am.Succeeded, parent1Store2Am.ErrorMessage);

            var okHuman = await storeProv.AssignForSystemProvisioningWithinLockedTransactionAsync(
                new LockedStoreMembershipScope(parent1Store2Am.Value!.Id, store2Id, null, tx.TransactionId),
                account1Id, store2Id, parent1Store2Am.Value!.Id, StoreMembershipRole.StoreManager, owner1UserId, reason: "HumanActor", CancellationToken.None);
            Assert.True(okHuman.Succeeded, okHuman.ErrorMessage);
            createdSm2Id = okHuman.Value!.Id;
            await tx.CommitAsync();
        }

        await using (var verify = CreateDbContext(database.TargetConnectionString))
        {
            var audit1 = await verify.MembershipAuditLogs.AsNoTracking().SingleAsync(a => a.StoreMembershipId == createdSm1Id);
            Assert.Equal(SystemProvisioningActor.UserId, audit1.ActorUserId);
            Assert.Equal(SystemProvisioningActor.FallbackReason, audit1.Reason);

            var audit2 = await verify.MembershipAuditLogs.AsNoTracking().SingleAsync(a => a.StoreMembershipId == createdSm2Id);
            Assert.Equal(owner1UserId, audit2.ActorUserId);
            Assert.Equal("HumanActor", audit2.Reason);
        }
    }

    [Fact]
    public async Task AuthService_AcceptMerchantInvitationAsync_AcquiresAppLocks_InStrictCanonicalOrder_H02()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var seedDb = CreateDbContext(database.TargetConnectionString);
        await seedDb.Database.MigrateAsync();

        var (accountId, store1Id, _) = await SeedAccountAsync(seedDb, "f01r1-h02");
        var foUserId = await SeedUserAsync(seedDb, store1Id, "fo@h02auth.test", IdentityCategory.StoreManager);

        IMerchantMembershipSystemProvisioning acctProv = new MerchantMembershipService(seedDb, TimeProvider.System);
        var foAm = (await acctProv.CreateForSystemProvisioningAsync(
            accountId, foUserId, MerchantAccountMembershipRole.Owner, foUserId, "Seed", CancellationToken.None)).Value!;
        var account = await seedDb.MerchantAccounts.SingleAsync(a => a.Id == accountId);
        account.DesignateInitialFoundingOwner(foAm);
        await seedDb.SaveChangesAsync();

        var rawToken = "inv-token-h02-canonical-order-test-123456";
        var tokenHash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(rawToken));
        var now = DateTimeOffset.UtcNow;
        var invitation = MerchantInvitation.CreateStoreScoped(
            Guid.NewGuid(),
            accountId,
            store1Id,
            MerchantAccountMembershipRole.Member,
            StoreMembershipRole.StoreManager,
            "newowner@h02auth.test",
            foUserId,
            tokenHash,
            protectedDeliveryToken: null,
            now,
            now.AddDays(2));
        seedDb.MerchantInvitations.Add(invitation);
        await seedDb.SaveChangesAsync();

        var dbName = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(database.TargetConnectionString).InitialCatalog;
        using var recorder = new SqlClientAppLockObserver(dbName);
        await using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseSetting("environment", "Development");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var settings = new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:RetailFlow"] = database.TargetConnectionString,
                        ["RETAILFLOW_CONNECTION"] = database.TargetConnectionString,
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

        await using var scope = factory.Services.CreateAsyncScope();
        var authService = scope.ServiceProvider.GetRequiredService<IAuthService>();

        var dto = await authService.AcceptMerchantInvitationAsync(
            store1Id,
            new AcceptMerchantInvitationCommand(rawToken, "New Owner H02", StrongPassword),
            CancellationToken.None);

        Assert.Equal("newowner@h02auth.test", dto.Email);

        // Exclude only the two exact unrelated background hosted-service claim resources.
        var authLocks = recorder.Events
            .Where(x => !ExactBackgroundClaimResources.Contains(x.Resource))
            .ToList();
        Assert.NotEmpty(authLocks);

        var prevRank = -1;
        foreach (var ev in authLocks)
        {
            var rank = GetCanonicalLockRank(ev.Resource);
            Assert.True(rank >= 0, $"Unexpected app lock resource: {ev.Resource}");
            Assert.True(
                ev.Completed && ev.ReturnCode is >= 0,
                $"App lock '{ev.Resource}' [{ev.Mode}] did not complete with return code >= 0 (Completed={ev.Completed}, ReturnCode={ev.ReturnCode}).");
            Assert.True(
                rank >= prevRank,
                $"Lock order inversion detected! Acquired '{ev.Resource}' (rank {rank}, mode {ev.Mode}) after rank {prevRank}. Sequence: {string.Join(" -> ", authLocks.Select(x => $"{x.Resource}[{x.Mode}:rc={x.ReturnCode}]"))}");
            prevRank = rank;
        }

        Assert.Equal(
            new[] { 0, 2, 3, 5 }, // L0 -> L2 -> L2b -> L4
            authLocks.Select(x => GetCanonicalLockRank(x.Resource)).Distinct().ToArray());
        Assert.All(authLocks, x => Assert.Equal("Exclusive", x.Mode));
        Assert.DoesNotContain(authLocks, x => x.Resource.StartsWith("RetailFlow:MerchantAccountMembership:", StringComparison.Ordinal));
    }

    /// <summary>
    /// Finding B: Exercises the real MerchantMembershipService.SuspendAsync Shared/Exclusive
    /// AcquireOrderedL3Async path on two opposing non-Owner (Admin) pairs so BOTH transactions
    /// hold compatible L2 Shared locks and collide on the same GUID-ordered L3 resources.
    /// Fails immediately if GUID ordering is removed or reversed (classic AB/BA L3 deadlock).
    /// </summary>
    [Fact]
    public async Task MerchantMembershipService_ConcurrentOppositeL3SharedExclusive_UsesGuidOrdering_WithoutDeadlock()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var setupDb = CreateDbContext(database.TargetConnectionString);
        await setupDb.Database.MigrateAsync();

        var (accountId, store1Id, _) = await SeedAccountAsync(setupDb, "f01r1-l3-mm");
        var foUserId = await SeedUserAsync(setupDb, store1Id, "fo@l3mm.test", IdentityCategory.StoreManager);
        var adminAUserId = await SeedUserAsync(setupDb, store1Id, "adminA@l3mm.test", IdentityCategory.StoreManager);
        var adminBUserId = await SeedUserAsync(setupDb, store1Id, "adminB@l3mm.test", IdentityCategory.StoreManager);

        IMerchantMembershipSystemProvisioning acctProv = new MerchantMembershipService(setupDb, TimeProvider.System);
        var foAm = (await acctProv.CreateForSystemProvisioningAsync(accountId, foUserId, MerchantAccountMembershipRole.Owner, foUserId, "Seed", CancellationToken.None)).Value!;
        var adminAAm = (await acctProv.CreateForSystemProvisioningAsync(accountId, adminAUserId, MerchantAccountMembershipRole.Admin, foUserId, "Seed", CancellationToken.None)).Value!;
        var adminBAm = (await acctProv.CreateForSystemProvisioningAsync(accountId, adminBUserId, MerchantAccountMembershipRole.Admin, foUserId, "Seed", CancellationToken.None)).Value!;

        var account = await setupDb.MerchantAccounts.SingleAsync(a => a.Id == accountId);
        account.DesignateInitialFoundingOwner(foAm);
        await setupDb.SaveChangesAsync();

        var minId = adminAAm.Id.CompareTo(adminBAm.Id) < 0 ? adminAAm.Id : adminBAm.Id;
        var maxId = minId == adminAAm.Id ? adminBAm.Id : adminAAm.Id;
        var minResource = AppLockResourceFactory.MerchantAccountMembership(minId);
        var maxResource = AppLockResourceFactory.MerchantAccountMembership(maxId);
        var auditBefore = await setupDb.MembershipAuditLogs.AsNoTracking().CountAsync();

        var dbName = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(database.TargetConnectionString).InitialCatalog;

        // 1. Acquire Exclusive barrier FIRST and record its exact SPID / ClientConnectionId
        //    BEFORE starting the observer so barrier events can never contaminate operation assertions.
        await using var barrier = await AcquireExternalAppLockAsync(database.TargetConnectionString, minResource, "Exclusive");
        using var observer = new SqlClientAppLockObserver(dbName);

        var spidAReady = new TaskCompletionSource<(int Spid, Guid ClientId)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var spidBReady = new TaskCompletionSource<(int Spid, Guid ClientId)>(TaskCreationOptions.RunContinuationsAsynchronously);

        var tA = Task.Run(async () =>
        {
            await using var dbA = CreateDbContext(database.TargetConnectionString);
            await dbA.Database.OpenConnectionAsync();
            var sqlConnA = (Microsoft.Data.SqlClient.SqlConnection)dbA.Database.GetDbConnection();
            spidAReady.SetResult((sqlConnA.ServerProcessId, sqlConnA.ClientConnectionId));
            var svcA = new MerchantMembershipService(dbA, TimeProvider.System, TestCurrentActorAccessor.ForUser(adminAUserId));
            return await svcA.SuspendAsync(adminBAm.Id, adminAUserId, "AdminASuspendB", CancellationToken.None);
        });

        var tB = Task.Run(async () =>
        {
            await using var dbB = CreateDbContext(database.TargetConnectionString);
            await dbB.Database.OpenConnectionAsync();
            var sqlConnB = (Microsoft.Data.SqlClient.SqlConnection)dbB.Database.GetDbConnection();
            spidBReady.SetResult((sqlConnB.ServerProcessId, sqlConnB.ClientConnectionId));
            var svcB = new MerchantMembershipService(dbB, TimeProvider.System, TestCurrentActorAccessor.ForUser(adminBUserId));
            return await svcB.SuspendAsync(adminAAm.Id, adminBUserId, "AdminBSuspendA", CancellationToken.None);
        });

        var (spidA, clientA) = await spidAReady.Task;
        var (spidB, clientB) = await spidBReady.Task;
        Assert.NotEqual(barrier.ServerProcessId, spidA);
        Assert.NotEqual(barrier.ServerProcessId, spidB);
        Assert.NotEqual(spidA, spidB);
        Assert.NotEqual(barrier.ClientConnectionId, clientA);
        Assert.NotEqual(barrier.ClientConnectionId, clientB);
        Assert.NotEqual(clientA, clientB);

        // 2. Deterministically verify BOTH exact SPIDs are blocked by barrier.ServerProcessId
        //    on the minResource prefix with their exact expected actor(S) / target(X) modes.
        var expectedModeAOnMin = minId == adminAAm.Id ? "S" : "X";
        var expectedModeBOnMin = minId == adminBAm.Id ? "S" : "X";
        await WaitForExactSessionAppLockWaitersAsync(
            database.TargetConnectionString,
            minResource,
            new Dictionary<int, string>
            {
                [spidA] = expectedModeAOnMin,
                [spidB] = expectedModeBOnMin
            },
            expectedBlockingSpid: barrier.ServerProcessId);

        await barrier.CommitAsync();
        var results = await Task.WhenAll(tA, tB);

        // Neither call deadlocks; both fail closed with Forbidden because Admins cannot mutate memberships.
        Assert.False(results[0].Succeeded);
        Assert.Equal("Forbidden", results[0].ErrorCode);
        Assert.False(results[1].Succeeded);
        Assert.Equal("Forbidden", results[1].ErrorCode);

        // 3. Prove ZERO observer contamination from the barrier connection.
        Assert.DoesNotContain(observer.Events, e => e.ServerProcessId == barrier.ServerProcessId || e.ConnectionClientId == barrier.ClientConnectionId);

        // 4. Mandatory, UNCONDITIONAL per-session GUID-order assertions for BOTH operations.
        var seqA = observer.Events
            .Where(e => e.ServerProcessId == spidA && e.ConnectionClientId == clientA && (e.Resource == minResource || e.Resource == maxResource))
            .ToList();
        Assert.Equal(2, seqA.Count);
        Assert.Equal(minResource, seqA[0].Resource);
        Assert.Equal(maxResource, seqA[1].Resource);
        Assert.Equal(minId == adminAAm.Id ? "Shared" : "Exclusive", seqA[0].Mode);
        Assert.Equal(minId == adminAAm.Id ? "Exclusive" : "Shared", seqA[1].Mode);
        Assert.All(seqA, e => Assert.True(e.Completed && e.ReturnCode is >= 0, $"Operation A (SPID={spidA}) lock '{e.Resource}' [{e.Mode}] failed: Completed={e.Completed}, ReturnCode={e.ReturnCode}"));

        var seqB = observer.Events
            .Where(e => e.ServerProcessId == spidB && e.ConnectionClientId == clientB && (e.Resource == minResource || e.Resource == maxResource))
            .ToList();
        Assert.Equal(2, seqB.Count);
        Assert.Equal(minResource, seqB[0].Resource);
        Assert.Equal(maxResource, seqB[1].Resource);
        Assert.Equal(minId == adminBAm.Id ? "Shared" : "Exclusive", seqB[0].Mode);
        Assert.Equal(minId == adminBAm.Id ? "Exclusive" : "Shared", seqB[1].Mode);
        Assert.All(seqB, e => Assert.True(e.Completed && e.ReturnCode is >= 0, $"Operation B (SPID={spidB}) lock '{e.Resource}' [{e.Mode}] failed: Completed={e.Completed}, ReturnCode={e.ReturnCode}"));

        await using var verifyDb = CreateDbContext(database.TargetConnectionString);
        Assert.Equal(MembershipStatus.Active, (await verifyDb.MerchantAccountMemberships.AsNoTracking().SingleAsync(m => m.Id == adminAAm.Id)).Status);
        Assert.Equal(MembershipStatus.Active, (await verifyDb.MerchantAccountMemberships.AsNoTracking().SingleAsync(m => m.Id == adminBAm.Id)).Status);
        Assert.Equal(auditBefore, await verifyDb.MembershipAuditLogs.AsNoTracking().CountAsync());
    }

    /// <summary>
    /// Finding C: Proves H-03 contention on the EXACT acting StoreManager L5 resource generated by
    /// AppLockResourceFactory (not an arbitrary waiter), and verifies the REAL StoreMembershipService.RevokeAsync
    /// acquires Exclusive L5 on that same resource and blocks subsequent stale-authority assignment.
    /// </summary>
    [Fact]
    public async Task StoreMembershipService_ExactL5Contention_And_RealRevokePath_H03()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var setupDb = CreateDbContext(database.TargetConnectionString);
        await setupDb.Database.MigrateAsync();

        var (accountId, store1Id, _) = await SeedAccountAsync(setupDb, "f01r1-h03");
        var foUserId = await SeedUserAsync(setupDb, store1Id, "fo@h03det.test", IdentityCategory.StoreManager);
        var mgrUserId = await SeedUserAsync(setupDb, store1Id, "mgr@h03det.test", IdentityCategory.StoreManager);
        var staffUserId = await SeedUserAsync(setupDb, store1Id, "staff@h03det.test", IdentityCategory.StoreStaff);

        IMerchantMembershipSystemProvisioning acctProv = new MerchantMembershipService(setupDb, TimeProvider.System);
        IStoreMembershipSystemProvisioning storeProv = new StoreMembershipService(setupDb, TimeProvider.System);

        var foAm = (await acctProv.CreateForSystemProvisioningAsync(accountId, foUserId, MerchantAccountMembershipRole.Owner, foUserId, "Seed", CancellationToken.None)).Value!;
        var mgrAm = (await acctProv.CreateForSystemProvisioningAsync(accountId, mgrUserId, MerchantAccountMembershipRole.Admin, foUserId, "Seed", CancellationToken.None)).Value!;
        var staffAm = (await acctProv.CreateForSystemProvisioningAsync(accountId, staffUserId, MerchantAccountMembershipRole.Member, foUserId, "Seed", CancellationToken.None)).Value!;

        var account = await setupDb.MerchantAccounts.SingleAsync(a => a.Id == accountId);
        account.DesignateInitialFoundingOwner(foAm);
        await setupDb.SaveChangesAsync();

        var mgrSm = (await storeProv.AssignForSystemProvisioningAsync(
            accountId, store1Id, mgrAm.Id, StoreMembershipRole.StoreManager, foUserId, "Seed", CancellationToken.None)).Value!;

        var exactL5Resource = AppLockResourceFactory.StoreMembership(mgrSm.Id);
        var auditBefore = await setupDb.MembershipAuditLogs.AsNoTracking().CountAsync();
        var dbName = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(database.TargetConnectionString).InitialCatalog;

        // Phase 1: Acquire Exclusive L5 barrier FIRST and record its exact SPID / ClientConnectionId
        // BEFORE starting the observer so the barrier's own Exclusive lock can NEVER satisfy RevokeAsync assertions.
        await using var barrier = await AcquireExternalAppLockAsync(database.TargetConnectionString, exactL5Resource, "Exclusive");
        using var observer = new SqlClientAppLockObserver(dbName);

        var assignConnReady = new TaskCompletionSource<(int Spid, Guid ClientId)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var revokeConnReady = new TaskCompletionSource<(int Spid, Guid ClientId)>(TaskCreationOptions.RunContinuationsAsynchronously);

        var assignTask = Task.Run(async () =>
        {
            await using var mgrDb = CreateDbContext(database.TargetConnectionString);
            await mgrDb.Database.OpenConnectionAsync();
            var sqlConn = (Microsoft.Data.SqlClient.SqlConnection)mgrDb.Database.GetDbConnection();
            assignConnReady.SetResult((sqlConn.ServerProcessId, sqlConn.ClientConnectionId));
            var mgrSvc = new StoreMembershipService(mgrDb, TimeProvider.System, TestCurrentActorAccessor.ForUser(mgrUserId));
            return await mgrSvc.AssignAsync(accountId, store1Id, staffAm.Id, StoreMembershipRole.StoreStaff, mgrUserId, "StaleAssign", CancellationToken.None);
        });

        var revokeTask = Task.Run(async () =>
        {
            await using var foDb = CreateDbContext(database.TargetConnectionString);
            await foDb.Database.OpenConnectionAsync();
            var sqlConn = (Microsoft.Data.SqlClient.SqlConnection)foDb.Database.GetDbConnection();
            revokeConnReady.SetResult((sqlConn.ServerProcessId, sqlConn.ClientConnectionId));
            var foSvc = new StoreMembershipService(foDb, TimeProvider.System, TestCurrentActorAccessor.ForUser(foUserId));
            return await foSvc.RevokeAsync(mgrSm.Id, foUserId, "RealFoRevoke", CancellationToken.None);
        });

        var (assignSpid, assignClientId) = await assignConnReady.Task;
        var (revokeSpid, revokeClientId) = await revokeConnReady.Task;

        // Barrier, Assign, and Revoke MUST be three distinct SQL Server sessions and connections.
        Assert.NotEqual(barrier.ServerProcessId, assignSpid);
        Assert.NotEqual(barrier.ServerProcessId, revokeSpid);
        Assert.NotEqual(assignSpid, revokeSpid);
        Assert.NotEqual(barrier.ClientConnectionId, assignClientId);
        Assert.NotEqual(barrier.ClientConnectionId, revokeClientId);
        Assert.NotEqual(assignClientId, revokeClientId);

        // Deterministically confirm assignSpid (S) and revokeSpid (X) are both blocked by barrier.ServerProcessId
        // in sys.dm_tran_locks + sys.dm_os_waiting_tasks, with the 32-char prefix as secondary server-side confirmation.
        await WaitForExactSessionAppLockWaitersAsync(
            database.TargetConnectionString,
            exactL5Resource,
            new Dictionary<int, string>
            {
                [assignSpid] = "S",
                [revokeSpid] = "X"
            },
            expectedBlockingSpid: barrier.ServerProcessId);

        // Release barrier so both execute cleanly under SQL Server lock serialization.
        await barrier.CommitAsync();
        var revokeResult = await revokeTask;
        var assignResult = await assignTask;

        Assert.True(revokeResult.Succeeded, revokeResult.ErrorMessage);
        if (!assignResult.Succeeded)
        {
            Assert.Equal("Forbidden", assignResult.ErrorCode);
        }

        // Prove ZERO observer contamination from the barrier connection.
        Assert.DoesNotContain(observer.Events, e => e.ServerProcessId == barrier.ServerProcessId || e.ConnectionClientId == barrier.ClientConnectionId);

        // Strictly attribute the Exclusive L5 lock to revokeSpid/revokeClientId and the Shared L5 lock to assignSpid/assignClientId.
        var revokeL5 = Assert.Single(observer.Events, e =>
            e.ServerProcessId == revokeSpid
            && e.ConnectionClientId == revokeClientId
            && e.Resource == exactL5Resource);
        Assert.Equal("Exclusive", revokeL5.Mode);
        Assert.True(revokeL5.Completed && revokeL5.ReturnCode is >= 0, $"RevokeAsync (SPID={revokeSpid}) L5 lock failed: Completed={revokeL5.Completed}, ReturnCode={revokeL5.ReturnCode}");

        var assignL5 = Assert.Single(observer.Events, e =>
            e.ServerProcessId == assignSpid
            && e.ConnectionClientId == assignClientId
            && e.Resource == exactL5Resource);
        Assert.Equal("Shared", assignL5.Mode);
        Assert.True(assignL5.Completed && assignL5.ReturnCode is >= 0, $"AssignAsync (SPID={assignSpid}) L5 lock failed: Completed={assignL5.Completed}, ReturnCode={assignL5.ReturnCode}");

        // Phase 2: After real RevokeAsync has committed, stale StoreManager AssignAsync MUST fail closed.
        await using var staleDb = CreateDbContext(database.TargetConnectionString);
        var staleSvc = new StoreMembershipService(staleDb, TimeProvider.System, TestCurrentActorAccessor.ForUser(mgrUserId));
        var extraUserId = await SeedUserAsync(staleDb, store1Id, "staff2@h03det.test", IdentityCategory.StoreStaff);
        IMerchantMembershipSystemProvisioning staleAcctProv = new MerchantMembershipService(staleDb, TimeProvider.System);
        var extraAmId = (await staleAcctProv.CreateForSystemProvisioningAsync(accountId, extraUserId, MerchantAccountMembershipRole.Member, foUserId, "Seed", CancellationToken.None)).Value!.Id;
        var auditBeforeStale = await staleDb.MembershipAuditLogs.AsNoTracking().CountAsync();

        var postRevokeAssign = await staleSvc.AssignAsync(accountId, store1Id, extraAmId, StoreMembershipRole.StoreStaff, mgrUserId, "PostRevokeAssign", CancellationToken.None);
        Assert.False(postRevokeAssign.Succeeded);
        Assert.Equal("Forbidden", postRevokeAssign.ErrorCode);

        await using var verifyDb = CreateDbContext(database.TargetConnectionString);
        Assert.Equal(MembershipStatus.Revoked, (await verifyDb.StoreMemberships.AsNoTracking().SingleAsync(s => s.Id == mgrSm.Id)).Status);
        Assert.Equal(0, await verifyDb.StoreMemberships.AsNoTracking().CountAsync(s => s.StoreId == store1Id && s.MerchantAccountMembershipId == extraAmId));
        Assert.Equal(auditBeforeStale, await verifyDb.MembershipAuditLogs.AsNoTracking().CountAsync());
        Assert.True(await verifyDb.MembershipAuditLogs.AsNoTracking().CountAsync() > auditBefore);
    }

    [Fact]
    public async Task SystemProvisioningActor_Invariants_Attribution_And_NoPrematureFlush()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (_, store1Id, _) = await SeedAccountAsync(db, "f01r1-sysactor");
        var realUserId = await SeedUserAsync(db, store1Id, "real@sysactor.test", IdentityCategory.StoreManager);

        // 1. Valid candidate actor returns candidate ID with null fallback reason.
        var (validActorId, validReason) = await SystemProvisioningActor.ResolveAuditActorAsync(
            db, realUserId, DateTimeOffset.UtcNow, CancellationToken.None);
        Assert.Equal(realUserId, validActorId);
        Assert.Null(validReason);

        // 2. Track an unrelated entity (unsaved) and resolve missing candidate -> must NOT flush unrelated entity.
        var unsavedAccount = MerchantAccount.Create(Guid.NewGuid(), "ShouldNotFlush", DateTimeOffset.UtcNow);
        db.MerchantAccounts.Add(unsavedAccount);

        var (fallbackId, fallbackReason) = await SystemProvisioningActor.ResolveAuditActorAsync(
            db, Guid.NewGuid(), DateTimeOffset.UtcNow, CancellationToken.None);
        Assert.Equal(SystemProvisioningActor.UserId, fallbackId);
        Assert.Equal(SystemProvisioningActor.FallbackReason, fallbackReason);

        await using var verifyDb = CreateDbContext(database.TargetConnectionString);
        Assert.False(await verifyDb.MerchantAccounts.AsNoTracking().AnyAsync(a => a.Id == unsavedAccount.Id));

        var sysUser = await verifyDb.Users.AsNoTracking().SingleAsync(u => u.Id == SystemProvisioningActor.UserId);
        Assert.False(sysUser.IsActive);
        Assert.Null(sysUser.StoreId);
        Assert.Null(sysUser.PasswordHash);
        Assert.True(sysUser.LockoutEnabled);
        Assert.True(sysUser.LockoutEnd.HasValue && sysUser.LockoutEnd.Value.UtcDateTime.Year >= 9999);
        Assert.False(sysUser.TwoFactorEnabled);
        Assert.Equal(MfaEnrollmentStatus.NotEnrolled, sysUser.MfaEnrollmentStatus);
        Assert.False(await verifyDb.UserRoles.AsNoTracking().AnyAsync(ur => ur.UserId == SystemProvisioningActor.UserId));
        Assert.False(await verifyDb.MerchantAccountMemberships.AsNoTracking().AnyAsync(m => m.UserId == SystemProvisioningActor.UserId));
    }

    private sealed record DmTranLockWaitInfo(
        int RequestSessionId,
        string RequestMode,
        string RequestStatus,
        string ResourceDescription,
        short? BlockingSessionId);

    private sealed class CapturedAppLockEvent(
        Guid operationId,
        int serverProcessId,
        Guid connectionClientId,
        string resource,
        string mode)
    {
        public Guid OperationId { get; } = operationId;
        public int ServerProcessId { get; } = serverProcessId;
        public Guid ConnectionClientId { get; } = connectionClientId;
        public string Resource { get; } = resource;
        public string Mode { get; } = mode;
        public bool Completed { get; set; }
        public int? ReturnCode { get; set; }
    }

    /// <summary>
    /// Observes Microsoft.Data.SqlClient DiagnosticListener events for raw ADO.NET sys.sp_getapplock
    /// commands (both WriteCommandBefore and WriteCommandAfter) scoped to the disposable test database.
    /// </summary>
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
                var cmd = pair.Value.GetType().GetProperty("Command")?.GetValue(pair.Value) as Microsoft.Data.SqlClient.SqlCommand;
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
                        opId,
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
                    var cmd = pair.Value.GetType().GetProperty("Command")?.GetValue(pair.Value) as Microsoft.Data.SqlClient.SqlCommand;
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
        Microsoft.Data.SqlClient.SqlConnection connection,
        Microsoft.Data.SqlClient.SqlTransaction transaction) : IAsyncDisposable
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
