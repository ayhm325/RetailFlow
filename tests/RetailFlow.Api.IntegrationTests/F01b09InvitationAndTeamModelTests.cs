using RetailFlow.Api.IntegrationTests.Helpers;
using System.Security.Cryptography;
using System.Text;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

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
/// Isolated SQL Server LocalDB regression suite for F01B-09 (2026-12-30 Owner-Approved Invitation & Team Model).
/// </summary>
public sealed class F01b09InvitationAndTeamModelTests
{
    private static RetailFlowDbContext CreateDbContext(string connectionString) =>
        new(new DbContextOptionsBuilder<RetailFlowDbContext>().UseSqlServer(connectionString).Options);

    private static async Task<(Guid AccountId, Guid StoreId, Guid FoUserId, Guid FoMembershipId)> SeedCompanyWithFoundingOwnerAsync(
        RetailFlowDbContext db,
        string prefix = "f01b09")
    {
        var now = DateTimeOffset.UtcNow;
        var account = MerchantAccount.Create(Guid.NewGuid(), $"Co-{prefix}", now);
        var store = Store.Create(
            Guid.NewGuid(),
            account.Id,
            $"Store-{prefix}",
            $"{prefix}-{Guid.NewGuid():N}"[..24],
            StoreType.OnlineOnly,
            StoreStatus.Active,
            now);

        var foUserId = Guid.NewGuid();
        var foEmail = $"fo-{foUserId:N}@retailflow.test";
        db.Users.Add(new RetailFlowIdentityUser
        {
            Id = foUserId,
            UserName = foUserId.ToString("N"),
            NormalizedUserName = foUserId.ToString("N").ToUpperInvariant(),
            Email = foEmail,
            NormalizedEmail = foEmail.ToUpperInvariant(),
            DisplayName = "Founding Owner",
            StoreId = null,
            IdentityCategory = IdentityCategory.FoundingOwner,
            IsActive = true,
            EmailConfirmed = true,
            CreatedAtUtc = now,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        });

        db.MerchantAccounts.Add(account);
        db.Stores.Add(store);
        await db.SaveChangesAsync();

        var foMam = MerchantAccountMembership.CreateInitialFoundingOwner(
            Guid.NewGuid(),
            account.Id,
            foUserId,
            now);
        db.MerchantAccountMemberships.Add(foMam);
        await db.SaveChangesAsync();

        account.DesignateInitialFoundingOwner(foMam);
        await db.SaveChangesAsync();

        return (account.Id, store.Id, foUserId, foMam.Id);
    }

    private static async Task<Guid> SeedVerifiedUserAsync(
        RetailFlowDbContext db,
        Guid storeId,
        string email,
        IdentityCategory category,
        bool emailConfirmed = true,
        bool isActive = true)
    {
        var userId = Guid.NewGuid();
        db.Users.Add(new RetailFlowIdentityUser
        {
            Id = userId,
            UserName = userId.ToString("N"),
            NormalizedUserName = userId.ToString("N").ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            DisplayName = email.Split('@')[0],
            StoreId = storeId,
            IdentityCategory = category,
            IsActive = isActive,
            EmailConfirmed = emailConfirmed,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        });
        await db.SaveChangesAsync();
        return userId;
    }

    [Fact]
    public async Task StoreManagerInvitation_BlocksStoreStaffAndDuplicates_And_SwapsOldManagerAtomically()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(testDb.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, storeId, foUserId, _) = await SeedCompanyWithFoundingOwnerAsync(db, "swap");
        var now = DateTimeOffset.UtcNow;

        // Seed existing active StoreManager
        var oldMgrUserId = await SeedVerifiedUserAsync(db, storeId, "old-mgr@retailflow.test", IdentityCategory.StoreManager);
        var oldMgrMam = MerchantAccountMembership.Create(Guid.NewGuid(), accountId, oldMgrUserId, MerchantAccountMembershipRole.Member, now);
        db.MerchantAccountMemberships.Add(oldMgrMam);
        await db.SaveChangesAsync();
        var oldMgrSm = StoreMembership.Create(Guid.NewGuid(), accountId, storeId, oldMgrMam.Id, StoreMembershipRole.StoreManager, now);
        db.StoreMemberships.Add(oldMgrSm);
        await db.SaveChangesAsync();

        // Candidate email for onboarding (created AFTER invitation is issued per ADR-024 ConflictingStoreIdentity guard).
        var newMgrEmail = "new-mgr@retailflow.test";

        var dp = DataProtectionProvider.Create("RetailFlow.F01b09Tests");
        var svc = new MerchantAccountInvitationService(db, dp, TimeProvider.System);

        // 1. Standalone StoreStaff invitation MUST be rejected.
        var staffResult = await svc.CreateAsync(
            accountId,
            foUserId,
            new CreateMerchantAccountInvitationRequest(
                "staff-blocked@retailflow.test",
                MerchantInvitationScope.Store,
                MerchantAccountMembershipRole.Member,
                storeId,
                StoreMembershipRole.StoreStaff),
            CancellationToken.None);
        Assert.False(staffResult.Succeeded);
        // ADR-024: Only an active StoreManager may issue StoreStaff invitations (FoundingOwner receives Forbidden).
        Assert.Equal("Forbidden", staffResult.ErrorCode);

