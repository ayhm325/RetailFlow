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
/// Isolated SQL Server integration tests for PlatformAdmin MerchantAccount lifecycle &amp;
/// Founding Owner governance (create with default name, list/detail with stores, initial
/// designation, atomic replace, suspend/reactivate preserving memberships &amp; users).
/// </summary>
public sealed class PlatformMerchantAccountGovernanceTests
{
    private static RetailFlowDbContext CreateDbContext(string connectionString) =>
        new(new DbContextOptionsBuilder<RetailFlowDbContext>()
            .UseSqlServer(connectionString)
            .Options);

    private static async Task<Guid> SeedPlatformAdminAsync(RetailFlowDbContext db, string email)
    {
        var role = await db.Roles.FirstOrDefaultAsync(r => r.NormalizedName == IdentityRoleNames.PlatformAdmin.ToUpperInvariant());
        if (role is null)
        {
            role = new RetailFlowIdentityRole
            {
                Id = Guid.NewGuid(),
                Name = IdentityRoleNames.PlatformAdmin,
                NormalizedName = IdentityRoleNames.PlatformAdmin.ToUpperInvariant()
            };
            db.Roles.Add(role);
        }

        var adminId = Guid.NewGuid();
        db.Users.Add(new RetailFlowIdentityUser
        {
            Id = adminId,
            UserName = adminId.ToString("N"),
            NormalizedUserName = adminId.ToString("N").ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            DisplayName = "Platform Admin",
            StoreId = null,
            IdentityCategory = IdentityCategory.PlatformAdmin,
            IsActive = true,
            EmailConfirmed = true,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = DateTimeOffset.UtcNow
        });
        db.UserRoles.Add(new Microsoft.AspNetCore.Identity.IdentityUserRole<Guid>
        {
            UserId = adminId,
            RoleId = role.Id
        });
        await db.SaveChangesAsync();
        return adminId;
    }

    private static async Task<Guid> SeedUserAsync(
        RetailFlowDbContext db,
        Guid? storeId,
        string email,
        IdentityCategory category)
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

    private static PlatformMerchantAccountService CreateService(
        RetailFlowDbContext db,
        ICurrentActorAccessor? actorAccessor,
        RecordingAuditLogService audit,
        IAuthService? authService = null) =>
        new(
            db,
            audit,
            new MerchantMembershipService(db, TimeProvider.System, actorAccessor),
            TimeProvider.System,
            actorAccessor,
            dataProtectionProvider: null,
            authService: authService ?? StubPlatformAuthService.Create());

    [Fact]
    public async Task Create_DefaultName_AtomicFoundingOwner_ListAndDetailWithStores_Succeeds()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var adminId = await SeedPlatformAdminAsync(db, "admin@pma.test");
        var foUserId = await SeedUserAsync(db, storeId: null, "fo@pma.test", IdentityCategory.FoundingOwner);
        var audit = new RecordingAuditLogService();
        var svc = CreateService(db, TestCurrentActorAccessor.ForPlatformAdmin(adminId), audit);
        var actor = new PlatformAuditActor(adminId, "admin@pma.test", "corr-1", "127.0.0.1");

        // Create with null Name -> generates default Company-XXXXXX name and designates initial FO atomically.
        var created = await svc.CreateAsync(
            new CreatePlatformMerchantAccountCommand(Name: null, FoundingOwnerUserId: foUserId, Reason: "New company onboarding", TwoFactorCode: "123456"),
            actor,
            CancellationToken.None);

        Assert.True(created.Succeeded, created.ErrorMessage);
        Assert.StartsWith("Company-", created.Value!.Name, StringComparison.Ordinal);
        Assert.Equal(MerchantAccountStatus.Active, created.Value.Status);
        Assert.NotNull(created.Value.FoundingOwnerMembershipId);
        Assert.Equal(foUserId, created.Value.FoundingOwner!.UserId);

        // Add two stores (Active + PendingApproval) and verify List/Detail include accurate counts & stores.
        var accountId = created.Value.Id;
        var now = DateTimeOffset.UtcNow;
        var currency = await db.Currencies.FirstAsync(c => c.Code == "JOD");
        var s1 = Store.Create(Guid.NewGuid(), accountId, "Electronics", "pma-elec", StoreType.OnlineOnly, StoreStatus.Active, now);
        var s2 = Store.Create(Guid.NewGuid(), accountId, "Clothing", "pma-cloth", StoreType.OnlineOnly, StoreStatus.PendingApproval, now);
        db.Stores.AddRange(s1, s2);
        db.StoreSettings.AddRange(
            StoreSettings.Create(Guid.NewGuid(), s1, currency, "Asia/Amman", true, false),
            StoreSettings.Create(Guid.NewGuid(), s2, currency, "Asia/Amman", true, false));
        await db.SaveChangesAsync();

