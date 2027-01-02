using RetailFlow.Api.IntegrationTests.Helpers;
using System.Net.Http.Json;
using System.Security.Claims;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using RetailFlow.Api.Merchant;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Notifications;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Notifications;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Notifications;
using RetailFlow.Infrastructure.Persistence;
using RetailFlow.Infrastructure.Stores;

namespace RetailFlow.Api.IntegrationTests;

public sealed class Stage2WorkPackages05To08Tests
{
    private static RetailFlowDbContext CreateDbContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
            .UseSqlServer(connectionString)
            .Options;
        return new RetailFlowDbContext(options);
    }

    private static async Task<(Guid AccountId, Guid StoreId)> SeedAccountAndStoreAsync(
        RetailFlowDbContext db,
        string slug,
        StoreStatus status = StoreStatus.Active,
        MerchantAccountStatus accountStatus = MerchantAccountStatus.Active)
    {
        var now = DateTimeOffset.UtcNow;
        var accountId = Guid.NewGuid();
        var storeId = Guid.NewGuid();

        await using var conn = new SqlConnection(db.Database.GetConnectionString());
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO dbo.MerchantAccounts (Id, Name, Slug, Status, CreatedAtUtc)
            VALUES (@AccountId, @Name, @Slug, @AccountStatus, @Now);
            INSERT INTO dbo.Stores (Id, MerchantAccountId, Name, Slug, StoreType, Status, SuspensionKind, CreatedAtUtc)
            VALUES (@StoreId, @AccountId, @Name, @Slug, 1, @StoreStatus, 0, @Now);
            """;
        cmd.Parameters.AddWithValue("@AccountId", accountId);
        cmd.Parameters.AddWithValue("@StoreId", storeId);
        cmd.Parameters.AddWithValue("@Name", slug);
        cmd.Parameters.AddWithValue("@Slug", slug);
        cmd.Parameters.AddWithValue("@AccountStatus", (byte)accountStatus);
        cmd.Parameters.AddWithValue("@StoreStatus", (byte)status);
        cmd.Parameters.AddWithValue("@Now", now);
        await cmd.ExecuteNonQueryAsync();

        return (accountId, storeId);
    }

    private static async Task<Guid> SeedUserAsync(
        RetailFlowDbContext db,
        Guid? storeId,
        string email,
        IdentityCategory category)
    {
        var userId = Guid.NewGuid();
        var normalized = email.ToUpperInvariant();
        var userName = storeId.HasValue ? $"{storeId.Value:N}:{email}" : email;
        await using var conn = new SqlConnection(db.Database.GetConnectionString());
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO dbo.AspNetUsers (
                Id, StoreId, IdentityCategory, DisplayName, IsActive, CreatedAtUtc,
                MfaEnrollmentStatus, MfaFailedAttempts,
                UserName, NormalizedUserName, Email, NormalizedEmail,
                EmailConfirmed, PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled, AccessFailedCount)
            VALUES (
                @Id, @StoreId, @IdentityCategory, @Email, 1, @Now,
                0, 0,
                @UserName, @NormalizedUserName, @Email, @NormalizedEmail,
                1, 0, 1, 0, 0);
            """;
        cmd.Parameters.AddWithValue("@Id", userId);
        cmd.Parameters.AddWithValue("@StoreId", (object?)storeId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@IdentityCategory", (short)category);
        cmd.Parameters.AddWithValue("@Email", email);
        cmd.Parameters.AddWithValue("@NormalizedEmail", normalized);
        cmd.Parameters.AddWithValue("@UserName", userName);
        cmd.Parameters.AddWithValue("@NormalizedUserName", userName.ToUpperInvariant());
        cmd.Parameters.AddWithValue("@Now", DateTimeOffset.UtcNow);
        await cmd.ExecuteNonQueryAsync();
        return userId;
    }

    private static ClaimsPrincipal CreateUserPrincipal(Guid userId, string role) =>
        new(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(ClaimTypes.Role, role),
                new Claim("mfa_enrolled", "true"),
                new Claim("amr", "mfa")
            ],
            authenticationType: "TestCookie"));

    [Fact]
    public async Task WP0205_DualRoleInvitation_Create_Accept_NonDowngrading_And_DoubleAcceptConflict()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, storeId) = await SeedAccountAndStoreAsync(db, "wp0205-store");
        // ADR-024: FoundingOwner is company-scoped (StoreId = null) and distinct from StoreManager.
        var foUserId = await SeedUserAsync(db, null, "owner@wp0205.test", IdentityCategory.FoundingOwner);
        var now = DateTimeOffset.UtcNow;

        var ownerMembership = MerchantAccountMembership.CreateInitialFoundingOwner(Guid.NewGuid(), accountId, foUserId, now);
        db.MerchantAccountMemberships.Add(ownerMembership);
        await db.SaveChangesAsync();

        var wpAcct = await db.MerchantAccounts.SingleAsync(a => a.Id == accountId);
        wpAcct.DesignateInitialFoundingOwner(ownerMembership);
        await db.SaveChangesAsync();

        var dp = DataProtectionProvider.Create("RetailFlow.Tests");
        var svc = new MerchantAccountInvitationService(db, dp, TimeProvider.System);

        // Runtime creation of legacy (Owner, StoreManager) MUST be rejected (H23).
        var forbidden = await svc.CreateAsync(
            accountId,
            foUserId,
            new CreateMerchantAccountInvitationRequest(
                "legacy@wp0205.test",
                MerchantInvitationScope.Store,
                MerchantAccountMembershipRole.Owner,
                storeId,
                StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.False(forbidden.Succeeded);
        Assert.Equal("ForbiddenLegacyCombination", forbidden.ErrorCode);

        // ADR-024 onboarding sequence: create StoreManager invitation BEFORE candidate StoreManager identity exists.
        const string candidateEmail = "candidate-mgr@wp0205.test";
        var created = await svc.CreateAsync(
            accountId,
            foUserId,
            new CreateMerchantAccountInvitationRequest(
                candidateEmail,
                MerchantInvitationScope.Store,
                MerchantAccountMembershipRole.Member,
                storeId,
                StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.True(created.Succeeded, created.ErrorMessage);

        // Create candidate StoreManager identity during onboarding before accepting.
        var candidateUserId = await SeedUserAsync(db, storeId, candidateEmail, IdentityCategory.StoreManager);

        // Accept creates Member (company) + StoreManager (store).
        var accepted = await svc.AcceptForExistingUserAsync(
            created.Value!.RawToken,
            candidateUserId,
            CancellationToken.None);
        Assert.True(accepted.Succeeded, accepted.ErrorMessage);
        Assert.Equal(MerchantAccountMembershipRole.Member, accepted.Value!.MerchantAccountMembership.Role);
        Assert.Equal(StoreMembershipRole.StoreManager, accepted.Value.StoreMembership!.Role);

        // Double-accept MUST fail with ConcurrencyConflict (409).
        var doubleAccept = await svc.AcceptForExistingUserAsync(
            created.Value.RawToken,
            candidateUserId,
            CancellationToken.None);
        Assert.False(doubleAccept.Succeeded);
        Assert.Equal("ConcurrencyConflict", doubleAccept.ErrorCode);
    }

    [Fact]
    public async Task WP0205_IssuerRevocation_AutoRevokes_PendingInvitations_With_IssuerAuthorityLost()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, storeId) = await SeedAccountAndStoreAsync(db, "wp0205-revoke");
        var ownerId = await SeedUserAsync(db, storeId, "owner@revoke.test", IdentityCategory.StoreManager);
        var adminId = await SeedUserAsync(db, storeId, "admin@revoke.test", IdentityCategory.StoreManager);
        var inviteeId = await SeedUserAsync(db, storeId, "invitee@revoke.test", IdentityCategory.Customer);
        var now = DateTimeOffset.UtcNow;

        var ownerMem = MerchantAccountMembership.CreateInitialFoundingOwner(Guid.NewGuid(), accountId, ownerId, now);
        var adminMem = MerchantAccountMembership.Create(Guid.NewGuid(), accountId, adminId, MerchantAccountMembershipRole.Member, now);
        db.MerchantAccountMemberships.AddRange(ownerMem, adminMem);
        await db.SaveChangesAsync();

        var adminStoreSm = StoreMembership.Create(Guid.NewGuid(), accountId, storeId, adminMem.Id, StoreMembershipRole.StoreManager, now);
        db.StoreMemberships.Add(adminStoreSm);
        await db.SaveChangesAsync();

        // Phase 2.3: Owner invitations require an explicit Founding Owner designation.
        var account = await db.MerchantAccounts.SingleAsync(a => a.Id == accountId);
        account.DesignateInitialFoundingOwner(ownerMem);
        await db.SaveChangesAsync();

        var dp = DataProtectionProvider.Create("RetailFlow.Tests");
        var invSvc = new MerchantAccountInvitationService(db, dp, TimeProvider.System);
        var created = await invSvc.CreateAsync(
            accountId,
            adminId,
            new CreateMerchantAccountInvitationRequest(
                "invitee@revoke.test",
                MerchantInvitationScope.Store,
                MerchantAccountMembershipRole.Member,
                storeId,
                StoreMembershipRole.StoreStaff),
            CancellationToken.None);
        Assert.True(created.Succeeded, $"{created.ErrorCode}: {created.ErrorMessage}");

        var memSvc = new MerchantMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(ownerId));
        var revoked = await memSvc.RevokeAsync(adminMem.Id, ownerId, "RemovedAdmin", CancellationToken.None);
        Assert.True(revoked.Succeeded);

        var invRow = await db.MerchantInvitations.AsNoTracking().SingleAsync(i => i.Id == created.Value!.Invitation.Id);
        Assert.Equal(MerchantInvitationStatus.Revoked, invRow.Status);

        var auditRow = await db.MembershipAuditLogs
            .AsNoTracking()
            .SingleOrDefaultAsync(a => a.Action == "InvitationAutoRevoked" && a.Reason == "IssuerAuthorityLost");
        Assert.NotNull(auditRow);

        var acceptAfter = await invSvc.AcceptForExistingUserAsync(created.Value!.RawToken, inviteeId, CancellationToken.None);
        Assert.False(acceptAfter.Succeeded);
    }

    [Fact]
    public async Task WP0206_Handlers_Enforce_ActiveHierarchy_PlatformAdminDenied_And_CustomerOnlyDenied()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, storeId) = await SeedAccountAndStoreAsync(db, "wp0206-active");
        var (suspendedAccountId, suspendedStoreId) = await SeedAccountAndStoreAsync(db, "wp0206-suspended", StoreStatus.Active, MerchantAccountStatus.Suspended);
        var managerId = await SeedUserAsync(db, storeId, "mgr@wp0206.test", IdentityCategory.StoreManager);
        var staffId = await SeedUserAsync(db, storeId, "staff@wp0206.test", IdentityCategory.StoreStaff);
        var customerId = await SeedUserAsync(db, storeId, "cust@wp0206.test", IdentityCategory.Customer);
        var adminId = await SeedUserAsync(db, null, "platform@wp0206.test", IdentityCategory.PlatformAdmin);
        var now = DateTimeOffset.UtcNow;

        var mgrMem = MerchantAccountMembership.Create(Guid.NewGuid(), accountId, managerId, MerchantAccountMembershipRole.Member, now);
        var mgrStore = StoreMembership.Create(Guid.NewGuid(), accountId, storeId, mgrMem.Id, StoreMembershipRole.StoreManager, now);
        var staffMem = MerchantAccountMembership.Create(Guid.NewGuid(), accountId, staffId, MerchantAccountMembershipRole.Member, now);
        var staffStore = StoreMembership.Create(Guid.NewGuid(), accountId, storeId, staffMem.Id, StoreMembershipRole.StoreStaff, now);
        var suspMem = MerchantAccountMembership.CreateInitialFoundingOwner(Guid.NewGuid(), suspendedAccountId, managerId, now);
        var suspStore = StoreMembership.Create(Guid.NewGuid(), suspendedAccountId, suspendedStoreId, suspMem.Id, StoreMembershipRole.StoreManager, now);
        db.MerchantAccountMemberships.AddRange(mgrMem, staffMem, suspMem);
        db.StoreMemberships.AddRange(mgrStore, staffStore, suspStore);
        await db.SaveChangesAsync();

        var cache = new MerchantAuthorizationCache(db);
        var httpAccessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        var storeHandler = new StoreOperationAuthHandler(cache, httpAccessor);
        var accountHandler = new MerchantAccountAuthHandler(cache, httpAccessor);

        // Manager succeeds StoreManager requirement on Active account.
        var mgrCtx = new AuthorizationHandlerContext(
            [new StoreOperationRequirement(StoreMembershipRole.StoreManager)],
            CreateUserPrincipal(managerId, nameof(AppRole.MerchantOwner)),
            new StoreOperationResource(storeId, accountId, IsReadOnly: false));
        await storeHandler.HandleAsync(mgrCtx);
        Assert.True(mgrCtx.HasSucceeded);

        // Staff fails StoreManager requirement, succeeds StoreStaff requirement.
        var staffMgrCtx = new AuthorizationHandlerContext(
            [new StoreOperationRequirement(StoreMembershipRole.StoreManager)],
            CreateUserPrincipal(staffId, nameof(AppRole.MerchantOwner)),
            new StoreOperationResource(storeId, accountId, IsReadOnly: false));
        await storeHandler.HandleAsync(staffMgrCtx);
        Assert.False(staffMgrCtx.HasSucceeded);

        var staffCtx = new AuthorizationHandlerContext(
            [new StoreOperationRequirement(StoreMembershipRole.StoreStaff)],
            CreateUserPrincipal(staffId, nameof(AppRole.MerchantOwner)),
            new StoreOperationResource(storeId, accountId, IsReadOnly: false));
        await storeHandler.HandleAsync(staffCtx);
        Assert.True(staffCtx.HasSucceeded);

        // Customer-only fails Layer 3.
        var custCtx = new AuthorizationHandlerContext(
            [new StoreOperationRequirement(StoreMembershipRole.StoreStaff)],
            CreateUserPrincipal(customerId, nameof(AppRole.Customer)),
            new StoreOperationResource(storeId, accountId, IsReadOnly: false));
        await storeHandler.HandleAsync(custCtx);
        Assert.False(custCtx.HasSucceeded);

        // PlatformAdmin fails Layer 3.
        var adminCtx = new AuthorizationHandlerContext(
            [new StoreOperationRequirement(StoreMembershipRole.StoreStaff)],
            CreateUserPrincipal(adminId, nameof(AppRole.PlatformAdmin)),
            new StoreOperationResource(storeId, accountId, IsReadOnly: false));
        await storeHandler.HandleAsync(adminCtx);
        Assert.False(adminCtx.HasSucceeded);

        // Suspended MerchantAccount fails both Store and Account handlers.
        var suspStoreCtx = new AuthorizationHandlerContext(
            [new StoreOperationRequirement(StoreMembershipRole.StoreStaff)],
            CreateUserPrincipal(managerId, nameof(AppRole.MerchantOwner)),
            new StoreOperationResource(suspendedStoreId, suspendedAccountId, IsReadOnly: false));
        await storeHandler.HandleAsync(suspStoreCtx);
        Assert.False(suspStoreCtx.HasSucceeded);

        var suspAcctCtx = new AuthorizationHandlerContext(
            [new MerchantAccountOperationRequirement(MerchantAccountMembershipRole.Owner)],
            CreateUserPrincipal(managerId, nameof(AppRole.MerchantOwner)),
            new MerchantAccountResource(suspendedAccountId));
        await accountHandler.HandleAsync(suspAcctCtx);
        Assert.False(suspAcctCtx.HasSucceeded);
    }

    [Fact]
    public async Task WP0207_UserSessionLock_Allows_ConcurrentShared_Locks()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db1 = CreateDbContext(database.TargetConnectionString);
        await using var db2 = CreateDbContext(database.TargetConnectionString);
        await db1.Database.MigrateAsync();

        var userId = Guid.NewGuid();
        await using var tx1 = await db1.Database.BeginTransactionAsync();
        await using var tx2 = await db2.Database.BeginTransactionAsync();

        await UserSessionLockHelper.AcquireSharedTransactionLockAsync(db1, tx1, userId, CancellationToken.None);
        await UserSessionLockHelper.AcquireSharedTransactionLockAsync(db2, tx2, userId, CancellationToken.None);

        await tx1.CommitAsync();
        await tx2.CommitAsync();
    }

    [Fact]
    public async Task WP0208_NotificationOutbox_Filters_By_Active_StoreMemberships()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, storeId) = await SeedAccountAndStoreAsync(db, "wp0208-outbox");
        var activeUserId = await SeedUserAsync(db, storeId, "active@wp0208.test", IdentityCategory.StoreManager);
        var revokedUserId = await SeedUserAsync(db, storeId, "revoked@wp0208.test", IdentityCategory.StoreManager);
        var now = DateTimeOffset.UtcNow;

        var activeParent = MerchantAccountMembership.CreateInitialFoundingOwner(Guid.NewGuid(), accountId, activeUserId, now);
        var activeStore = StoreMembership.Create(Guid.NewGuid(), accountId, storeId, activeParent.Id, StoreMembershipRole.StoreManager, now);
        var revokedParent = MerchantAccountMembership.Create(Guid.NewGuid(), accountId, revokedUserId, MerchantAccountMembershipRole.Member, now);
        var revokedStore = StoreMembership.Create(Guid.NewGuid(), accountId, storeId, revokedParent.Id, StoreMembershipRole.StoreStaff, now);
        revokedStore.Revoke("TestRevoked", now);
        db.MerchantAccountMemberships.AddRange(activeParent, revokedParent);
        db.StoreMemberships.AddRange(activeStore, revokedStore);

        var outboxMsg = MerchantNotificationOutboxMessage.CreatePending(
            Guid.NewGuid(),
            storeId,
            MerchantNotificationEventType.NewOrderPlaced,
            aggregateType: "Order",
            aggregateId: Guid.NewGuid(),
            payloadJson: "{}",
            deduplicationKey: "wp0208-dedup-1",
            nowUtc: now);
        db.MerchantNotificationOutboxMessages.Add(outboxMsg);
        await db.SaveChangesAsync();

        var services = new ServiceCollection();
        services.AddDbContext<RetailFlowDbContext>(o => o.UseSqlServer(database.TargetConnectionString));
        await using var sp = services.BuildServiceProvider();

        var processor = new MerchantNotificationOutboxProcessor(
            sp.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new MerchantNotificationOutboxOptions { BatchSize = 10, LeaseSeconds = 30, MaxAttempts = 3 }),
            NullLogger<MerchantNotificationOutboxProcessor>.Instance);

        var processed = await processor.ProcessDueBatchAsync(CancellationToken.None);
        Assert.Equal(1, processed);

        var recipientIds = await db.MerchantNotifications
            .AsNoTracking()
            .Where(n => n.StoreId == storeId)
            .Select(n => n.RecipientUserId)
            .ToListAsync();

        Assert.Single(recipientIds);
        Assert.Equal(activeUserId, recipientIds[0]);
    }

    [Fact]
    public async Task WP0205_Accept_Rejects_EmailMismatch_And_Revoke_Enforces_IssuerAuthority()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, storeId) = await SeedAccountAndStoreAsync(db, "wp0205-sec");
        var ownerId = await SeedUserAsync(db, storeId, "owner@sec.test", IdentityCategory.StoreManager);
        var adminId = await SeedUserAsync(db, storeId, "admin@sec.test", IdentityCategory.StoreManager);
        var wrongUserId = await SeedUserAsync(db, storeId, "wrong@sec.test", IdentityCategory.Customer);
        var outsiderId = await SeedUserAsync(db, storeId, "outsider@sec.test", IdentityCategory.Customer);
        var now = DateTimeOffset.UtcNow;

        var ownerMem = MerchantAccountMembership.CreateInitialFoundingOwner(Guid.NewGuid(), accountId, ownerId, now);
        var adminMem = MerchantAccountMembership.Create(Guid.NewGuid(), accountId, adminId, MerchantAccountMembershipRole.Admin, now);
        db.MerchantAccountMemberships.AddRange(ownerMem, adminMem);
        await db.SaveChangesAsync();

        // Phase 2.3: Owner invitations require an explicit Founding Owner designation.
        var account = await db.MerchantAccounts.SingleAsync(a => a.Id == accountId);
        account.DesignateInitialFoundingOwner(ownerMem);
        await db.SaveChangesAsync();

        var dp = DataProtectionProvider.Create("RetailFlow.Tests");
        var svc = new MerchantAccountInvitationService(db, dp, TimeProvider.System);

        // F01B-09: Additional Owner invitations are permanently disabled (AdditionalOwnerDisabled).
        var blockedOwnerInvite = await svc.CreateAsync(
            accountId,
            ownerId,
            new CreateMerchantAccountInvitationRequest(
                "intended@sec.test",
                MerchantInvitationScope.Account,
                MerchantAccountMembershipRole.Owner),
            CancellationToken.None);
        Assert.False(blockedOwnerInvite.Succeeded);
        Assert.Equal("AdditionalOwnerDisabled", blockedOwnerInvite.ErrorCode);

        // Migrate email-mismatch and revoke-authority assertions to a valid StoreScoped (Member, StoreManager) invitation.
        var ownerInvite = await svc.CreateAsync(
            accountId,
            ownerId,
            new CreateMerchantAccountInvitationRequest(
                "intended@sec.test",
                MerchantInvitationScope.Store,
                MerchantAccountMembershipRole.Member,
                storeId,
                StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.True(ownerInvite.Succeeded, ownerInvite.ErrorMessage);

        // Wrong email user MUST NOT be able to accept another user's invitation token.
        var mismatch = await svc.AcceptForExistingUserAsync(ownerInvite.Value!.RawToken, wrongUserId, CancellationToken.None);
        Assert.False(mismatch.Succeeded);
        Assert.Equal("EmailMismatch", mismatch.ErrorCode);

        // Outsider MUST NOT be able to revoke.
        var outsiderRevoke = await svc.RevokeAsync(accountId, ownerInvite.Value.Invitation.Id, outsiderId, CancellationToken.None);
        Assert.False(outsiderRevoke.Succeeded);
        Assert.Equal("Forbidden", outsiderRevoke.ErrorCode);

        // Admin MUST NOT be able to revoke a StoreManager invitation.
        var adminRevokeOwner = await svc.RevokeAsync(accountId, ownerInvite.Value.Invitation.Id, adminId, CancellationToken.None);
        Assert.False(adminRevokeOwner.Succeeded);
        Assert.Equal(MerchantGovernanceErrors.FoundingOwnerRequired, adminRevokeOwner.ErrorCode);

        // Owner CAN revoke.
        var ownerRevoke = await svc.RevokeAsync(accountId, ownerInvite.Value.Invitation.Id, ownerId, CancellationToken.None);
        Assert.True(ownerRevoke.Succeeded);
        Assert.Equal(MerchantInvitationStatus.Revoked, ownerRevoke.Value!.Status);
    }
}