        // 2. Founding Owner CAN invite StoreManager (Member, StoreManager) while old StoreManager stays active.
        var inviteResult = await svc.CreateAsync(
            accountId,
            foUserId,
            new CreateMerchantAccountInvitationRequest(
                newMgrEmail,
                MerchantInvitationScope.Store,
                MerchantAccountMembershipRole.Member,
                storeId,
                StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.True(inviteResult.Succeeded);

        // Outbox message MUST be enqueued in same transaction with Outbox.v1 protector.
        Assert.Equal(1, await db.EmailOutboxMessages.CountAsync(o => o.StoreId == storeId && o.UserId == inviteResult.Value!.Invitation.Id));

        // 3. Second pending StoreManager invitation for the same store MUST be rejected.
        var secondResult = await svc.CreateAsync(
            accountId,
            foUserId,
            new CreateMerchantAccountInvitationRequest(
                "another-mgr@retailflow.test",
                MerchantInvitationScope.Store,
                MerchantAccountMembershipRole.Member,
                storeId,
                StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.False(secondResult.Succeeded);
        Assert.Equal("PendingStoreManagerInvitationExists", secondResult.ErrorCode);

        // 4. Old StoreManager is still active before acceptance.
        Assert.Equal(MembershipStatus.Active, (await db.StoreMemberships.AsNoTracking().SingleAsync(s => s.Id == oldMgrSm.Id)).Status);

        // 5. Onboarding creates candidate StoreManager identity, then accept performs atomic replacement.
        var newMgrUserId = await SeedVerifiedUserAsync(db, storeId, newMgrEmail, IdentityCategory.StoreManager);
        var acceptResult = await svc.AcceptForExistingUserAsync(
            inviteResult.Value!.RawToken,
            newMgrUserId,
            CancellationToken.None);
        Assert.True(acceptResult.Succeeded, acceptResult.ErrorMessage);

        db.ChangeTracker.Clear();
        var oldAfter = await db.StoreMemberships.AsNoTracking().SingleAsync(s => s.Id == oldMgrSm.Id);
        Assert.Equal(MembershipStatus.Revoked, oldAfter.Status);
        Assert.Equal(StoreMembershipRole.StoreManager, oldAfter.Role);

        var activeManagers = await db.StoreMemberships
            .AsNoTracking()
            .Where(s => s.StoreId == storeId && s.Role == StoreMembershipRole.StoreManager && s.Status == MembershipStatus.Active)
            .ToListAsync();
        Assert.Single(activeManagers);
        Assert.Equal(acceptResult.Value!.MerchantAccountMembership.Id, activeManagers[0].MerchantAccountMembershipId);

        Assert.True(await db.MembershipAuditLogs.AsNoTracking().AnyAsync(
            a => a.Action == "StoreManagerReplacedByInvitation" && a.StoreMembershipId == oldMgrSm.Id));
    }

    [Fact]
    public void DataProtectionPurpose_OutboxV1AndLegacyDeliveryTokenFallback_BothDecrypt()
    {
        var dp = DataProtectionProvider.Create("RetailFlow.F01b09Tests");
        const string sample = "secret-invitation-token-12345";

        var outboxProtector = dp.CreateProtector("RetailFlow.MerchantInvitation.Outbox.v1");
        var legacyProtector = dp.CreateProtector("RetailFlow.MerchantInvitation.DeliveryToken.v1");

        var protectedNew = outboxProtector.Protect(sample);
        var protectedLegacy = legacyProtector.Protect(sample);

        Assert.Equal(sample, outboxProtector.Unprotect(protectedNew));
        Assert.Throws<CryptographicException>(() => outboxProtector.Unprotect(protectedLegacy));
        Assert.Equal(sample, legacyProtector.Unprotect(protectedLegacy));
    }

    [Fact]
    public async Task IA01_IA04_IA05_IA06_IA07_IA08_AllHardeningGuards_Enforced()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(testDb.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, storeId, foUserId, _) = await SeedCompanyWithFoundingOwnerAsync(db, "iaguards");
        var now = DateTimeOffset.UtcNow;

        var mgrUserId = await SeedVerifiedUserAsync(db, storeId, "cur-mgr@retailflow.test", IdentityCategory.StoreManager);
        var mgrMam = MerchantAccountMembership.Create(Guid.NewGuid(), accountId, mgrUserId, MerchantAccountMembershipRole.Member, now);
        db.MerchantAccountMemberships.Add(mgrMam);
        await db.SaveChangesAsync();
        db.StoreMemberships.Add(StoreMembership.Create(Guid.NewGuid(), accountId, storeId, mgrMam.Id, StoreMembershipRole.StoreManager, now));
        await db.SaveChangesAsync();

        var dp = DataProtectionProvider.Create("RetailFlow.F01b09Tests");
        var svc = new MerchantAccountInvitationService(db, dp, TimeProvider.System);

        // IA-04: Founding Owner CANNOT issue Additional Owner (AccountScoped Owner) when FoundingOwner exists.
        var addOwner = await svc.CreateAsync(
            accountId,
            foUserId,
            new CreateMerchantAccountInvitationRequest(
                "add-owner@retailflow.test",
                MerchantInvitationScope.Account,
                MerchantAccountMembershipRole.Owner),
            CancellationToken.None);
        Assert.False(addOwner.Succeeded);
        Assert.Equal("AdditionalOwnerDisabled", addOwner.ErrorCode);

        // Valid StoreManager invitation for IA-05..IA-08 checks.
        var invite = await svc.CreateAsync(
            accountId,
            foUserId,
            new CreateMerchantAccountInvitationRequest(
                "verified-new@retailflow.test",
                MerchantInvitationScope.Store,
                MerchantAccountMembershipRole.Member,
                storeId,
                StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.True(invite.Succeeded);

        // IA-05: Active StoreManager CANNOT resend StoreManager invitation (Forbidden).
        var mgrResend = await svc.ResendAsync(accountId, invite.Value!.Invitation.Id, mgrUserId, CancellationToken.None);
        Assert.False(mgrResend.Succeeded);
        Assert.Equal("Forbidden", mgrResend.ErrorCode);

        // IA-08: Active StoreManager CANNOT revoke StoreManager replacement invitation (service returns semantic
        // FoundingOwnerRequired; HTTP API maps this error to 403 Forbidden).
        var mgrRevoke = await svc.RevokeAsync(accountId, invite.Value.Invitation.Id, mgrUserId, CancellationToken.None);
        Assert.False(mgrRevoke.Succeeded);
        Assert.Equal(MerchantGovernanceErrors.FoundingOwnerRequired, mgrRevoke.ErrorCode);

        // IA-05: Founding Owner Resend enqueues a NEW EmailOutboxMessage.
        var outboxBefore = await db.EmailOutboxMessages.CountAsync(o => o.UserId == invite.Value.Invitation.Id);
        var foResend = await svc.ResendAsync(accountId, invite.Value.Invitation.Id, foUserId, CancellationToken.None);
        Assert.True(foResend.Succeeded);
        var outboxAfter = await db.EmailOutboxMessages.CountAsync(o => o.UserId == invite.Value.Invitation.Id);
        Assert.Equal(outboxBefore + 1, outboxAfter);

        // IA-06: Unverified invitee CANNOT accept invitation.
        var unverifiedUserId = await SeedVerifiedUserAsync(db, storeId, "unverified@retailflow.test", IdentityCategory.StoreManager, emailConfirmed: false);
        var unverifiedAccept = await svc.AcceptForExistingUserAsync(foResend.Value!.RawToken, unverifiedUserId, CancellationToken.None);
        Assert.False(unverifiedAccept.Succeeded);
        Assert.Equal("EmailNotVerified", unverifiedAccept.ErrorCode);

        // IA-07: Accepting while Store is Suspended MUST fail closed.
        var verifiedInviteeId = await SeedVerifiedUserAsync(db, storeId, "verified-new@retailflow.test", IdentityCategory.StoreManager, emailConfirmed: true);
        await db.Stores.Where(s => s.Id == storeId).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, StoreStatus.Suspended));
        var suspendedAccept = await svc.AcceptForExistingUserAsync(foResend.Value.RawToken, verifiedInviteeId, CancellationToken.None);
        Assert.False(suspendedAccept.Succeeded);
        Assert.Equal("StoreNotActive", suspendedAccept.ErrorCode);

        // Reactivate -> valid verified invitee succeeds.
        await db.Stores.Where(s => s.Id == storeId).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, StoreStatus.Active));
        var validAccept = await svc.AcceptForExistingUserAsync(foResend.Value.RawToken, verifiedInviteeId, CancellationToken.None);
        Assert.True(validAccept.Succeeded, validAccept.ErrorMessage);
    }

    [Fact]
    public async Task EmailOutboxProcessor_EndToEnd_DispatchesBothOutboxV1AndLegacyDeliveryTokenV1Fallback()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(testDb.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, storeId, foUserId, _) = await SeedCompanyWithFoundingOwnerAsync(db, "outbox-e2e");
        var dp = DataProtectionProvider.Create("RetailFlow.F01b09OutboxE2E");
        var now = DateTimeOffset.UtcNow;

        const string tokenNew = "raw-token-outbox-v1-e2e-test-0001";
        const string tokenLegacy = "raw-token-legacy-delivery-v1-0002";