        var list = await svc.ListAsync(CancellationToken.None);
        var summary = Assert.Single(list, x => x.Id == accountId);
        Assert.Equal(2, summary.StoreCount);
        Assert.Equal(1, summary.ActiveStoreCount);
        Assert.Equal(1, summary.PendingStoreCount);
        Assert.Equal(0, summary.SuspendedStoreCount);

        var detail = await svc.GetByIdAsync(accountId, CancellationToken.None);
        Assert.NotNull(detail);
        Assert.Equal(2, detail!.Stores.Count);
        Assert.Contains(audit.Commands, c => c.Action == "MerchantAccountCreated");
    }

    [Fact]
    public async Task DesignateAndReplaceFoundingOwner_EnforcesInvariants_And_RejectsNonPlatformAdmin()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var adminId = await SeedPlatformAdminAsync(db, "admin@replace.test");
        var owner1UserId = await SeedUserAsync(db, null, "o1@replace.test", IdentityCategory.FoundingOwner);
        var owner2UserId = await SeedUserAsync(db, null, "o2@replace.test", IdentityCategory.FoundingOwner);
        var memberUserId = await SeedUserAsync(db, null, "mem@replace.test", IdentityCategory.FoundingOwner);
        var audit = new RecordingAuditLogService();
        var adminActor = new PlatformAuditActor(adminId, "admin@replace.test", "corr-2", "127.0.0.1");

        var adminSvc = CreateService(db, TestCurrentActorAccessor.ForPlatformAdmin(adminId), audit);
        var created = await adminSvc.CreateAsync(new CreatePlatformMerchantAccountCommand("Acme Co", null, "Initial shell"), adminActor, CancellationToken.None);
        Assert.True(created.Succeeded, created.ErrorMessage);
        var accountId = created.Value!.Id;
        Assert.Null(created.Value.FoundingOwnerMembershipId);

        IMerchantMembershipSystemProvisioning prov = new MerchantMembershipService(db, TimeProvider.System);
        var o1 = MerchantAccountMembership.CreateInitialFoundingOwner(Guid.NewGuid(), accountId, owner1UserId, DateTimeOffset.UtcNow);
        db.MerchantAccountMemberships.Add(o1);
        await db.SaveChangesAsync();
        var o2 = (await prov.CreateForSystemProvisioningAsync(accountId, owner2UserId, MerchantAccountMembershipRole.Admin, adminId, "Seed", CancellationToken.None)).Value!;
        var mem = (await prov.CreateForSystemProvisioningAsync(accountId, memberUserId, MerchantAccountMembershipRole.Member, adminId, "Seed", CancellationToken.None)).Value!;

        // Non-PlatformAdmin interactive user MUST be rejected with Forbidden.
        var merchantSvc = CreateService(db, TestCurrentActorAccessor.ForUser(owner1UserId), audit);
        var nonAdminResult = await merchantSvc.DesignateInitialFoundingOwnerAsync(
            accountId, o1.Id, "Unauthorized attempt", new PlatformAuditActor(owner1UserId, "o1@replace.test", "c", "127.0.0.1"), CancellationToken.None, "123456");
        Assert.False(nonAdminResult.Succeeded);
        Assert.Equal("Forbidden", nonAdminResult.ErrorCode);

        // Fresh MFA failure MUST reject before mutating state.
        var badMfaResult = await adminSvc.DesignateInitialFoundingOwnerAsync(accountId, o1.Id, "Missing TOTP", adminActor, CancellationToken.None, null);
        Assert.False(badMfaResult.Succeeded);
        Assert.Equal("InvalidTotpCode", badMfaResult.ErrorCode);

        // Designate initial FO succeeds; duplicate designation fails closed.
        var designated = await adminSvc.DesignateInitialFoundingOwnerAsync(accountId, o1.Id, "Initial owner approved", adminActor, CancellationToken.None, "123456");
        Assert.True(designated.Succeeded, designated.ErrorMessage);
        Assert.Equal(o1.Id, designated.Value!.FoundingOwnerMembershipId);

        var dup = await adminSvc.DesignateInitialFoundingOwnerAsync(accountId, o2.Id, "Second attempt", adminActor, CancellationToken.None, "123456");
        Assert.False(dup.Succeeded);

        // Replace rejects stale expectedPreviousMembershipId.
        var stale = await adminSvc.ReplaceFoundingOwnerAsync(accountId, Guid.NewGuid(), o2.Id, "Stale previous id", adminActor, CancellationToken.None, "123456");
        Assert.False(stale.Succeeded);

        // Valid 4-boundary atomic replace succeeds (o1 revoked, o2 promoted & designated) and records audit.
        var replaced = await adminSvc.ReplaceFoundingOwnerAsync(accountId, o1.Id, o2.Id, "Ownership transition", adminActor, CancellationToken.None, "123456");
        Assert.True(replaced.Succeeded, replaced.ErrorMessage);
        Assert.Equal(o2.Id, replaced.Value!.FoundingOwnerMembershipId);
        Assert.Contains(audit.Commands, c => c.Action == "FoundingOwnerDesignated");
        Assert.Contains(audit.Commands, c => c.Action == "FoundingOwnerReplaced");

        await using var verify = CreateDbContext(database.TargetConnectionString);
        Assert.Equal(MembershipStatus.Revoked, (await verify.MerchantAccountMemberships.AsNoTracking().SingleAsync(m => m.Id == o1.Id)).Status);
        var promoted = await verify.MerchantAccountMemberships.AsNoTracking().SingleAsync(m => m.Id == o2.Id);
        Assert.Equal(MerchantAccountMembershipRole.Owner, promoted.Role);
        Assert.Equal(MembershipStatus.Active, promoted.Status);
        Assert.Equal(MembershipStatus.Active, (await verify.MerchantAccountMemberships.AsNoTracking().SingleAsync(m => m.Id == mem.Id)).Status);
    }

    [Fact]
    public async Task SuspendAndReactivateAccount_PreservesMembershipsAndUsers_And_IsolatesSiblings()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var adminId = await SeedPlatformAdminAsync(db, "admin@susp.test");
        var fo1UserId = await SeedUserAsync(db, null, "fo1@susp.test", IdentityCategory.FoundingOwner);
        var fo2UserId = await SeedUserAsync(db, null, "fo2@susp.test", IdentityCategory.FoundingOwner);
        var audit = new RecordingAuditLogService();
        var adminActor = new PlatformAuditActor(adminId, "admin@susp.test", "corr-3", "127.0.0.1");
        var svc = CreateService(db, TestCurrentActorAccessor.ForPlatformAdmin(adminId), audit);

        var a1 = (await svc.CreateAsync(new CreatePlatformMerchantAccountCommand("Co One", fo1UserId, "Seed", TwoFactorCode: "123456"), adminActor, CancellationToken.None)).Value!;
        var a2 = (await svc.CreateAsync(new CreatePlatformMerchantAccountCommand("Co Two", fo2UserId, "Seed", TwoFactorCode: "123456"), adminActor, CancellationToken.None)).Value!;

        var suspended = await svc.SuspendAsync(a1.Id, "Compliance review", adminActor, CancellationToken.None);
        Assert.True(suspended.Succeeded, suspended.ErrorMessage);
        Assert.Equal(MerchantAccountStatus.Suspended, suspended.Value!.Status);

        // Memberships & user accounts remain intact, and sibling account remains Active.
        await using (var verify = CreateDbContext(database.TargetConnectionString))
        {
            Assert.Equal(MembershipStatus.Active, (await verify.MerchantAccountMemberships.AsNoTracking().SingleAsync(m => m.Id == a1.FoundingOwnerMembershipId!.Value)).Status);
            Assert.True((await verify.Users.AsNoTracking().SingleAsync(u => u.Id == fo1UserId)).IsActive);
            Assert.Equal(MerchantAccountStatus.Active, (await verify.MerchantAccounts.AsNoTracking().SingleAsync(a => a.Id == a2.Id)).Status);
        }

        // Reactivate restores Active status.
        var reactivated = await svc.ReactivateAsync(a1.Id, "Review completed", adminActor, CancellationToken.None);
        Assert.True(reactivated.Succeeded, reactivated.ErrorMessage);
        Assert.Equal(MerchantAccountStatus.Active, reactivated.Value!.Status);
        Assert.Contains(audit.Commands, c => c.Action == "MerchantAccountSuspended");
        Assert.Contains(audit.Commands, c => c.Action == "MerchantAccountReactivated");
    }

    [Fact]
    public async Task CreateWithFoundingOwnerEmail_AssignsExistingUser_Or_CreatesAccountScopedInvitation()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var adminId = await SeedPlatformAdminAsync(db, "admin@emailfo.test");
        var existingUserId = await SeedUserAsync(db, null, "existing@emailfo.test", IdentityCategory.FoundingOwner);
        var audit = new RecordingAuditLogService();
        var adminActor = new PlatformAuditActor(adminId, "admin@emailfo.test", "corr-4", "127.0.0.1");
        var svc = CreateService(db, TestCurrentActorAccessor.ForPlatformAdmin(adminId), audit);

        // 1. Existing user assigned directly via FoundingOwnerUserId -> creates membership + designates FO immediately.
        var existingResult = await svc.CreateAsync(
            new CreatePlatformMerchantAccountCommand(Name: null, FoundingOwnerUserId: existingUserId, Reason: "Existing user id", TwoFactorCode: "123456"),
            adminActor,
            CancellationToken.None);
        Assert.True(existingResult.Succeeded, existingResult.ErrorMessage);
        Assert.NotNull(existingResult.Value!.FoundingOwnerMembershipId);
        Assert.Equal(existingUserId, existingResult.Value.FoundingOwner!.UserId);
        Assert.Null(existingResult.Value.PendingFoundingOwnerInvitationId);

        // 2. Non-existing user email -> creates account-scoped pending Owner invitation (StoreId == NULL).
        var newEmailResult = await svc.CreateAsync(
            new CreatePlatformMerchantAccountCommand(Name: null, FoundingOwnerUserId: null, Reason: "New owner email", FoundingOwnerEmail: "brandnew@emailfo.test", TwoFactorCode: "123456"),
            adminActor,
            CancellationToken.None);
        Assert.True(newEmailResult.Succeeded, newEmailResult.ErrorMessage);
        Assert.Null(newEmailResult.Value!.FoundingOwnerMembershipId);
        Assert.NotNull(newEmailResult.Value.PendingFoundingOwnerInvitationId);

        await using var verify = CreateDbContext(database.TargetConnectionString);
        var inv = await verify.MerchantInvitations.AsNoTracking()
            .SingleAsync(i => i.Id == newEmailResult.Value.PendingFoundingOwnerInvitationId!.Value);
        Assert.Null(inv.StoreId);
        Assert.Equal(MerchantInvitationScope.Account, inv.InvitationScope);
        Assert.Equal(newEmailResult.Value.Id, inv.TargetMerchantAccountId);
        Assert.Equal(MerchantAccountMembershipRole.Owner, inv.MerchantAccountRole);
        Assert.Equal(MerchantInvitationStatus.Pending, inv.Status);

        // Verify EmailOutboxMessage was atomically enqueued with StoreId == null.
        var outbox = await verify.EmailOutboxMessages.AsNoTracking()
            .SingleAsync(o => o.UserId == inv.Id && o.Purpose == EmailCooldownPurpose.MerchantInvitation);
        Assert.Null(outbox.StoreId);
        Assert.Equal(EmailOutboxStatus.Pending, outbox.Status);
    }

    public class StubPlatformAuthService : System.Reflection.DispatchProxy
    {
        public static IAuthService Create() => Create<IAuthService, StubPlatformAuthService>();

        protected override object? Invoke(System.Reflection.MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name == nameof(IAuthService.VerifyFreshTotpForPlatformOperationAsync))
            {
                var code = args?.Length > 1 ? args[1] as string : null;
                return Task.FromResult(code == "123456"
                    ? FreshTotpVerificationStatus.Succeeded
                    : FreshTotpVerificationStatus.InvalidCode);
            }

            throw new NotSupportedException($"Unexpected IAuthService call in test stub: {targetMethod?.Name}");
        }
    }

    private sealed class RecordingAuditLogService : IPlatformAuditLogService
    {
        public List<RecordPlatformAuditLogCommand> Commands { get; } = new();

        public Task RecordAsync(RecordPlatformAuditLogCommand command, CancellationToken cancellationToken)
        {
            Commands.Add(command);
            return Task.CompletedTask;
        }

        public Task<PagedPlatformAuditLogsDto> ListAsync(PlatformAuditLogQuery query, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<byte[]> ExportCsvAsync(PlatformAuditLogQuery query, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
