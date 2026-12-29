using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using RetailFlow.Application.Identity;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// Standalone verification suite for Stage 2 membership provisioning consistency (commit 1670282 review):
/// - P1: Canonical provisioning via IMerchantMembershipService / IStoreMembershipService (AppLock L2 -> L2b -> L3 -> L4).
/// - P2: Explicit SystemProvisioningActor audit attribution (never self-attributing to target user).
/// - P2: Fail-fast test seeder validation on revoked/inactive/inconsistent memberships.
/// </summary>
public sealed class Stage2MembershipProvisioningConsistencyTests : IClassFixture<CatalogSqlTestFixture>
{
    private readonly CatalogSqlTestFixture _fixture;

    public Stage2MembershipProvisioningConsistencyTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private static RetailFlowDbContext CreateDbContext(string connectionString) =>
        new(new DbContextOptionsBuilder<RetailFlowDbContext>()
            .UseSqlServer(connectionString)
            .Options);

    private static async Task<(Guid AccountId, Guid StoreId)> SeedAccountAndStoreAsync(
        RetailFlowDbContext db,
        string slug)
    {
        var now = DateTimeOffset.UtcNow;
        var account = MerchantAccount.Create(Guid.NewGuid(), slug, now);
        var currency = await db.Currencies.FirstAsync(c => c.Code == "JOD");
        var store = Store.Create(Guid.NewGuid(), account.Id, slug, slug, StoreType.OnlineOnly, StoreStatus.Active, now);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, currency, "Asia/Amman", deliveryEnabled: true, pickupEnabled: false);
        db.MerchantAccounts.Add(account);
        db.Stores.Add(store);
        db.StoreSettings.Add(settings);
        await db.SaveChangesAsync();
        return (account.Id, store.Id);
    }

    [Fact]
    public async Task CreateMerchantOwnerAsync_WithoutPersistedActor_AttributesToSystemProvisioningActor_NotTargetUser()
    {
        var storeId = Guid.Empty;
        try
        {
            await using var scope = _fixture.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var (accountId, createdStoreId) = await SeedAccountAndStoreAsync(db, $"prov-sys-{Guid.NewGuid():N}"[..20]);
            storeId = createdStoreId;

            var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
            var created = await auth.CreateMerchantOwnerAsync(
                storeId,
                new CreateMerchantUserCommand($"sys-{Guid.NewGuid():N}@prov.test", "Owner Sys", "Str0ngPassphrase!2026"),
                actor: null,
                CancellationToken.None);

            var acctMembership = await db.MerchantAccountMemberships
                .AsNoTracking()
                .SingleAsync(m => m.MerchantAccountId == accountId && m.UserId == created.UserId);
            Assert.Equal(MerchantAccountMembershipRole.Owner, acctMembership.Role);
            Assert.Equal(MembershipStatus.Active, acctMembership.Status);

            var storeMembership = await db.StoreMemberships
                .AsNoTracking()
                .SingleAsync(m => m.StoreId == storeId && m.MerchantAccountMembershipId == acctMembership.Id);
            Assert.Equal(StoreMembershipRole.StoreManager, storeMembership.Role);
            Assert.Equal(MembershipStatus.Active, storeMembership.Status);

            var logs = await db.MembershipAuditLogs
                .AsNoTracking()
                .Where(l => l.MerchantAccountMembershipId == acctMembership.Id || l.StoreMembershipId == storeMembership.Id)
                .ToArrayAsync();
            Assert.Equal(2, logs.Length);
            Assert.All(logs, l =>
            {
                Assert.NotEqual(created.UserId, l.ActorUserId);
                Assert.Equal(SystemProvisioningActor.UserId, l.ActorUserId);
                Assert.Equal(SystemProvisioningActor.FallbackReason, l.Reason);
            });

            var systemUser = await db.Users
                .AsNoTracking()
                .SingleAsync(u => u.Id == SystemProvisioningActor.UserId);
            Assert.False(systemUser.IsActive);
            Assert.Null(systemUser.StoreId);
            Assert.Null(systemUser.PasswordHash);
            Assert.False(await db.UserRoles.AnyAsync(ur => ur.UserId == SystemProvisioningActor.UserId));
        }
        finally
        {
            if (storeId != Guid.Empty)
            {
                await _fixture.DeleteStoresAsync(storeId);
            }
        }
    }

    [Fact]
    public async Task CreateMerchantOwnerAsync_WithPersistedActor_AttributesToRealActor()
    {
        var storeId = Guid.Empty;
        try
        {
            await using var scope = _fixture.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var (accountId, createdStoreId) = await SeedAccountAndStoreAsync(db, $"prov-act-{Guid.NewGuid():N}"[..20]);
            storeId = createdStoreId;

            var realActorId = Guid.NewGuid();
            db.Users.Add(new RetailFlowIdentityUser
            {
                Id = realActorId,
                StoreId = null,
                UserName = realActorId.ToString("N"),
                NormalizedUserName = realActorId.ToString("N").ToUpperInvariant(),
                Email = $"actor-{Guid.NewGuid():N}@prov.test",
                NormalizedEmail = $"ACTOR-{Guid.NewGuid():N}@PROV.TEST",
                DisplayName = "Real Admin",
                IsActive = true,
                EmailConfirmed = true,
                SecurityStamp = Guid.NewGuid().ToString("N"),
                CreatedAtUtc = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();

            var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
            var created = await auth.CreateMerchantOwnerAsync(
                storeId,
                new CreateMerchantUserCommand($"tgt-{Guid.NewGuid():N}@prov.test", "Target Owner", "Str0ngPassphrase!2026"),
                new RetailFlow.Application.Stores.PlatformAuditActor(realActorId, "actor@prov.test", "corr-1", "127.0.0.1"),
                CancellationToken.None);

            var acctMembership = await db.MerchantAccountMemberships
                .AsNoTracking()
                .SingleAsync(m => m.MerchantAccountId == accountId && m.UserId == created.UserId);
            var logs = await db.MembershipAuditLogs
                .AsNoTracking()
                .Where(l => l.MerchantAccountMembershipId == acctMembership.Id)
                .ToArrayAsync();

            Assert.Equal(2, logs.Length);
            Assert.All(logs, l =>
            {
                Assert.Equal(realActorId, l.ActorUserId);
                Assert.Null(l.Reason);
            });
        }
        finally
        {
            if (storeId != Guid.Empty)
            {
                await _fixture.DeleteStoresAsync(storeId);
            }
        }
    }

    [Fact]
    public async Task SystemProvisioningActor_WhenTamperedActive_FailsClosed()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        await SystemProvisioningActor.EnsureExistsAsync(db, DateTimeOffset.UtcNow, CancellationToken.None);
        await db.Users
            .Where(u => u.Id == SystemProvisioningActor.UserId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, true));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => SystemProvisioningActor.ResolveAuditActorAsync(db, null, DateTimeOffset.UtcNow, CancellationToken.None));
    }

    [Fact]
    public async Task TestMembershipSeedHelper_FailsFast_OnRevokedOrWrongRole_WithoutReactivating()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, storeId) = await SeedAccountAndStoreAsync(db, "prov-seed-fail");
        var userId = Guid.NewGuid();
        db.Users.Add(new RetailFlowIdentityUser
        {
            Id = userId,
            StoreId = storeId,
            UserName = userId.ToString("N"),
            NormalizedUserName = userId.ToString("N").ToUpperInvariant(),
            Email = "revoked@prov.test",
            NormalizedEmail = "REVOKED@PROV.TEST",
            DisplayName = "Revoked",
            IsActive = true,
            EmailConfirmed = true,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        await TestMembershipSeedHelper.EnsureOwnerMembershipAsync(db, storeId, userId);

        // Revoke StoreMembership -> seeder must fail fast and never silently reactivate.
        var sm = await db.StoreMemberships.SingleAsync(x => x.StoreId == storeId);
        sm.Revoke("TestRevoke", DateTimeOffset.UtcNow);
        await db.SaveChangesAsync();

        var exStore = await Assert.ThrowsAsync<InvalidOperationException>(
            () => TestMembershipSeedHelper.EnsureOwnerMembershipAsync(db, storeId, userId));
        Assert.Contains("StoreMembership", exStore.Message, StringComparison.Ordinal);
        Assert.Equal(MembershipStatus.Revoked, (await db.StoreMemberships.AsNoTracking().SingleAsync(x => x.Id == sm.Id)).Status);

        // Revoke parent MerchantAccountMembership -> seeder must fail fast and never silently reactivate.
        var am = await db.MerchantAccountMemberships.SingleAsync(x => x.MerchantAccountId == accountId && x.UserId == userId);
        am.Revoke("TestParentRevoke", DateTimeOffset.UtcNow);
        await db.SaveChangesAsync();

        var exAcct = await Assert.ThrowsAsync<InvalidOperationException>(
            () => TestMembershipSeedHelper.EnsureOwnerMembershipAsync(db, storeId, userId));
        Assert.Contains("MerchantAccountMembership", exAcct.Message, StringComparison.Ordinal);
        Assert.Equal(MembershipStatus.Revoked, (await db.MerchantAccountMemberships.AsNoTracking().SingleAsync(x => x.Id == am.Id)).Status);
    }

    [Fact]
    public async Task Concurrent_OwnerCreate_And_OwnerRevoke_SerializeUnderCanonicalLocks_NoDeadlock()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var dbSetup = CreateDbContext(database.TargetConnectionString);
        await dbSetup.Database.MigrateAsync();

        var (accountId, storeId) = await SeedAccountAndStoreAsync(dbSetup, "prov-toctou");
        var owner1Id = Guid.NewGuid();
        var owner2Id = Guid.NewGuid();
        foreach (var uid in new[] { owner1Id, owner2Id })
        {
            dbSetup.Users.Add(new RetailFlowIdentityUser
            {
                Id = uid,
                StoreId = storeId,
                UserName = uid.ToString("N"),
                NormalizedUserName = uid.ToString("N").ToUpperInvariant(),
                Email = $"{uid:N}@prov.test",
                NormalizedEmail = $"{uid:N}@PROV.TEST".ToUpperInvariant(),
                DisplayName = "Owner",
                IsActive = true,
                EmailConfirmed = true,
                SecurityStamp = Guid.NewGuid().ToString("N"),
                CreatedAtUtc = DateTimeOffset.UtcNow
            });
        }
        await dbSetup.SaveChangesAsync();

        var (sysActorId, reason) = await SystemProvisioningActor.ResolveAuditActorAsync(dbSetup, null, DateTimeOffset.UtcNow, CancellationToken.None);
        var setupSvc = new MerchantMembershipService(dbSetup, TimeProvider.System);
        var owner1Created = await setupSvc.CreateAsync(accountId, owner1Id, MerchantAccountMembershipRole.Owner, sysActorId, reason, CancellationToken.None);
        Assert.True(owner1Created.Succeeded);

        await using var db1 = CreateDbContext(database.TargetConnectionString);
        await using var db2 = CreateDbContext(database.TargetConnectionString);
        var svc1 = new MerchantMembershipService(db1, TimeProvider.System);
        var svc2 = new MerchantMembershipService(db2, TimeProvider.System);

        var createOwner2 = svc1.CreateAsync(accountId, owner2Id, MerchantAccountMembershipRole.Owner, sysActorId, reason, CancellationToken.None);
        var revokeOwner1 = svc2.RevokeAsync(owner1Created.Value!.Id, sysActorId, "ConcurrentRevoke", CancellationToken.None);

        var results = await Task.WhenAll(createOwner2, revokeOwner1);
        Assert.True(results[0].Succeeded, $"Expected Owner2 creation to succeed, got {results[0].ErrorCode}: {results[0].ErrorMessage}");

        await using var dbVerify = CreateDbContext(database.TargetConnectionString);
        var activeOwners = await dbVerify.MerchantAccountMemberships
            .CountAsync(m => m.MerchantAccountId == accountId && m.Role == MerchantAccountMembershipRole.Owner && m.Status == MembershipStatus.Active);
        Assert.True(activeOwners >= 1, $"Invariant violated: found {activeOwners} active Owners.");
    }
}