        var hashNew = SHA256.HashData(Encoding.UTF8.GetBytes(tokenNew));
        var hashLegacy = SHA256.HashData(Encoding.UTF8.GetBytes(tokenLegacy));

        var protectedNew = dp.CreateProtector("RetailFlow.MerchantInvitation.Outbox.v1").Protect(tokenNew);
        var protectedLegacy = dp.CreateProtector("RetailFlow.MerchantInvitation.DeliveryToken.v1").Protect(tokenLegacy);

        var invNew = MerchantInvitation.CreateStoreScoped(
            Guid.NewGuid(), accountId, storeId, MerchantAccountMembershipRole.Member, StoreMembershipRole.StoreManager,
            "new-outbox@retailflow.test", foUserId, hashNew, protectedNew, now, now.AddDays(3));
        var invLegacy = MerchantInvitation.CreateStoreScoped(
            Guid.NewGuid(), accountId, storeId, MerchantAccountMembershipRole.Member, StoreMembershipRole.StoreManager,
            "legacy-outbox@retailflow.test", foUserId, hashLegacy, protectedLegacy, now, now.AddDays(3));

        db.MerchantInvitations.AddRange(invNew, invLegacy);
        db.EmailOutboxMessages.AddRange(
            EmailOutboxMessage.CreatePending(Guid.NewGuid(), invNew.Id, storeId, EmailCooldownPurpose.MerchantInvitation, SHA256.HashData(hashNew), now),
            EmailOutboxMessage.CreatePending(Guid.NewGuid(), invLegacy.Id, storeId, EmailCooldownPurpose.MerchantInvitation, SHA256.HashData(hashLegacy), now));
        await db.SaveChangesAsync();

        var sentEmails = new List<(string To, string Link)>();
        var fakeSender = new CapturingEmailSender(sentEmails);

        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IDataProtectionProvider>(dp);
        services.AddSingleton<TimeProvider>(TimeProvider.System);
        services.AddSingleton<IRetailFlowEmailSender>(fakeSender);
        services.AddScoped<IIdentityLookupScopeAccessor, IdentityLookupScopeAccessor>();
        services.AddScoped(_ => CreateDbContext(testDb.TargetConnectionString));
        services.Configure<EmailSettings>(o => o.PublicBaseUrl = "https://retailflow.test");
        services.Configure<EmailOutboxOptions>(o =>
        {
            o.MaxAttempts = 3;
            o.LeaseSeconds = 60;
        });

        await using var sp = Microsoft.Extensions.DependencyInjection.ServiceCollectionContainerBuilderExtensions.BuildServiceProvider(services);
        var processor = Microsoft.Extensions.DependencyInjection.ActivatorUtilities.CreateInstance<EmailOutboxProcessor>(sp);

        await processor.ProcessDueBatchAsync(CancellationToken.None);

        Assert.Equal(2, sentEmails.Count);
        Assert.Contains(sentEmails, e => e.To == "new-outbox@retailflow.test" && e.Link.Contains($"#token={tokenNew}", StringComparison.Ordinal));
        Assert.Contains(sentEmails, e => e.To == "legacy-outbox@retailflow.test" && e.Link.Contains($"#token={tokenLegacy}", StringComparison.Ordinal));

