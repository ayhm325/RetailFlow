using RetailFlow.Api.IntegrationTests.Helpers;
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
            var created = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider,
                storeId,
                new CreateMerchantUserCommand($"sys-{Guid.NewGuid():N}@prov.test", "Owner Sys", "Str0ngPassphrase!2026"),
                actor: null,
                CancellationToken.None);

            var acctMembership = await db.MerchantAccountMemberships
                .AsNoTracking()
                .SingleAsync(m => m.MerchantAccountId == accountId && m.UserId == created.UserId);
            Assert.Equal(MerchantAccountMembershipRole.Member, acctMembership.Role);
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
                IdentityCategory = IdentityCategory.PlatformAdmin,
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
            var created = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider,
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
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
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
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, storeId) = await SeedAccountAndStoreAsync(db, "prov-seed-fail");
        var userId = Guid.NewGuid();
        db.Users.Add(new RetailFlowIdentityUser
        {
            Id = userId,
            StoreId = storeId,
            IdentityCategory = IdentityCategory.StoreManager,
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
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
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
                IdentityCategory = IdentityCategory.StoreManager,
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

        // Two concurrent initial FoundingOwner provisioning attempts race under L0 -> L2 -> L2b.
        // Exactly one succeeds, one fails with AdditionalOwnerDisabled, and DB holds 1 Owner matching pointer.
        async Task<MembershipOperationResult<MerchantAccountMembership>> TryProvisionAsync(Guid candidateUserId, string email)
        {
            await using var db = CreateDbContext(database.TargetConnectionString);
            IMerchantMembershipSystemProvisioning prov = new MerchantMembershipService(db, TimeProvider.System);
            await using var tx = await db.Database.BeginTransactionAsync();
            await AppLockResourceFactory.AcquireOrderedIdentityEmailsAsync(db, tx, [email.ToUpperInvariant()], AppLockMode.Exclusive, CancellationToken.None);
            await AppLockResourceFactory.AcquireAsync(db, tx, AppLockResourceFactory.MerchantAccountOwnerSet(accountId), AppLockMode.Exclusive, CancellationToken.None);
            await AppLockResourceFactory.AcquireAsync(db, tx, AppLockResourceFactory.MerchantAccountUser(accountId, candidateUserId), AppLockMode.Exclusive, CancellationToken.None);
            var res = await prov.ProvisionInitialFoundingOwnerWithinLockedTransactionAsync(
                tx.TransactionId, accountId, candidateUserId, null, "ConcurrentInitialFounder", CancellationToken.None);
            if (res.Succeeded)
            {
                await tx.CommitAsync();
            }
            else
            {
                await tx.RollbackAsync();
            }
            return res;
        }

        // Ensure both test users have FoundingOwner category, EmailConfirmed, StoreId == null.
        await dbSetup.Users
            .Where(u => u.Id == owner1Id || u.Id == owner2Id)
            .ExecuteUpdateAsync(s => s
                .SetProperty(u => u.IdentityCategory, IdentityCategory.FoundingOwner)
                .SetProperty(u => u.StoreId, (Guid?)null)
                .SetProperty(u => u.EmailConfirmed, true));

        var emails = await dbSetup.Users.AsNoTracking()
            .Where(u => u.Id == owner1Id || u.Id == owner2Id)
            .ToDictionaryAsync(u => u.Id, u => u.Email!);

        var results = await Task.WhenAll(
            TryProvisionAsync(owner1Id, emails[owner1Id]),
            TryProvisionAsync(owner2Id, emails[owner2Id]));

        Assert.Equal(1, results.Count(r => r.Succeeded));
        Assert.Equal(1, results.Count(r => !r.Succeeded && r.ErrorCode == "AdditionalOwnerDisabled"));

        await using var dbVerify = CreateDbContext(database.TargetConnectionString);
        var activeOwners = await dbVerify.MerchantAccountMemberships
            .AsNoTracking()
            .Where(m => m.MerchantAccountId == accountId && m.Role == MerchantAccountMembershipRole.Owner && m.Status == MembershipStatus.Active)
            .ToListAsync();
        Assert.Single(activeOwners);
        var finalAccount = await dbVerify.MerchantAccounts.AsNoTracking().SingleAsync(a => a.Id == accountId);
        Assert.Equal(activeOwners[0].Id, finalAccount.FoundingOwnerMembershipId);
    }

    [Fact]
    public async Task SystemProvisioningActor_EnsureExists_DoesNotFlushTrackedChanges_And_FailsClosedOnInteractiveTampering()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        // Concurrent first-insert contention: two parallel DbContexts race to create the system actor.
        await Task.WhenAll(
            Task.Run(async () =>
            {
                await using var db1 = CreateDbContext(database.TargetConnectionString);
                await SystemProvisioningActor.EnsureExistsAsync(db1, DateTimeOffset.UtcNow, CancellationToken.None);
            }),
            Task.Run(async () =>
            {
                await using var db2 = CreateDbContext(database.TargetConnectionString);
                await SystemProvisioningActor.EnsureExistsAsync(db2, DateTimeOffset.UtcNow, CancellationToken.None);
            }));

        var unsavedStoreId = Guid.NewGuid();
        var unsavedStore = Store.Create(
            unsavedStoreId,
            "Unsaved Store",
            $"unsaved-{Guid.NewGuid():N}"[..16],
            StoreType.OnlineOnly,
            StoreStatus.Active,
            DateTimeOffset.UtcNow);
        db.Stores.Add(unsavedStore);

        await SystemProvisioningActor.EnsureExistsAsync(db, DateTimeOffset.UtcNow, CancellationToken.None);

        // Unrelated tracked entity must NOT have been flushed to the database.
        Assert.Equal(EntityState.Added, db.Entry(unsavedStore).State);
        await using (var dbCheck = CreateDbContext(database.TargetConnectionString))
        {
            Assert.False(await dbCheck.Stores.AsNoTracking().AnyAsync(s => s.Id == unsavedStoreId));
            Assert.Equal(1, await dbCheck.Users.AsNoTracking().CountAsync(u => u.Id == SystemProvisioningActor.UserId));
        }

        // Calling again on clean context succeeds.
        db.ChangeTracker.Clear();
        await SystemProvisioningActor.EnsureExistsAsync(db, DateTimeOffset.UtcNow, CancellationToken.None);

        // Tampering with LockoutEnabled fails closed.
        await db.Users.Where(u => u.Id == SystemProvisioningActor.UserId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.LockoutEnabled, false));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            SystemProvisioningActor.EnsureExistsAsync(db, DateTimeOffset.UtcNow, CancellationToken.None));
        await db.Users.Where(u => u.Id == SystemProvisioningActor.UserId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.LockoutEnabled, true));

        // Tampering with TwoFactorEnabled fails closed.
        await db.Users.Where(u => u.Id == SystemProvisioningActor.UserId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.TwoFactorEnabled, true));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            SystemProvisioningActor.EnsureExistsAsync(db, DateTimeOffset.UtcNow, CancellationToken.None));
        await db.Users.Where(u => u.Id == SystemProvisioningActor.UserId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.TwoFactorEnabled, false));

        // Tampering with MfaEnrollmentStatus fails closed.
        await db.Users.Where(u => u.Id == SystemProvisioningActor.UserId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.MfaEnrollmentStatus, MfaEnrollmentStatus.EnrollmentPending));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            SystemProvisioningActor.EnsureExistsAsync(db, DateTimeOffset.UtcNow, CancellationToken.None));
        await db.Users.Where(u => u.Id == SystemProvisioningActor.UserId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.MfaEnrollmentStatus, MfaEnrollmentStatus.NotEnrolled));

        // Tampering with EmailConfirmed fails closed.
        await db.Users.Where(u => u.Id == SystemProvisioningActor.UserId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.EmailConfirmed, true));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            SystemProvisioningActor.EnsureExistsAsync(db, DateTimeOffset.UtcNow, CancellationToken.None));
        await db.Users.Where(u => u.Id == SystemProvisioningActor.UserId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.EmailConfirmed, false));

        // Tampering with PhoneNumberConfirmed fails closed.
        await db.Users.Where(u => u.Id == SystemProvisioningActor.UserId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.PhoneNumberConfirmed, true));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            SystemProvisioningActor.EnsureExistsAsync(db, DateTimeOffset.UtcNow, CancellationToken.None));
        await db.Users.Where(u => u.Id == SystemProvisioningActor.UserId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.PhoneNumberConfirmed, false));

        // Tampering with LockoutEnd fails closed.
        await db.Users.Where(u => u.Id == SystemProvisioningActor.UserId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.LockoutEnd, (DateTimeOffset?)null));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            SystemProvisioningActor.EnsureExistsAsync(db, DateTimeOffset.UtcNow, CancellationToken.None));
        await db.Users.Where(u => u.Id == SystemProvisioningActor.UserId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.LockoutEnd, DateTimeOffset.MaxValue));

        // Tampering by assigning a role fails closed.
        if (!await db.Roles.AnyAsync(r => r.Id == RetailFlowIdentityRole.MerchantOwnerRoleId))
        {
            db.Roles.Add(new RetailFlowIdentityRole
            {
                Id = RetailFlowIdentityRole.MerchantOwnerRoleId,
                Name = IdentityRoleNames.MerchantOwner,
                NormalizedName = IdentityRoleNames.MerchantOwner.ToUpperInvariant()
            });
            await db.SaveChangesAsync();
        }
        var roleLink = new Microsoft.AspNetCore.Identity.IdentityUserRole<Guid>
        {
            UserId = SystemProvisioningActor.UserId,
            RoleId = RetailFlowIdentityRole.MerchantOwnerRoleId
        };
        db.UserRoles.Add(roleLink);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            SystemProvisioningActor.EnsureExistsAsync(db, DateTimeOffset.UtcNow, CancellationToken.None));

        db.UserRoles.Remove(roleLink);
        await db.SaveChangesAsync();

        // Tampering by assigning a MerchantAccountMembership fails closed.
        var account = MerchantAccount.Create(Guid.NewGuid(), $"sys-tamper-{Guid.NewGuid():N}"[..20], DateTimeOffset.UtcNow);
        db.MerchantAccounts.Add(account);
        var membership = MerchantAccountMembership.CreateInitialFoundingOwner(
            Guid.NewGuid(),
            account.Id,
            SystemProvisioningActor.UserId,
            DateTimeOffset.UtcNow);
        db.MerchantAccountMemberships.Add(membership);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            SystemProvisioningActor.EnsureExistsAsync(db, DateTimeOffset.UtcNow, CancellationToken.None));
    }
}
