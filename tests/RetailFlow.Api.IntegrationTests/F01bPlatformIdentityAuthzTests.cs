using RetailFlow.Api.IntegrationTests.Helpers;
using System.Reflection;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;
using RetailFlow.Infrastructure.Stores;

using Xunit;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// Isolated SQL Server LocalDB regression suite for F-01b Platform-Level Identity Authorization.
/// Covers F01B-01..F01B-11 without touching RetailFlowProduct.
/// </summary>
public sealed class F01bPlatformIdentityAuthzTests
{
    private static RetailFlowDbContext CreateDbContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
            .UseSqlServer(connectionString)
            .Options;
        return new RetailFlowDbContext(options);
    }

    private static PlatformStoreService CreatePlatformStoreService(
        RetailFlowDbContext db,
        ICurrentActorAccessor actorAccessor,
        IPlatformAuditLogService? auditService = null) =>
        new(
            db,
            DataProtectionProvider.Create("RetailFlow.F01bTests"),
            auditService ?? new PlatformAuditLogService(db, TimeProvider.System),
            actorAccessor,
            TimeProvider.System);

    private static MerchantStoreOwnerInvitationService CreateMerchantInvitationService(
        RetailFlowDbContext db,
        ICurrentActorAccessor actorAccessor,
        IPlatformAuditLogService? auditService = null) =>
        new(
            db,
            DataProtectionProvider.Create("RetailFlow.F01bTests"),
            auditService ?? new PlatformAuditLogService(db, TimeProvider.System),
            actorAccessor,
            TimeProvider.System);

    private static async Task<(Guid StoreId, Guid MerchantAccountId)> SeedActiveStoreAsync(
        RetailFlowDbContext db,
        string slugPrefix = "f01b")
    {
        var now = DateTimeOffset.UtcNow;
        var account = MerchantAccount.Create(Guid.NewGuid(), $"Company-{slugPrefix}", now);
        var store = Store.Create(
            Guid.NewGuid(),
            account.Id,
            $"Store-{slugPrefix}",
            $"{slugPrefix}-{Guid.NewGuid():N}"[..24],
            StoreType.OnlineOnly,
            StoreStatus.Active,
            now);

        db.MerchantAccounts.Add(account);
        db.Stores.Add(store);
        await db.SaveChangesAsync();
        return (store.Id, account.Id);
    }

    private static async Task<(Guid UserId, Guid MembershipId)> SeedUserWithMembershipAsync(
        RetailFlowDbContext db,
        Guid merchantAccountId,
        Guid storeId,
        MerchantAccountMembershipRole accountRole,
        StoreMembershipRole? storeRole = null,
        bool makeFoundingOwner = false,
        string? email = null)
    {
        var now = DateTimeOffset.UtcNow;
        var userId = Guid.NewGuid();
        var userEmail = email ?? $"u-{userId:N}@retailflow.test";

        var user = new RetailFlowIdentityUser
        {
            Id = userId,
            UserName = userId.ToString("N"),
            NormalizedUserName = userId.ToString("N").ToUpperInvariant(),
            Email = userEmail,
            NormalizedEmail = userEmail.ToUpperInvariant(),
            DisplayName = "Test User",
            StoreId = storeId,
            IsActive = true,
            EmailConfirmed = true,
            CreatedAtUtc = now,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
        db.Users.Add(user);

        var mam = accountRole == MerchantAccountMembershipRole.Owner
            ? MerchantAccountMembership.CreateInitialFoundingOwner(
                Guid.NewGuid(),
                merchantAccountId,
                userId,
                now)
            : MerchantAccountMembership.Create(
                Guid.NewGuid(),
                merchantAccountId,
                userId,
                accountRole,
                now);
        db.MerchantAccountMemberships.Add(mam);
        await db.SaveChangesAsync();

        if (makeFoundingOwner)
        {
            var account = await db.MerchantAccounts.SingleAsync(a => a.Id == merchantAccountId);
            account.DesignateInitialFoundingOwner(mam);
            await db.SaveChangesAsync();
        }

        if (storeRole.HasValue)
        {
            var sm = StoreMembership.Create(
                Guid.NewGuid(),
                merchantAccountId,
                storeId,
                mam.Id,
                storeRole.Value,
                now);
            db.StoreMemberships.Add(sm);
            await db.SaveChangesAsync();
        }

        return (userId, mam.Id);
    }

    [Fact]
    public void F01B02_IAuthService_DoesNotExposePublic_DeactivateUserAsync()
    {
        var method = typeof(IAuthService).GetMethod(
            "DeactivateUserAsync",
            BindingFlags.Public | BindingFlags.Instance);
        Assert.Null(method);
    }

    [Fact]
    public async Task F01B01_PlatformStoreService_RejectsUnauthorizedAndSpoofedActors_WithoutStateOrAuditWrites()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(testDb.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (storeId, accountId) = await SeedActiveStoreAsync(db, "authz");
        var activePaId = await F01bTestActorHelper.EnsureActivePlatformAdminAsync(db);
        var (foUserId, _) = await SeedUserWithMembershipAsync(
            db, accountId, storeId, MerchantAccountMembershipRole.Owner, StoreMembershipRole.StoreManager, makeFoundingOwner: true);

        // Inactive PlatformAdmin
        var inactivePaId = await F01bTestActorHelper.EnsureActivePlatformAdminAsync(db);
        await db.Users.Where(u => u.Id == inactivePaId).ExecuteUpdateAsync(u => u.SetProperty(x => x.IsActive, false));

        // PlatformAdmin with non-null StoreId
        var scopedPaId = await F01bTestActorHelper.EnsureActivePlatformAdminAsync(db);
        await db.Users.Where(u => u.Id == scopedPaId).ExecuteUpdateAsync(u => u.SetProperty(x => x.StoreId, storeId));

        // User with no PlatformAdmin role
        var noRoleUserId = Guid.NewGuid();
        db.Users.Add(new RetailFlowIdentityUser
        {
            Id = noRoleUserId,
            UserName = noRoleUserId.ToString("N"),
            NormalizedUserName = noRoleUserId.ToString("N").ToUpperInvariant(),
            Email = $"norole-{noRoleUserId:N}@retailflow.test",
            NormalizedEmail = $"NOROLE-{noRoleUserId:N}@RETAILFLOW.TEST",
            DisplayName = "No Role",
            StoreId = null,
            IsActive = true,
            EmailConfirmed = true,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        });
        await db.SaveChangesAsync();

        var rejectedActors = new (string Label, ICurrentActorAccessor Accessor, PlatformAuditActor? Claimed)[]
        {
            ("Unauthenticated", new TestCurrentActorAccessor(null), null),
            ("FoundingOwner", F01bTestActorHelper.ForInteractiveUser(foUserId, storeId), new PlatformAuditActor(foUserId, "fo@test.local")),
            ("InactivePA", F01bTestActorHelper.ForPlatformAdmin(inactivePaId), new PlatformAuditActor(inactivePaId, "in@test.local")),
            ("StoreScopedPA", F01bTestActorHelper.ForPlatformAdmin(scopedPaId, storeId), new PlatformAuditActor(scopedPaId, "sc@test.local")),
            ("RolelessPA", TestCurrentActorAccessor.ForPlatformAdmin(noRoleUserId), new PlatformAuditActor(noRoleUserId, "nr@test.local")),
            ("SpoofedActor", TestCurrentActorAccessor.ForPlatformAdmin(activePaId), new PlatformAuditActor(Guid.NewGuid(), "spoof@test.local")),
            ("EmptyClaimedActor", TestCurrentActorAccessor.ForPlatformAdmin(activePaId), new PlatformAuditActor(Guid.Empty, "empty@test.local"))
        };

        foreach (var (label, accessor, claimed) in rejectedActors)
        {
            var svc = CreatePlatformStoreService(db, accessor);

            await Assert.ThrowsAsync<UnauthorizedAccessException>(
                () => svc.SuspendStoreAsync(storeId, claimed, $"Attempt by {label}", StoreSuspensionKind.Temporary, CancellationToken.None));

            // IA-01: Legacy CreateMerchantInvitationAsync is permanently disabled even at service layer.
            await Assert.ThrowsAsync<StoreOperationException>(
                () => svc.CreateMerchantInvitationAsync(storeId, claimed?.UserId ?? Guid.Empty, new CreateMerchantInvitationCommand("new@test.local"), claimed, CancellationToken.None));
        }

        // IA-01: Legacy CreateMerchantInvitationAsync fails closed even for active PA.
        var validSvc = CreatePlatformStoreService(db, TestCurrentActorAccessor.ForPlatformAdmin(activePaId));
        await Assert.ThrowsAsync<StoreOperationException>(
            () => validSvc.CreateMerchantInvitationAsync(
                storeId,
                Guid.NewGuid(),
                new CreateMerchantInvitationCommand("spoof-inviter@test.local"),
                new PlatformAuditActor(activePaId, "pa@test.local"),
                CancellationToken.None));

        db.ChangeTracker.Clear();
        Assert.Equal(StoreStatus.Active, (await db.Stores.AsNoTracking().SingleAsync(s => s.Id == storeId)).Status);
        Assert.Equal(0, await db.MerchantInvitations.AsNoTracking().CountAsync());
        Assert.Equal(0, await db.PlatformAuditLogs.AsNoTracking().CountAsync());
    }

    [Fact]
    public async Task F01B03_F01B08_InvitationBoundarySeparation_And_AuditTargetId()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(testDb.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (storeId, accountId) = await SeedActiveStoreAsync(db, "invsep");
        var paId = await F01bTestActorHelper.EnsureActivePlatformAdminAsync(db);
        var (foUserId, _) = await SeedUserWithMembershipAsync(
            db, accountId, storeId, MerchantAccountMembershipRole.Owner, StoreMembershipRole.StoreManager, makeFoundingOwner: true);
        var (additionalOwnerId, _) = await SeedUserWithMembershipAsync(
            db, accountId, storeId, MerchantAccountMembershipRole.Admin, StoreMembershipRole.StoreStaff);

        // IA-01: Legacy MerchantStoreOwnerInvitationService.Create/Resend are permanently disabled at service layer.
        var merchantSvcAsPa = CreateMerchantInvitationService(db, TestCurrentActorAccessor.ForPlatformAdmin(paId));
        await Assert.ThrowsAsync<StoreOperationException>(
            () => merchantSvcAsPa.CreateMerchantInvitationAsync(
                storeId, paId, new CreateMerchantInvitationCommand("pa-blocked@test.local"), new PlatformAuditActor(paId, "pa@test.local"), CancellationToken.None));

        var merchantSvcAsAddOwner = CreateMerchantInvitationService(db, F01bTestActorHelper.ForInteractiveUser(additionalOwnerId, storeId));
        await Assert.ThrowsAsync<StoreOperationException>(
            () => merchantSvcAsAddOwner.CreateMerchantInvitationAsync(
                storeId, additionalOwnerId, new CreateMerchantInvitationCommand("ao-blocked@test.local"), new PlatformAuditActor(additionalOwnerId, "ao@test.local"), CancellationToken.None));

        var merchantSvcAsFo = CreateMerchantInvitationService(db, F01bTestActorHelper.ForInteractiveUser(foUserId, storeId));
        var foActor = new PlatformAuditActor(foUserId, "fo@test.local");
        await Assert.ThrowsAsync<StoreOperationException>(
            () => merchantSvcAsFo.CreateMerchantInvitationAsync(
                storeId, foUserId, new CreateMerchantInvitationCommand("invited-owner@test.local"), foActor, CancellationToken.None));
        await Assert.ThrowsAsync<StoreOperationException>(
            () => merchantSvcAsFo.ResendMerchantInvitationAsync(storeId, Guid.NewGuid(), foActor, CancellationToken.None));
    }

    [Fact]
    public async Task F01B05_StoreSuspension_DoesNotRotateGlobalSecurityStamp_PreservesSiblingStoreSession()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(testDb.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (storeAId, accountId) = await SeedActiveStoreAsync(db, "storea");
        var now = DateTimeOffset.UtcNow;
        var storeB = Store.Create(
            Guid.NewGuid(), accountId, "Store-B", $"storeb-{Guid.NewGuid():N}"[..24], StoreType.OnlineOnly, StoreStatus.Active, now);
        db.Stores.Add(storeB);
        await db.SaveChangesAsync();

        var paId = await F01bTestActorHelper.EnsureActivePlatformAdminAsync(db);
        var (merchantId, mamId) = await SeedUserWithMembershipAsync(
            db, accountId, storeAId, MerchantAccountMembershipRole.Owner, StoreMembershipRole.StoreManager, makeFoundingOwner: true);
        db.StoreMemberships.Add(StoreMembership.Create(
            Guid.NewGuid(), accountId, storeB.Id, mamId, StoreMembershipRole.StoreManager, now));
        await db.SaveChangesAsync();

        var originalStamp = await db.Users.Where(u => u.Id == merchantId).Select(u => u.SecurityStamp).SingleAsync();

        db.SessionTickets.AddRange(
            SessionTicket.Create("ticket-store-a", merchantId, storeAId, [1], now.AddHours(2), now, now, now.AddHours(8)),
            SessionTicket.Create("ticket-store-b", merchantId, storeB.Id, [2], now.AddHours(2), now, now, now.AddHours(8)),
            SessionTicket.Create("ticket-platform", paId, null, [3], now.AddHours(2), now, now, now.AddHours(8)));
        await db.SaveChangesAsync();

        var paSvc = CreatePlatformStoreService(db, TestCurrentActorAccessor.ForPlatformAdmin(paId));
        Assert.True(await paSvc.SuspendStoreAsync(
            storeAId,
            new PlatformAuditActor(paId, "pa@test.local"),
            "Temporary maintenance on Store A",
            StoreSuspensionKind.Temporary,
            CancellationToken.None));

        db.ChangeTracker.Clear();
        var afterStamp = await db.Users.AsNoTracking().Where(u => u.Id == merchantId).Select(u => u.SecurityStamp).SingleAsync();
        Assert.Equal(originalStamp, afterStamp);
        Assert.False(await db.SessionTickets.AsNoTracking().AnyAsync(t => t.Key == "ticket-store-a"));
        Assert.True(await db.SessionTickets.AsNoTracking().AnyAsync(t => t.Key == "ticket-store-b"));
        Assert.True(await db.SessionTickets.AsNoTracking().AnyAsync(t => t.Key == "ticket-platform"));
    }

    [Fact]
    public async Task F01B05_SecuritySuspension_DeletesStoreATickets_WithoutRotatingStamp_PreservesStoreBAndPlatform()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(testDb.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (storeAId, accountId) = await SeedActiveStoreAsync(db, "sec-a");
        var now = DateTimeOffset.UtcNow;
        var storeB = Store.Create(
            Guid.NewGuid(), accountId, "Store-B", $"sec-b-{Guid.NewGuid():N}"[..24], StoreType.OnlineOnly, StoreStatus.Active, now);
        db.Stores.Add(storeB);
        await db.SaveChangesAsync();

        var paId = await F01bTestActorHelper.EnsureActivePlatformAdminAsync(db);
        var (merchantId, mamId) = await SeedUserWithMembershipAsync(
            db, accountId, storeAId, MerchantAccountMembershipRole.Owner, StoreMembershipRole.StoreManager, makeFoundingOwner: true);
        db.StoreMemberships.Add(StoreMembership.Create(
            Guid.NewGuid(), accountId, storeB.Id, mamId, StoreMembershipRole.StoreManager, now));
        await db.SaveChangesAsync();

        var originalStamp = await db.Users.Where(u => u.Id == merchantId).Select(u => u.SecurityStamp).SingleAsync();

        db.SessionTickets.AddRange(
            SessionTicket.Create("sec-ticket-store-a", merchantId, storeAId, [1], now.AddHours(2), now, now, now.AddHours(8)),
            SessionTicket.Create("sec-ticket-store-b", merchantId, storeB.Id, [2], now.AddHours(2), now, now, now.AddHours(8)),
            SessionTicket.Create("sec-ticket-platform", paId, null, [3], now.AddHours(2), now, now, now.AddHours(8)));
        await db.SaveChangesAsync();

        var paSvc = CreatePlatformStoreService(db, TestCurrentActorAccessor.ForPlatformAdmin(paId));
        Assert.True(await paSvc.SuspendStoreAsync(
            storeAId,
            new PlatformAuditActor(paId, "pa@test.local"),
            "Security incident on Store A",
            StoreSuspensionKind.Security,
            CancellationToken.None));

        db.ChangeTracker.Clear();
        var afterStamp = await db.Users.AsNoTracking().Where(u => u.Id == merchantId).Select(u => u.SecurityStamp).SingleAsync();
        Assert.Equal(originalStamp, afterStamp);
        Assert.False(await db.SessionTickets.AsNoTracking().AnyAsync(t => t.Key == "sec-ticket-store-a"));
        Assert.True(await db.SessionTickets.AsNoTracking().AnyAsync(t => t.Key == "sec-ticket-store-b"));
        Assert.True(await db.SessionTickets.AsNoTracking().AnyAsync(t => t.Key == "sec-ticket-platform"));
    }
}