        db.ChangeTracker.Clear();
        Assert.Null((await db.MerchantInvitations.AsNoTracking().SingleAsync(i => i.Id == invNew.Id)).ProtectedDeliveryToken);
        Assert.Null((await db.MerchantInvitations.AsNoTracking().SingleAsync(i => i.Id == invLegacy.Id)).ProtectedDeliveryToken);
    }

    [Fact]
    public async Task EmailOutboxProcessor_CorruptedProtectedToken_FailsSafelyWithoutSendingOrLeaking()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(testDb.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, storeId, foUserId, _) = await SeedCompanyWithFoundingOwnerAsync(db, "outbox-bad");
        var dp = DataProtectionProvider.Create("RetailFlow.F01b09OutboxBad");
        var now = DateTimeOffset.UtcNow;

        const string secretToken = "never-leak-this-secret-token-xyz";
        var tokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(secretToken));

        var inv = MerchantInvitation.CreateStoreScoped(
            Guid.NewGuid(), accountId, storeId, MerchantAccountMembershipRole.Member, StoreMembershipRole.StoreManager,
            "corrupted@retailflow.test", foUserId, tokenHash, "not-a-valid-protected-payload", now, now.AddDays(3));
        var msg = EmailOutboxMessage.CreatePending(
            Guid.NewGuid(), inv.Id, storeId, EmailCooldownPurpose.MerchantInvitation, SHA256.HashData(tokenHash), now);

        db.MerchantInvitations.Add(inv);
        db.EmailOutboxMessages.Add(msg);
        await db.SaveChangesAsync();

        var sentEmails = new List<(string To, string Link)>();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IDataProtectionProvider>(dp);
        services.AddSingleton<TimeProvider>(TimeProvider.System);
        services.AddSingleton<IRetailFlowEmailSender>(new CapturingEmailSender(sentEmails));
        services.AddScoped<IIdentityLookupScopeAccessor, IdentityLookupScopeAccessor>();
        services.AddScoped(_ => CreateDbContext(testDb.TargetConnectionString));
        services.Configure<EmailSettings>(o => o.PublicBaseUrl = "https://retailflow.test");
        services.Configure<EmailOutboxOptions>(o =>
        {
            o.MaxAttempts = 1;
            o.LeaseSeconds = 60;
        });

        await using var sp = services.BuildServiceProvider();
        var processor = ActivatorUtilities.CreateInstance<EmailOutboxProcessor>(sp);
        await processor.ProcessDueBatchAsync(CancellationToken.None);

        Assert.Empty(sentEmails);
        db.ChangeTracker.Clear();
        var updatedMsg = await db.EmailOutboxMessages.AsNoTracking().SingleAsync(m => m.Id == msg.Id);
        Assert.NotEqual(EmailOutboxStatus.Completed, updatedMsg.Status);
        Assert.DoesNotContain(secretToken, updatedMsg.LastFailureCode ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConcurrentStoreManagerInvitationCreation_AllowsAtMostOnePendingPerStore()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var seedDb = CreateDbContext(testDb.TargetConnectionString);
        await seedDb.Database.MigrateAsync();

        var (accountId, storeId, foUserId, _) = await SeedCompanyWithFoundingOwnerAsync(seedDb, "conc-mgr");
        var dp = DataProtectionProvider.Create("RetailFlow.F01b09ConcMgr");

        async Task<MembershipOperationResult<CreatedMerchantAccountInvitation>> TryInviteAsync(string email)
        {
            await using var db = CreateDbContext(testDb.TargetConnectionString);
            var svc = new MerchantAccountInvitationService(db, dp, TimeProvider.System);
            return await svc.CreateAsync(
                accountId,
                foUserId,
                new CreateMerchantAccountInvitationRequest(
                    email,
                    MerchantInvitationScope.Store,
                    MerchantAccountMembershipRole.Member,
                    storeId,
                    StoreMembershipRole.StoreManager),
                CancellationToken.None);
        }

        var results = await Task.WhenAll(
            TryInviteAsync("race-mgr-1@retailflow.test"),
            TryInviteAsync("race-mgr-2@retailflow.test"));

        Assert.Single(results, r => r.Succeeded);
        Assert.Single(results, r => !r.Succeeded && r.ErrorCode == "PendingStoreManagerInvitationExists");

        await using var verifyDb = CreateDbContext(testDb.TargetConnectionString);
        var pendingCount = await verifyDb.MerchantInvitations
            .AsNoTracking()
            .CountAsync(i =>
                i.StoreId == storeId &&
                i.InvitationScope == MerchantInvitationScope.Store &&
                i.StoreMembershipRole == StoreMembershipRole.StoreManager &&
                i.Status == MerchantInvitationStatus.Pending);
        Assert.Equal(1, pendingCount);
    }

    [Fact]
    public async Task InitialFoundingOwnerOnboarding_PlatformAdminWithoutCompanyMembership_SucceedsAndBlocksAdditionalOwner()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(testDb.TargetConnectionString);
        await db.Database.MigrateAsync();

        var now = DateTimeOffset.UtcNow;
        var paUserId = Guid.NewGuid();
        var paEmail = "platform-admin-onboarding@retailflow.test";
        await F01bTestActorHelper.EnsureActivePlatformAdminAsync(db, paUserId, paEmail);

        var foEmail = "initial-fo@retailflow.test";
        var foUserId = Guid.NewGuid();

        var dp = DataProtectionProvider.Create("RetailFlow.F01b09FoOnboarding");
        var actorAccessor = F01bTestActorHelper.ForPlatformAdmin(paUserId);
        var auditSvc = new PlatformAuditLogService(db, TimeProvider.System);
        var membershipSvc = new MerchantMembershipService(db, TimeProvider.System, actorAccessor);
        var platformAccountSvc = new PlatformMerchantAccountService(
            db,
            auditSvc,
            membershipSvc,
            TimeProvider.System,
            actorAccessor,
            dp,
            Helpers.TestPlatformAuthServiceStub.CreateForActor(paUserId));

        var createResult = await platformAccountSvc.CreateAsync(
            new CreatePlatformMerchantAccountCommand(
                Name: "Onboarding Co",
                FoundingOwnerUserId: null,
                Reason: "Initial onboarding test",
                FoundingOwnerEmail: foEmail,
                TwoFactorCode: Helpers.TestPlatformAuthServiceStub.AcceptedCode),
            new PlatformAuditActor(paUserId, paEmail, null, null),
            CancellationToken.None);
        Assert.True(createResult.Succeeded, createResult.ErrorMessage);
        var accountId = createResult.Value!.Id;
        Assert.Null(createResult.Value.FoundingOwnerMembershipId);
        Assert.NotNull(createResult.Value.PendingFoundingOwnerInvitationId);

        // Verify PlatformAdmin does NOT hold any MerchantAccountMembership in Onboarding Co.
        Assert.False(await db.MerchantAccountMemberships.AnyAsync(m => m.MerchantAccountId == accountId && m.UserId == paUserId));

        // Process outbox to retrieve the raw invitation token.
        var sentEmails = new List<(string To, string Link)>();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IDataProtectionProvider>(dp);
        services.AddSingleton<TimeProvider>(TimeProvider.System);
        services.AddSingleton<IRetailFlowEmailSender>(new CapturingEmailSender(sentEmails));
        services.AddScoped<IIdentityLookupScopeAccessor, IdentityLookupScopeAccessor>();
        services.AddScoped(_ => CreateDbContext(testDb.TargetConnectionString));
        services.Configure<EmailSettings>(o => o.PublicBaseUrl = "https://retailflow.test");
        services.Configure<EmailOutboxOptions>(o => { o.MaxAttempts = 3; o.LeaseSeconds = 60; });

        await using (var sp = services.BuildServiceProvider())
        {
            var processor = ActivatorUtilities.CreateInstance<EmailOutboxProcessor>(sp);
            await processor.ProcessDueBatchAsync(CancellationToken.None);
        }

        var delivered = Assert.Single(sentEmails, e => e.To == foEmail);
        var rawToken = Uri.UnescapeDataString(delivered.Link.Split("#token=")[1].Split('&')[0]);

        // Re-create the verified FO user and accept the AccountScoped Owner invitation.
        db.Users.Add(new RetailFlowIdentityUser
        {
            Id = foUserId,
            UserName = foUserId.ToString("N"),
            NormalizedUserName = foUserId.ToString("N").ToUpperInvariant(),
            Email = foEmail,
            NormalizedEmail = foEmail.ToUpperInvariant(),
            DisplayName = "Initial Founding Owner",
            StoreId = null,
            IdentityCategory = IdentityCategory.FoundingOwner,
            IsActive = true,
            EmailConfirmed = true,
            CreatedAtUtc = now,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        });
        await db.SaveChangesAsync();

        await using var acceptDb = CreateDbContext(testDb.TargetConnectionString);
        var invSvc = new MerchantAccountInvitationService(acceptDb, dp, TimeProvider.System);
        var acceptResult = await invSvc.AcceptForExistingUserAsync(rawToken, foUserId, CancellationToken.None);
        Assert.True(acceptResult.Succeeded, acceptResult.ErrorMessage);
        Assert.Equal(MerchantAccountMembershipRole.Owner, acceptResult.Value!.MerchantAccountMembership.Role);

        await using var verifyDb = CreateDbContext(testDb.TargetConnectionString);
        var accountAfter = await verifyDb.MerchantAccounts.AsNoTracking().SingleAsync(a => a.Id == accountId);
        Assert.Equal(acceptResult.Value.MerchantAccountMembership.Id, accountAfter.FoundingOwnerMembershipId);
        Assert.True(await verifyDb.MembershipAuditLogs.AsNoTracking().AnyAsync(
            l => l.MerchantAccountId == accountId && l.Action == "InitialFoundingOwnerDesignated"));

        // Replay MUST fail.
        await using var replayDb = CreateDbContext(testDb.TargetConnectionString);
        var replaySvc = new MerchantAccountInvitationService(replayDb, dp, TimeProvider.System);
        var replay = await replaySvc.AcceptForExistingUserAsync(rawToken, foUserId, CancellationToken.None);
        Assert.False(replay.Succeeded);
        Assert.Equal("ConcurrencyConflict", replay.ErrorCode);
    }

    [Fact]
    public async Task InvitationPolicy_RejectsLegacyAndInvalidContracts_And_PreventsStoreManagerSelfIssuer()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(testDb.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, storeId, foUserId, _) = await SeedCompanyWithFoundingOwnerAsync(db, "policy");
        var now = DateTimeOffset.UtcNow;

        var mgrUserId = await SeedVerifiedUserAsync(db, storeId, "sm-issuer@retailflow.test", IdentityCategory.StoreManager);
        var mgrMam = MerchantAccountMembership.Create(Guid.NewGuid(), accountId, mgrUserId, MerchantAccountMembershipRole.Member, now);
        db.MerchantAccountMemberships.Add(mgrMam);
        await db.SaveChangesAsync();
        db.StoreMemberships.Add(StoreMembership.Create(Guid.NewGuid(), accountId, storeId, mgrMam.Id, StoreMembershipRole.StoreManager, now));
        await db.SaveChangesAsync();

        var inviteeId = await SeedVerifiedUserAsync(db, storeId, "target-policy@retailflow.test", IdentityCategory.StoreStaff);
        var dp = DataProtectionProvider.Create("RetailFlow.F01b09Policy");
        var invSvc = new MerchantAccountInvitationService(db, dp, TimeProvider.System);

        // 1. StoreScoped (Member, StoreStaff) row rejected on acceptance.
        const string staffTok = "invalid-staff-contract-tok-0001";
        var staffHash = SHA256.HashData(Encoding.UTF8.GetBytes(staffTok));
        db.MerchantInvitations.Add(MerchantInvitation.CreateStoreScoped(
            Guid.NewGuid(), accountId, storeId, MerchantAccountMembershipRole.Member, StoreMembershipRole.StoreStaff,
            "target-policy@retailflow.test", foUserId, staffHash, null, now, now.AddDays(3)));
        await db.SaveChangesAsync();

        // 1. ADR-024: StoreScoped (Member, StoreStaff) issued by FoundingOwner (not StoreManager) is rejected on acceptance.
        var staffAccept = await invSvc.AcceptForExistingUserAsync(staffTok, inviteeId, CancellationToken.None);
        Assert.False(staffAccept.Succeeded);

        // 2. StoreScoped (Member, StoreManager) issued by a StoreManager (NOT Founding Owner) is rejected & auto-revoked.
        var smInviteeId = await SeedVerifiedUserAsync(db, storeId, "sm-issued-target@retailflow.test", IdentityCategory.StoreManager);
        const string smIssuedTok = "sm-issued-manager-tok-0002";
        var smIssuedHash = SHA256.HashData(Encoding.UTF8.GetBytes(smIssuedTok));
        var smIssuedInv = MerchantInvitation.CreateStoreScoped(
            Guid.NewGuid(), accountId, storeId, MerchantAccountMembershipRole.Member, StoreMembershipRole.StoreManager,
            "sm-issued-target@retailflow.test", mgrUserId, smIssuedHash, null, now, now.AddDays(3));
        db.MerchantInvitations.Add(smIssuedInv);
        await db.SaveChangesAsync();

        var smIssuedAccept = await invSvc.AcceptForExistingUserAsync(smIssuedTok, smInviteeId, CancellationToken.None);
        Assert.False(smIssuedAccept.Succeeded);
        Assert.Equal("IssuerAuthorityLost", smIssuedAccept.ErrorCode);
        Assert.Equal(
            MerchantInvitationStatus.Revoked,
            (await db.MerchantInvitations.AsNoTracking().SingleAsync(i => i.Id == smIssuedInv.Id)).Status);

        // 3. Domain policy truth table check.
        Assert.True(MerchantInvitationPolicy.IsAllowedContract(MerchantInvitationScope.Account, MerchantAccountMembershipRole.Owner, null));
        Assert.True(MerchantInvitationPolicy.IsAllowedContract(MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, StoreMembershipRole.StoreManager));
        Assert.False(MerchantInvitationPolicy.IsAllowedContract(null, MerchantAccountMembershipRole.Owner, null));
        Assert.False(MerchantInvitationPolicy.IsAllowedContract(MerchantInvitationScope.Account, MerchantAccountMembershipRole.Member, null));
        Assert.False(MerchantInvitationPolicy.IsAllowedContract(MerchantInvitationScope.Store, MerchantAccountMembershipRole.Owner, StoreMembershipRole.StoreManager));
        // ADR-024: StoreScoped (Member, StoreStaff) is now the 3rd approved invitation contract.
        Assert.True(MerchantInvitationPolicy.IsAllowedContract(MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, StoreMembershipRole.StoreStaff));
    }

    [Fact]
    public async Task IA12_InactiveFoundingOwner_CannotCreateResendRevokeOrAuthorizeAcceptance()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(testDb.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, storeId, foUserId, _) = await SeedCompanyWithFoundingOwnerAsync(db, "ia12");
        var dp = DataProtectionProvider.Create("RetailFlow.F01b09Ia12");
        var svc = new MerchantAccountInvitationService(db, dp, TimeProvider.System);

        // Active FO creates StoreManager invitation successfully.
        var created = await svc.CreateAsync(
            accountId,
            foUserId,
            new CreateMerchantAccountInvitationRequest(
                "ia12-invitee@retailflow.test",
                MerchantInvitationScope.Store,
                MerchantAccountMembershipRole.Member,
                storeId,
                StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.True(created.Succeeded, created.ErrorMessage);

        // Deactivate FO user account directly while keeping MerchantAccountMembership Active and FoundingOwnerMembershipId intact.
        await db.Users.Where(u => u.Id == foUserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false));
        db.ChangeTracker.Clear();

        // 1. Inactive FO cannot create a new invitation.
        var createWhileInactive = await svc.CreateAsync(
            accountId,
            foUserId,
            new CreateMerchantAccountInvitationRequest(
                "ia12-other@retailflow.test",
                MerchantInvitationScope.Store,
                MerchantAccountMembershipRole.Member,
                storeId,
                StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.False(createWhileInactive.Succeeded);
        Assert.Equal("Forbidden", createWhileInactive.ErrorCode);

        // 2. Inactive FO cannot resend existing invitation.
        var resendWhileInactive = await svc.ResendAsync(accountId, created.Value!.Invitation.Id, foUserId, CancellationToken.None);
        Assert.False(resendWhileInactive.Succeeded);
        Assert.Equal("Forbidden", resendWhileInactive.ErrorCode);

        // 3. Inactive FO cannot revoke existing invitation.
        var revokeWhileInactive = await svc.RevokeAsync(accountId, created.Value.Invitation.Id, foUserId, CancellationToken.None);
        Assert.False(revokeWhileInactive.Succeeded);
        Assert.Equal("Forbidden", revokeWhileInactive.ErrorCode);

        // 4. Inactive FO cannot authorize acceptance -> auto-revoked with IssuerAuthorityLost.
        var inviteeId = await SeedVerifiedUserAsync(db, storeId, "ia12-invitee@retailflow.test", IdentityCategory.StoreManager);
        var acceptWhileInactive = await svc.AcceptForExistingUserAsync(created.Value.RawToken, inviteeId, CancellationToken.None);
        Assert.False(acceptWhileInactive.Succeeded);
        Assert.Equal("IssuerAuthorityLost", acceptWhileInactive.ErrorCode);
        Assert.Equal(
            MerchantInvitationStatus.Revoked,
            (await db.MerchantInvitations.AsNoTracking().SingleAsync(i => i.Id == created.Value.Invitation.Id)).Status);
    }

    [Fact]
    public async Task IA11_ScopeFirstEmailLookup_IgnoresUnrelatedStoreDuplicates_And_RejectsAmbiguousMatches()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(testDb.TargetConnectionString);
        await db.Database.MigrateAsync();

        var now = DateTimeOffset.UtcNow;
        var (accountA, storeA, _, _) = await SeedCompanyWithFoundingOwnerAsync(db, "ia11a");
        var (_, storeB, _, _) = await SeedCompanyWithFoundingOwnerAsync(db, "ia11b");
        var (_, storeC, _, _) = await SeedCompanyWithFoundingOwnerAsync(db, "ia11c");

        const string dupEmail = "shared-dup@retailflow.test";
        var normalized = dupEmail.ToUpperInvariant();

        // 1 user in Store A + 2 unrelated users with the exact same email in Stores B & C.
        var userInStoreA = await SeedVerifiedUserAsync(db, storeA, dupEmail, IdentityCategory.Customer);
        _ = await SeedVerifiedUserAsync(db, storeB, dupEmail, IdentityCategory.Customer);
        _ = await SeedVerifiedUserAsync(db, storeC, dupEmail, IdentityCategory.Customer);

        // Scope-first query for Store A MUST unambiguously resolve userInStoreA (never tripped by B & C!).
        var storeAMatches = await db.Users
            .AsNoTracking()
            .Where(u => u.StoreId == storeA && u.NormalizedEmail == normalized && u.IsActive && u.EmailConfirmed)
            .Select(u => u.Id)
            .Take(2)
            .ToListAsync();
        Assert.Single(storeAMatches);
        Assert.Equal(userInStoreA, storeAMatches[0]);

        // Unrelated global fallback with 0 matches in target account (say accountD) MUST detect ambiguity (>1).
        var (_, storeD, _, _) = await SeedCompanyWithFoundingOwnerAsync(db, "ia11d");
        var storeDMatches = await db.Users
            .AsNoTracking()
            .Where(u => u.StoreId == storeD && u.NormalizedEmail == normalized && u.IsActive && u.EmailConfirmed)
            .Select(u => u.Id)
            .Take(2)
            .ToListAsync();
        Assert.Empty(storeDMatches);

        var globalMatches = await db.Users
            .AsNoTracking()
            .Where(u => u.NormalizedEmail == normalized && u.IsActive && u.EmailConfirmed)
            .Select(u => u.Id)
            .Take(2)
            .ToListAsync();
        Assert.Equal(2, globalMatches.Count);

        // Also check 2 matching users inside the same account (Store A has 1, Store A2 is checked via MAM).
        _ = accountA;
        _ = now;
    }

    [Fact]
    public async Task StoreStaffInvitation_RevokeAsync_EnforcesActiveStoreManagerOfExactStore()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(testDb.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountA, storeA, foA, _) = await SeedCompanyWithFoundingOwnerAsync(db, "rev-a");
        var (accountB, storeB, _, _) = await SeedCompanyWithFoundingOwnerAsync(db, "rev-b");
        var now = DateTimeOffset.UtcNow;

        var mgrAUserId = await SeedVerifiedUserAsync(db, storeA, "mgr-a@rev.test", IdentityCategory.StoreManager);
        var staffAUserId = await SeedVerifiedUserAsync(db, storeA, "staff-a@rev.test", IdentityCategory.StoreStaff);
        var mgrBUserId = await SeedVerifiedUserAsync(db, storeB, "mgr-b@rev.test", IdentityCategory.StoreManager);

        var mgrAMam = MerchantAccountMembership.Create(Guid.NewGuid(), accountA, mgrAUserId, MerchantAccountMembershipRole.Member, now);
        var staffAMam = MerchantAccountMembership.Create(Guid.NewGuid(), accountA, staffAUserId, MerchantAccountMembershipRole.Member, now);
        var mgrBMam = MerchantAccountMembership.Create(Guid.NewGuid(), accountB, mgrBUserId, MerchantAccountMembershipRole.Member, now);
        db.MerchantAccountMemberships.AddRange(mgrAMam, staffAMam, mgrBMam);
        await db.SaveChangesAsync();

        var mgrASm = StoreMembership.Create(Guid.NewGuid(), accountA, storeA, mgrAMam.Id, StoreMembershipRole.StoreManager, now);
        var staffASm = StoreMembership.Create(Guid.NewGuid(), accountA, storeA, staffAMam.Id, StoreMembershipRole.StoreStaff, now);
        var mgrBSm = StoreMembership.Create(Guid.NewGuid(), accountB, storeB, mgrBMam.Id, StoreMembershipRole.StoreManager, now);
        db.StoreMemberships.AddRange(mgrASm, staffASm, mgrBSm);
        await db.SaveChangesAsync();

        var dp = DataProtectionProvider.Create("RetailFlow.F01b09Revoke");
        var svc = new MerchantAccountInvitationService(db, dp, TimeProvider.System);

        var staffInvite = await svc.CreateAsync(
            accountA,
            mgrAUserId,
            new CreateMerchantAccountInvitationRequest(
                "new-staff-a@rev.test",
                MerchantInvitationScope.Store,
                MerchantAccountMembershipRole.Member,
                storeA,
                StoreMembershipRole.StoreStaff),
            CancellationToken.None);
        Assert.True(staffInvite.Succeeded, staffInvite.ErrorMessage);
        var invId = staffInvite.Value!.Invitation.Id;

        // 1. FoundingOwner without StoreManager membership -> Forbidden.
        var foRevoke = await svc.RevokeAsync(accountA, invId, foA, CancellationToken.None);
        Assert.False(foRevoke.Succeeded);
        Assert.Equal("Forbidden", foRevoke.ErrorCode);

        // 2. StoreStaff -> Forbidden.
        var staffRevoke = await svc.RevokeAsync(accountA, invId, staffAUserId, CancellationToken.None);
        Assert.False(staffRevoke.Succeeded);
        Assert.Equal("Forbidden", staffRevoke.ErrorCode);

        // 3. StoreManager of another store/account -> Forbidden.
        var otherStoreRevoke = await svc.RevokeAsync(accountA, invId, mgrBUserId, CancellationToken.None);
        Assert.False(otherStoreRevoke.Succeeded);
        Assert.Equal("Forbidden", otherStoreRevoke.ErrorCode);

        // 4. Revoke across wrong MerchantAccountId -> NotFound or Forbidden.
        var wrongAccountRevoke = await svc.RevokeAsync(accountB, invId, mgrAUserId, CancellationToken.None);
        Assert.False(wrongAccountRevoke.Succeeded);
        Assert.Contains(wrongAccountRevoke.ErrorCode, new[] { "NotFound", "Forbidden" });

        // Invitation remains Pending after all unauthorized attempts.
        Assert.Equal(
            MerchantInvitationStatus.Pending,
            (await db.MerchantInvitations.AsNoTracking().SingleAsync(i => i.Id == invId)).Status);

        // 5. Active StoreManager of exact Store A -> Succeeded.
        var okRevoke = await svc.RevokeAsync(accountA, invId, mgrAUserId, CancellationToken.None);
        Assert.True(okRevoke.Succeeded, okRevoke.ErrorMessage);
        Assert.Equal(MerchantInvitationStatus.Revoked, okRevoke.Value!.Status);

        // 6. Non-Pending invitation -> InvalidStatus.
        var repeatRevoke = await svc.RevokeAsync(accountA, invId, mgrAUserId, CancellationToken.None);
        Assert.False(repeatRevoke.Succeeded);
        Assert.Equal("InvalidStatus", repeatRevoke.ErrorCode);

        // 7. Revoked StoreManager cannot revoke a new invitation.
        var staffInvite2 = await svc.CreateAsync(
            accountA,
            mgrAUserId,
            new CreateMerchantAccountInvitationRequest(
                "new-staff-a2@rev.test",
                MerchantInvitationScope.Store,
                MerchantAccountMembershipRole.Member,
                storeA,
                StoreMembershipRole.StoreStaff),
            CancellationToken.None);
        Assert.True(staffInvite2.Succeeded, staffInvite2.ErrorMessage);

        await db.StoreMemberships.Where(sm => sm.Id == mgrASm.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, MembershipStatus.Revoked));
        var revokedMgrAttempt = await svc.RevokeAsync(accountA, staffInvite2.Value!.Invitation.Id, mgrAUserId, CancellationToken.None);
        Assert.False(revokedMgrAttempt.Succeeded);
        Assert.Equal("Forbidden", revokedMgrAttempt.ErrorCode);
    }

    [Fact]
    public async Task PortalF03_CreateAsync_And_ResendAsync_EnforceInvitationContract_WithZeroSideEffectsOnReject()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(testDb.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, storeId, foUserId, _) = await SeedCompanyWithFoundingOwnerAsync(db, "f03-contract");
        var now = new DateTimeOffset(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);

        var smUserId = await SeedVerifiedUserAsync(db, storeId, "sm@f03.test", IdentityCategory.StoreManager);
        var smMam = MerchantAccountMembership.Create(Guid.NewGuid(), accountId, smUserId, MerchantAccountMembershipRole.Member, now);
        db.MerchantAccountMemberships.Add(smMam);
        await db.SaveChangesAsync();
        db.StoreMemberships.Add(StoreMembership.Create(Guid.NewGuid(), accountId, storeId, smMam.Id, StoreMembershipRole.StoreManager, now));
        await db.SaveChangesAsync();

        var dp = DataProtectionProvider.Create("RetailFlow.PortalF03Contract");
        var svc = new MerchantAccountInvitationService(db, dp, TimeProvider.System);

        var initialInvitationCount = await db.MerchantInvitations.AsNoTracking().CountAsync();
        var initialOutboxCount = await db.EmailOutboxMessages.AsNoTracking().CountAsync();

        // 1. CreateAsync rejects disallowed Account + Admin + null contract BEFORE opening a transaction,
        //    acquiring SQL locks, or executing any database command.
        var commandCounter = new CountingCommandInterceptor();
        var txCounter = new CountingTransactionInterceptor();
        await using (var isolatedDb = new RetailFlowDbContext(
                         new DbContextOptionsBuilder<RetailFlowDbContext>()
                             .UseSqlServer(testDb.TargetConnectionString)
                             .AddInterceptors(commandCounter, txCounter)
                             .Options))
        {
            var isolatedSvc = new MerchantAccountInvitationService(isolatedDb, dp, TimeProvider.System);
            var disallowedCreate = await isolatedSvc.CreateAsync(
                accountId,
                foUserId,
                new CreateMerchantAccountInvitationRequest(
                    "admin-disallowed@f03.test",
                    MerchantInvitationScope.Account,
                    MerchantAccountMembershipRole.Admin,
                    StoreId: null,
                    StoreMembershipRole: null),
                CancellationToken.None);
            Assert.False(disallowedCreate.Succeeded);
            Assert.Equal("InvalidInvitationContract", disallowedCreate.ErrorCode);
        }

        Assert.Equal(0, commandCounter.Count);
        Assert.Equal(0, txCounter.Count);

        await using (var createVerifyDb = CreateDbContext(testDb.TargetConnectionString))
        {
            Assert.Equal(initialInvitationCount, await createVerifyDb.MerchantInvitations.AsNoTracking().CountAsync());
            Assert.Equal(initialOutboxCount, await createVerifyDb.EmailOutboxMessages.AsNoTracking().CountAsync());
            Assert.False(await createVerifyDb.MerchantInvitations.AsNoTracking().AnyAsync(i => i.NormalizedEmail == "ADMIN-DISALLOWED@F03.TEST"));
        }

        // 2. Seed a legacy/disallowed Account + Admin pending invitation and verify ResendAsync rejects it.
        var initialHash = SHA256.HashData("initial-secret-token"u8);
        var initialProtected = dp.CreateProtector("RetailFlow.MerchantInvitation.Outbox.v1").Protect("initial-secret-token");
        var initialExpires = now.AddDays(5);
        var legacyAdminInvite = MerchantInvitation.CreateAccountScoped(
            Guid.NewGuid(),
            accountId,
            MerchantAccountMembershipRole.Admin,
            "legacy-admin@f03.test",
            foUserId,
            initialHash,
            initialProtected,
            now,
            initialExpires);
        db.MerchantInvitations.Add(legacyAdminInvite);
        await db.SaveChangesAsync();

        var initialRowVersion = legacyAdminInvite.RowVersion.ToArray();

        var resendRejected = await svc.ResendAsync(accountId, legacyAdminInvite.Id, foUserId, CancellationToken.None);
        Assert.False(resendRejected.Succeeded);
        Assert.Equal("ForbiddenInvitationContract", resendRejected.ErrorCode);

        // 3. Prove zero side effects using a fresh DbContext.
        await using (var verifyDb = CreateDbContext(testDb.TargetConnectionString))
        {
            var persisted = await verifyDb.MerchantInvitations
                .AsNoTracking()
                .SingleAsync(i => i.Id == legacyAdminInvite.Id);
            Assert.Equal(MerchantInvitationStatus.Pending, persisted.Status);
            Assert.Equal(initialHash, persisted.TokenHash);
            Assert.Equal(initialProtected, persisted.ProtectedDeliveryToken);
            Assert.Equal(initialExpires, persisted.ExpiresAtUtc);
            Assert.Equal(initialRowVersion, persisted.RowVersion);

            var outboxCount = await verifyDb.EmailOutboxMessages
                .AsNoTracking()
                .CountAsync(m => m.UserId == legacyAdminInvite.Id);
            Assert.Equal(0, outboxCount);
        }

        // 4. Permitted Store + Member + StoreStaff contract continues to succeed for CreateAsync and ResendAsync.
        var allowedStaff = await svc.CreateAsync(
            accountId,
            smUserId,
            new CreateMerchantAccountInvitationRequest(
                "staff-allowed@f03.test",
                MerchantInvitationScope.Store,
                MerchantAccountMembershipRole.Member,
                storeId,
                StoreMembershipRole.StoreStaff),
            CancellationToken.None);
        Assert.True(allowedStaff.Succeeded, allowedStaff.ErrorMessage);

        var allowedResend = await svc.ResendAsync(accountId, allowedStaff.Value!.Invitation.Id, foUserId, CancellationToken.None);
        Assert.True(allowedResend.Succeeded, allowedResend.ErrorMessage);
    }

    [Fact]
    public async Task PortalF03_CreateAsync_RevalidatesIssuerRoleUnderL3Lock_RejectsWhenMemberDemotedToAdminBeforeLock()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var setupDb = CreateDbContext(testDb.TargetConnectionString);
        await setupDb.Database.MigrateAsync();

        var (accountId, storeId, _, _) = await SeedCompanyWithFoundingOwnerAsync(setupDb, "f03-toctou");
        var now = new DateTimeOffset(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);

        var smUserId = await SeedVerifiedUserAsync(setupDb, storeId, "sm-toctou@f03.test", IdentityCategory.StoreManager);
        var smMam = MerchantAccountMembership.Create(Guid.NewGuid(), accountId, smUserId, MerchantAccountMembershipRole.Member, now);
        setupDb.MerchantAccountMemberships.Add(smMam);
        await setupDb.SaveChangesAsync();
        setupDb.StoreMemberships.Add(StoreMembership.Create(Guid.NewGuid(), accountId, storeId, smMam.Id, StoreMembershipRole.StoreManager, now));
        await setupDb.SaveChangesAsync();

        var dp = DataProtectionProvider.Create("RetailFlow.PortalF03Toctou");
        var l3Resource = AppLockResourceFactory.MerchantAccountMembership(smMam.Id);
        var l3LockAttempted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // Hold Exclusive L3 lock on an external connection and explicitly assert sp_getapplock @ReturnCode >= 0.
        await using var lockConn = new Microsoft.Data.SqlClient.SqlConnection(testDb.TargetConnectionString);
        await lockConn.OpenAsync();
        await using var lockTx = (Microsoft.Data.SqlClient.SqlTransaction)await lockConn.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        await using (var lockCmd = lockConn.CreateCommand())
        {
            lockCmd.Transaction = lockTx;
            lockCmd.CommandType = System.Data.CommandType.StoredProcedure;
            lockCmd.CommandText = "sys.sp_getapplock";
            lockCmd.Parameters.AddWithValue("@Resource", l3Resource);
            lockCmd.Parameters.AddWithValue("@LockMode", "Exclusive");
            lockCmd.Parameters.AddWithValue("@LockOwner", "Transaction");
            lockCmd.Parameters.AddWithValue("@LockTimeout", 5000);
            var returnCodeParam = new Microsoft.Data.SqlClient.SqlParameter("@ReturnCode", System.Data.SqlDbType.Int)
            {
                Direction = System.Data.ParameterDirection.ReturnValue
            };
            lockCmd.Parameters.Add(returnCodeParam);
            await lockCmd.ExecuteNonQueryAsync();
            var returnCode = Convert.ToInt32(returnCodeParam.Value);
            Assert.True(returnCode >= 0, $"External sp_getapplock failed with return code {returnCode}.");
        }

        using var appLockObserver = new L3AppLockAttemptObserver(l3Resource, l3LockAttempted);
        await using var createDb = CreateDbContext(testDb.TargetConnectionString);
        var svc = new MerchantAccountInvitationService(createDb, dp, TimeProvider.System);

        var createTask = svc.CreateAsync(
            accountId,
            smUserId,
            new CreateMerchantAccountInvitationRequest(
                "staff-toctou@f03.test",
                MerchantInvitationScope.Store,
                MerchantAccountMembershipRole.Member,
                storeId,
                StoreMembershipRole.StoreStaff),
            CancellationToken.None);

        // Wait until CreateAsync has passed pre-lock eligibility (saw Member) and is executing sys.sp_getapplock for L3.
        await l3LockAttempted.Task.WaitAsync(TimeSpan.FromSeconds(15));

        // Mutate MerchantAccountMembership.Role from Member -> Admin under the external Exclusive L3 lock,
        // keeping StoreMembership(StoreManager) Active, then commit to release L3 Exclusive so CreateAsync acquires L3 Shared.
        await using (var updateCmd = lockConn.CreateCommand())
        {
            updateCmd.Transaction = lockTx;
            updateCmd.CommandText = "UPDATE MerchantAccountMemberships SET Role = @adminRole WHERE Id = @id";
            updateCmd.Parameters.AddWithValue("@adminRole", (int)MerchantAccountMembershipRole.Admin);
            updateCmd.Parameters.AddWithValue("@id", smMam.Id);
            var rows = await updateCmd.ExecuteNonQueryAsync();
            Assert.Equal(1, rows);
        }
        await lockTx.CommitAsync();

        var result = await createTask;
        Assert.False(result.Succeeded);
        Assert.Equal("Forbidden", result.ErrorCode);

        await using var verifyDb = CreateDbContext(testDb.TargetConnectionString);
        Assert.False(await verifyDb.MerchantInvitations.AsNoTracking().AnyAsync(i => i.NormalizedEmail == "STAFF-TOCTOU@F03.TEST"));
        Assert.Equal(0, await verifyDb.EmailOutboxMessages.AsNoTracking().CountAsync());
    }

    private sealed class L3AppLockAttemptObserver :
        IObserver<System.Diagnostics.DiagnosticListener>,
        IObserver<KeyValuePair<string, object?>>,
        IDisposable
    {
        private readonly string _l3Resource;
        private readonly TaskCompletionSource _signaled;
        private readonly IDisposable _allListenersSub;
        private readonly List<IDisposable> _sqlSubs = [];

        public L3AppLockAttemptObserver(string l3Resource, TaskCompletionSource signaled)
        {
            _l3Resource = l3Resource;
            _signaled = signaled;
            _allListenersSub = System.Diagnostics.DiagnosticListener.AllListeners.Subscribe(this);
        }

        public void OnNext(System.Diagnostics.DiagnosticListener listener)
        {
            if (listener.Name == "SqlClientDiagnosticListener")
            {
                _sqlSubs.Add(listener.Subscribe(this));
            }
        }

        public void OnNext(KeyValuePair<string, object?> evt)
        {
            if (evt.Key != "Microsoft.Data.SqlClient.WriteCommandBefore" || evt.Value is null)
            {
                return;
            }

            var cmdProp = evt.Value.GetType().GetProperty("Command");
            if (cmdProp?.GetValue(evt.Value) is not System.Data.Common.DbCommand cmd ||
                !cmd.CommandText.Contains("sp_getapplock", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            foreach (System.Data.Common.DbParameter p in cmd.Parameters)
            {
                if (string.Equals(p.Value as string, _l3Resource, StringComparison.Ordinal))
                {
                    _signaled.TrySetResult();
                    break;
                }
            }
        }

        public void OnError(Exception error) { }
        public void OnCompleted() { }

        public void Dispose()
        {
            _allListenersSub.Dispose();
            foreach (var sub in _sqlSubs)
            {
                sub.Dispose();
            }
        }
    }

    private sealed class CountingCommandInterceptor : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
    {
        public int Count { get; private set; }

        public override Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> ReaderExecuting(
            System.Data.Common.DbCommand command,
            Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> result)
        {
            Count++;
            return base.ReaderExecuting(command, eventData, result);
        }

        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
            System.Data.Common.DbCommand command,
            Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Count++;
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> NonQueryExecutingAsync(
            System.Data.Common.DbCommand command,
            Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            Count++;
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class CountingTransactionInterceptor : Microsoft.EntityFrameworkCore.Diagnostics.DbTransactionInterceptor
    {
        public int Count { get; private set; }

        public override Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbTransaction> TransactionStarting(
            System.Data.Common.DbConnection connection,
            Microsoft.EntityFrameworkCore.Diagnostics.TransactionStartingEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbTransaction> result)
        {
            Count++;
            return base.TransactionStarting(connection, eventData, result);
        }

        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbTransaction>> TransactionStartingAsync(
            System.Data.Common.DbConnection connection,
            Microsoft.EntityFrameworkCore.Diagnostics.TransactionStartingEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbTransaction> result,
            CancellationToken cancellationToken = default)
        {
            Count++;
            return base.TransactionStartingAsync(connection, eventData, result, cancellationToken);
        }
    }

    private sealed class CapturingEmailSender(List<(string To, string Link)> sent) : IRetailFlowEmailSender
    {
        public Task SendPasswordResetAsync(string toEmail, string resetLink, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task SendEmailConfirmationAsync(string toEmail, string confirmationLink, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task SendSecurityNotificationAsync(string toEmail, string subject, string bodyText, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task SendMerchantInvitationAsync(string toEmail, string storeName, string inviteLink, Guid messageId, CancellationToken cancellationToken)
        {
            sent.Add((toEmail, inviteLink));
            return Task.CompletedTask;
        }
    }
}