public sealed class Stage2MerchantAccountHttpTests : IClassFixture<CatalogSqlTestFixture>
{
    private readonly CatalogSqlTestFixture _fixture;

    public Stage2MerchantAccountHttpTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task A001_To_A006_And_StoreStaff_Tightening_Work_EndToEnd_Over_Http()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var password = "TestPassword!123";
        var ownerAEmail = $"owner-a-{suffix}@example.com";
        var staffAEmail = $"staff-a-{suffix}@example.com";
        var ownerBEmail = $"owner-b-{suffix}@example.com";

        var storeA = Store.Create(Guid.NewGuid(), $"Stage2 A {suffix}", $"stage2-a-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var storeB = Store.Create(Guid.NewGuid(), $"Stage2 B {suffix}", $"stage2-b-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var jod = RetailFlow.Domain.Currencies.Currency.Create("JOD", "400", 3);
        var settingsA = StoreSettings.Create(Guid.NewGuid(), storeA, jod, "Asia/Amman", true, false);
        var settingsB = StoreSettings.Create(Guid.NewGuid(), storeB, jod, "Asia/Amman", true, false);

        await using (var seedDb = _fixture.CreateDbContext())
        {
            seedDb.Stores.AddRange(storeA, storeB);
            seedDb.StoreSettings.AddRange(settingsA, settingsB);
            await seedDb.SaveChangesAsync();
        }

        Guid accountAId, accountBId, ownerBMembershipId;

        await using (var scope = _fixture.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
            var userManager = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<RetailFlowIdentityUser>>();
            var roleManager = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.RoleManager<RetailFlowIdentityRole>>();

            if (!await roleManager.RoleExistsAsync(IdentityRoleNames.MerchantOwner))
            {
                await roleManager.CreateAsync(new RetailFlowIdentityRole
                {
                    Id = RetailFlowIdentityRole.MerchantOwnerRoleId,
                    Name = IdentityRoleNames.MerchantOwner,
                    NormalizedName = IdentityRoleNames.MerchantOwner.ToUpperInvariant()
                });
            }

            accountAId = (await db.Stores.AsNoTracking().SingleAsync(s => s.Id == storeA.Id)).MerchantAccountId;
            accountBId = (await db.Stores.AsNoTracking().SingleAsync(s => s.Id == storeB.Id)).MerchantAccountId;

            var now = DateTimeOffset.UtcNow;

            scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeA.Id));
            var ownerA = new RetailFlowIdentityUser
            {
                Id = Guid.NewGuid(),
                StoreId = storeA.Id,
                IdentityCategory = IdentityCategory.StoreManager,
                UserName = Guid.NewGuid().ToString("N"),
                Email = ownerAEmail,
                DisplayName = "Owner A",
                EmailConfirmed = true,
                IsActive = true,
                CreatedAtUtc = now
            };
            Assert.True((await userManager.CreateAsync(ownerA, password)).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(ownerA, IdentityRoleNames.MerchantOwner)).Succeeded);

            var staffA = new RetailFlowIdentityUser
            {
                Id = Guid.NewGuid(),
                StoreId = storeA.Id,
                IdentityCategory = IdentityCategory.StoreStaff,
                UserName = Guid.NewGuid().ToString("N"),
                Email = staffAEmail,
                DisplayName = "Staff A",
                EmailConfirmed = true,
                IsActive = true,
                CreatedAtUtc = now
            };
            Assert.True((await userManager.CreateAsync(staffA, password)).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(staffA, IdentityRoleNames.MerchantOwner)).Succeeded);

            scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeB.Id));
            var ownerB = new RetailFlowIdentityUser
            {
                Id = Guid.NewGuid(),
                StoreId = storeB.Id,
                IdentityCategory = IdentityCategory.StoreManager,
                UserName = Guid.NewGuid().ToString("N"),
                Email = ownerBEmail,
                DisplayName = "Owner B",
                EmailConfirmed = true,
                IsActive = true,
                CreatedAtUtc = now
            };
            Assert.True((await userManager.CreateAsync(ownerB, password)).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(ownerB, IdentityRoleNames.MerchantOwner)).Succeeded);

            var ownerAMem = MerchantAccountMembership.CreateInitialFoundingOwner(Guid.NewGuid(), accountAId, ownerA.Id, now);
            var staffAMem = MerchantAccountMembership.Create(Guid.NewGuid(), accountAId, staffA.Id, MerchantAccountMembershipRole.Member, now);
            var ownerBMem = MerchantAccountMembership.CreateInitialFoundingOwner(Guid.NewGuid(), accountBId, ownerB.Id, now);
            ownerBMembershipId = ownerBMem.Id;

            db.MerchantAccountMemberships.AddRange(ownerAMem, staffAMem, ownerBMem);
            db.StoreMemberships.AddRange(
                StoreMembership.Create(Guid.NewGuid(), accountAId, storeA.Id, ownerAMem.Id, StoreMembershipRole.StoreManager, now),
                StoreMembership.Create(Guid.NewGuid(), accountAId, storeA.Id, staffAMem.Id, StoreMembershipRole.StoreStaff, now),
                StoreMembership.Create(Guid.NewGuid(), accountBId, storeB.Id, ownerBMem.Id, StoreMembershipRole.StoreManager, now));
            await db.SaveChangesAsync();
        }

        using var ownerAClient = _fixture.CreateHttpsClient();
        ownerAClient.DefaultRequestHeaders.Add("X-CSRF", "1");
        using var ownerALogin = await ownerAClient.PostAsJsonAsync(
            $"/api/stores/{storeA.Slug}/merchant/auth/login",
            new LoginCommand(ownerAEmail, password));
        Assert.Equal(System.Net.HttpStatusCode.OK, ownerALogin.StatusCode);

        // A-001: Owner A can list Account A memberships (previously 401 due to null IdentityLookupScope!).
        using var listMemberships = await ownerAClient.GetAsync($"/api/merchant-accounts/{accountAId}/memberships");
        Assert.Equal(System.Net.HttpStatusCode.OK, listMemberships.StatusCode);

        // A-002: Owner A can list Account A invitations.
        using var listInvitations = await ownerAClient.GetAsync($"/api/merchant-accounts/{accountAId}/invitations");
        Assert.Equal(System.Net.HttpStatusCode.OK, listInvitations.StatusCode);

        // Cross-account access MUST return 403 Forbidden.
        using var foreignAccount = await ownerAClient.GetAsync($"/api/merchant-accounts/{accountBId}/memberships");
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, foreignAccount.StatusCode);

        // A-006 IDOR guard: Owner A passing Account B's membershipId under Account A route MUST return 404 NotFound.
        using var crossAccountRevoke = await ownerAClient.PostAsJsonAsync(
            $"/api/merchant-accounts/{accountAId}/memberships/{ownerBMembershipId}/revoke",
            new MerchantAccountEndpoints.AccountStepUpHttpRequest("123456", "idor-test"));
        Assert.Equal(System.Net.HttpStatusCode.NotFound, crossAccountRevoke.StatusCode);

        // StoreStaff tightening: Staff A can hit /orders (200) but MUST get 403 on M-011..015 Customers, M-050 collect-payment, M-067 export, M-078 refund-cod.
        using var staffAClient = _fixture.CreateHttpsClient();
        staffAClient.DefaultRequestHeaders.Add("X-CSRF", "1");
        using var staffALogin = await staffAClient.PostAsJsonAsync(
            $"/api/stores/{storeA.Slug}/merchant/auth/login",
            new LoginCommand(staffAEmail, password));
        Assert.Equal(System.Net.HttpStatusCode.OK, staffALogin.StatusCode);

        using var staffOrders = await staffAClient.GetAsync($"/api/stores/{storeA.Slug}/merchant/orders");
        Assert.Equal(System.Net.HttpStatusCode.OK, staffOrders.StatusCode);

        using var staffCustomers = await staffAClient.GetAsync($"/api/stores/{storeA.Slug}/merchant/customers");
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, staffCustomers.StatusCode);

        using var staffCustomersCount = await staffAClient.GetAsync($"/api/stores/{storeA.Slug}/merchant/customers/count");
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, staffCustomersCount.StatusCode);

        using var staffExport = await staffAClient.PostAsJsonAsync($"/api/stores/{storeA.Slug}/merchant/products/export", new { });
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, staffExport.StatusCode);

        using var staffCollect = await staffAClient.PostAsJsonAsync(
            $"/api/stores/{storeA.Slug}/merchant/orders/{Guid.NewGuid()}/collect-payment",
            new { });
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, staffCollect.StatusCode);

        using var staffRefund = await staffAClient.PostAsJsonAsync(
            $"/api/stores/{storeA.Slug}/merchant/returns/{Guid.NewGuid()}/refund-cod",
            new { });
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, staffRefund.StatusCode);
    }
}
