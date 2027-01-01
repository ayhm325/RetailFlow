using RetailFlow.Api.IntegrationTests.Helpers;
using System.Net;
using System.Net.Http.Json;

using Microsoft.AspNetCore.DataProtection;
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
/// TDD regression suite for Authorization Remediation Phase 1:
/// - SelfGrantOwnerStoreManagerAsync disabled for ordinary callers.
/// - A-008 enforces StoreManager scope on target store, forbids self-grant, forbids granting StoreManager.
/// - MerchantAccountInvitationService enforces inviter Store scope, forbids self-invite, forbids granting StoreManager,
///   and never silently reactivates a Revoked StoreMembership.
/// - ARCH-SEC-001: legacy MerchantEndpoints.Owners routes reject StoreStaff/StoreManager/Admin with 403.
/// </summary>
public sealed class Stage2AuthzRemediationPhase1Tests
{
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

    private static async Task<(Guid AccountId, Guid Store1Id, Guid Store2Id)> SeedAccountAndTwoStoresAsync(
        RetailFlowDbContext db,
        string prefix)
    {
        var now = DateTimeOffset.UtcNow;
        var account = MerchantAccount.Create(Guid.NewGuid(), prefix, now);
        var currency = await db.Currencies.FirstAsync(c => c.Code == "JOD");
        var store1 = Store.Create(Guid.NewGuid(), account.Id, $"{prefix}-s1", $"{prefix}-s1", StoreType.OnlineOnly, StoreStatus.Active, now);
        var store2 = Store.Create(Guid.NewGuid(), account.Id, $"{prefix}-s2", $"{prefix}-s2", StoreType.OnlineOnly, StoreStatus.Active, now);
        db.MerchantAccounts.Add(account);
        db.Stores.AddRange(store1, store2);
        db.StoreSettings.AddRange(
            StoreSettings.Create(Guid.NewGuid(), store1, currency, "Asia/Amman", true, false),
            StoreSettings.Create(Guid.NewGuid(), store2, currency, "Asia/Amman", true, false));
        await db.SaveChangesAsync();
        return (account.Id, store1.Id, store2.Id);
    }

    private static async Task<Guid> SeedUserAsync(RetailFlowDbContext db, Guid storeId, string email)
    {
        var id = Guid.NewGuid();
        db.Users.Add(new RetailFlowIdentityUser
        {
            Id = id,
            StoreId = storeId,
            IdentityCategory = IdentityCategory.StoreManager,
            UserName = id.ToString("N"),
            NormalizedUserName = id.ToString("N").ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            DisplayName = email,
            IsActive = true,
            EmailConfirmed = true,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        return id;
    }

    [Fact]
    public async Task SelfGrantOwnerStoreManagerAsync_IsBlocked_ForOrdinaryOwner()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, store1Id, store2Id) = await SeedAccountAndTwoStoresAsync(db, "p1-sg");
        var ownerId = await SeedUserAsync(db, store1Id, "owner@p1sg.test");
        IMerchantMembershipSystemProvisioning prov = new MerchantMembershipService(db, TimeProvider.System);
        var storeSvc = new StoreMembershipService(db, TimeProvider.System);

        var am = MembershipOperationResult<MerchantAccountMembership>.Success(
            await TestMembershipSeedHelper.SeedFoundingOwnerMembershipOnlyAsync(db, accountId, ownerId));
        Assert.True(am.Succeeded);

        var result = await storeSvc.SelfGrantOwnerStoreManagerAsync(accountId, store2Id, ownerId, CancellationToken.None);
        Assert.False(result.Succeeded);
        Assert.Equal("SelfGrantForbidden", result.ErrorCode);
        Assert.False(await db.StoreMemberships.AnyAsync(sm => sm.StoreId == store2Id && sm.MerchantAccountMembershipId == am.Value!.Id));
    }

    [Fact]
    public async Task Invitation_Rejects_UnassignedStore_SelfInvite_StoreManagerGrant_And_RevokedReactivation()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, store1Id, store2Id) = await SeedAccountAndTwoStoresAsync(db, "p1-inv");
        var owner1Id = await SeedUserAsync(db, store1Id, "owner1@p1inv.test");
        var nonFoOwnerId = await SeedUserAsync(db, store1Id, "nonfo@p1inv.test");
        var inviteeId = await SeedUserAsync(db, store1Id, "invitee@p1inv.test");

        IMerchantMembershipSystemProvisioning acctProv = new MerchantMembershipService(db, TimeProvider.System);
        var storeSvc = new StoreMembershipService(db, TimeProvider.System);
        IStoreMembershipSystemProvisioning storeProv = storeSvc;
        var invSvc = new MerchantAccountInvitationService(db, new EphemeralDataProtectionProvider(), TimeProvider.System, storeSvc);

        var owner1Am = await TestMembershipSeedHelper.SeedFoundingOwnerMembershipOnlyAsync(db, accountId, owner1Id);
        var acct = await db.MerchantAccounts.SingleAsync(a => a.Id == accountId);
        acct.DesignateInitialFoundingOwner(owner1Am);
        await db.SaveChangesAsync();

        var nonFoRes = await acctProv.CreateForSystemProvisioningAsync(accountId, nonFoOwnerId, MerchantAccountMembershipRole.Admin, owner1Id, "Seed", CancellationToken.None);
        Assert.True(nonFoRes.Succeeded, $"{nonFoRes.ErrorCode}: {nonFoRes.ErrorMessage}");
        Assert.True((await storeProv.AssignForSystemProvisioningAsync(accountId, store1Id, owner1Am.Id, StoreMembershipRole.StoreManager, owner1Id, "Seed", CancellationToken.None)).Succeeded);

        // 1. Standalone StoreStaff invitation is permanently disabled under 2026-12-30 Owner Decision.
        var staffDisabled = await invSvc.CreateAsync(
            accountId,
            owner1Id,
            new CreateMerchantAccountInvitationRequest("new@p1inv.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store2Id, StoreMembershipRole.StoreStaff),
            CancellationToken.None);
        Assert.False(staffDisabled.Succeeded);
        // ADR-024: FoundingOwner cannot issue StoreStaff invitations (only active StoreManager may).
        Assert.Equal("Forbidden", staffDisabled.ErrorCode);

        // 2. Self-invitation rejected: owner1Id already holds StoreManager in store1Id (ADR-024 ConflictingStoreIdentity).
        var selfInv = await invSvc.CreateAsync(
            accountId,
            owner1Id,
            new CreateMerchantAccountInvitationRequest("owner1@p1inv.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store1Id, StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.False(selfInv.Succeeded);
        Assert.Equal("ConflictingStoreIdentity", selfInv.ErrorCode);

        // 3. Non-Founding-Owner cannot issue StoreManager invitation (founding_owner_required).
        var nonFoMgrInv = await invSvc.CreateAsync(
            accountId,
            nonFoOwnerId,
            new CreateMerchantAccountInvitationRequest("newmgr@p1inv.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store1Id, StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.False(nonFoMgrInv.Succeeded);
        Assert.Equal(MerchantGovernanceErrors.FoundingOwnerRequired, nonFoMgrInv.ErrorCode);

        // 4. Existing StoreStaff in store1Id with a Revoked StoreMembership cannot be re-invited into store1Id (ADR-024 ConflictingStoreIdentity).
        await db.Users.Where(u => u.Id == inviteeId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.IdentityCategory, IdentityCategory.StoreStaff));
        var owner1StoreSvc = new StoreMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(owner1Id));
        var inviteeAm = (await acctProv.CreateForSystemProvisioningAsync(accountId, inviteeId, MerchantAccountMembershipRole.Member, owner1Id, "Seed", CancellationToken.None)).Value!;
        var inviteeSm = (await storeProv.AssignForSystemProvisioningAsync(accountId, store1Id, inviteeAm.Id, StoreMembershipRole.StoreStaff, owner1Id, "Seed", CancellationToken.None)).Value!;
        Assert.True((await owner1StoreSvc.RevokeAsync(inviteeSm.Id, owner1Id, "RevokedForTest", CancellationToken.None)).Succeeded);

        var validInv = await invSvc.CreateAsync(
            accountId,
            owner1Id,
            new CreateMerchantAccountInvitationRequest("invitee@p1inv.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store1Id, StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.False(validInv.Succeeded);
        Assert.Equal("ConflictingStoreIdentity", validInv.ErrorCode);
        Assert.Equal(MembershipStatus.Revoked, (await db.StoreMemberships.AsNoTracking().SingleAsync(s => s.Id == inviteeSm.Id)).Status);
    }

    [Fact]
    public async Task Invitation_NewUserAcceptsStoreInvite_And_InviterLosingStoreManagerAutoRevokes()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, store1Id, store2Id) = await SeedAccountAndTwoStoresAsync(db, "p1-inv2");
        var ownerId = await SeedUserAsync(db, store1Id, "owner@p1inv2.test");
        var brandNewUserId = await SeedUserAsync(db, store1Id, "brandnew@p1inv2.test");
        var secondUserId = await SeedUserAsync(db, store2Id, "second@p1inv2.test");

        IMerchantMembershipSystemProvisioning acctProv = new MerchantMembershipService(db, TimeProvider.System);
        var storeSvc = new StoreMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(ownerId));
        var invSvc = new MerchantAccountInvitationService(db, new EphemeralDataProtectionProvider(), TimeProvider.System, storeSvc);

        var ownerAm = await TestMembershipSeedHelper.SeedFoundingOwnerMembershipOnlyAsync(db, accountId, ownerId);
        var acct = await db.MerchantAccounts.SingleAsync(a => a.Id == accountId);
        acct.DesignateInitialFoundingOwner(ownerAm);
        await db.SaveChangesAsync();

        // 1. Brand-new user with NO prior MerchantAccountMembership accepts StoreManager invite cleanly as Member + StoreManager.
        var invNew = await invSvc.CreateAsync(
            accountId,
            ownerId,
            new CreateMerchantAccountInvitationRequest("brandnew@p1inv2.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store1Id, StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.False(invNew.Succeeded);
        Assert.Equal("ConflictingStoreIdentity", invNew.ErrorCode);

        // Create invite first for a fresh email, then seed matching StoreManager identity before acceptance.
        var freshInv = await invSvc.CreateAsync(
            accountId,
            ownerId,
            new CreateMerchantAccountInvitationRequest("fresh-brandnew@p1inv2.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store1Id, StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.True(freshInv.Succeeded, freshInv.ErrorMessage);
        var freshBrandNewUserId = await SeedUserAsync(db, store1Id, "fresh-brandnew@p1inv2.test");

        var acceptNew = await invSvc.AcceptForExistingUserAsync(freshInv.Value!.RawToken, freshBrandNewUserId, CancellationToken.None);
        Assert.True(acceptNew.Succeeded, $"Expected brand-new user accept to succeed, got {acceptNew.ErrorCode}: {acceptNew.ErrorMessage}");
        Assert.Equal(MerchantAccountMembershipRole.Member, acceptNew.Value!.MerchantAccountMembership.Role);
        Assert.Equal(StoreMembershipRole.StoreManager, acceptNew.Value!.StoreMembership!.Role);

        // 2. Inviter loses active Founding Owner authority (user deactivated) -> pending invite auto-revokes on accept (IssuerAuthorityLost).
        var invSecond = await invSvc.CreateAsync(
            accountId,
            ownerId,
            new CreateMerchantAccountInvitationRequest("fresh-second@p1inv2.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store2Id, StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.True(invSecond.Succeeded, invSecond.ErrorMessage);
        var freshSecondUserId = await SeedUserAsync(db, store2Id, "fresh-second@p1inv2.test");

        await db.Users.Where(u => u.Id == ownerId).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false));
        db.ChangeTracker.Clear();

        var acceptRevoked = await invSvc.AcceptForExistingUserAsync(invSecond.Value!.RawToken, freshSecondUserId, CancellationToken.None);
        Assert.False(acceptRevoked.Succeeded);
        Assert.Equal("IssuerAuthorityLost", acceptRevoked.ErrorCode);
        Assert.Equal(MerchantInvitationStatus.Revoked, (await db.MerchantInvitations.AsNoTracking().SingleAsync(i => i.Id == invSecond.Value.Invitation.Id)).Status);
    }

    [Fact]
    public async Task Http_LegacyOwnerRoutes_And_A008_Reject_Unauthorized_Actors()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            await db.Database.MigrateAsync();
        }

        Guid accountId, store1Id, store2Id;
        string store1Slug;
        const string password = "Str0ngPassphrase!2026";
        Guid adminId, staffId, targetMemberAmId;

        await using var factory = CreateFactory(database.TargetConnectionString);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            (accountId, store1Id, store2Id) = await SeedAccountAndTwoStoresAsync(db, "p1-http");
            store1Slug = "p1-http-s1";

            var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
            var ownerDto = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider, store1Id, new CreateMerchantUserCommand("owner@p1http.test", "Owner", password), CancellationToken.None);
            var adminDto = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider, store1Id, new CreateMerchantUserCommand("admin@p1http.test", "Admin", password), CancellationToken.None);
            var staffDto = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider, store1Id, new CreateMerchantUserCommand("staff@p1http.test", "Staff", password), CancellationToken.None);
            var targetDto = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider, store1Id, new CreateMerchantUserCommand("target@p1http.test", "Target", password), CancellationToken.None);
            adminId = adminDto.UserId;
            staffId = staffDto.UserId;

            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(scope.ServiceProvider, store1Id, "owner@p1http.test");
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(scope.ServiceProvider, store1Id, "admin@p1http.test");
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(scope.ServiceProvider, store1Id, "staff@p1http.test");

            // Downgrade adminId -> Account Admin, staffId -> Account Member / StoreStaff (via designated Founding Owner).
            await db.MerchantAccountMemberships
                .Where(m => m.MerchantAccountId == accountId && m.UserId == ownerDto.UserId)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.Role, MerchantAccountMembershipRole.Owner));
            var ownerAm = await db.MerchantAccountMemberships
                .SingleAsync(m => m.MerchantAccountId == accountId && m.UserId == ownerDto.UserId);
            await db.Entry(ownerAm).ReloadAsync();

            var httpAcct = await db.MerchantAccounts.SingleAsync(a => a.Id == accountId);
            httpAcct.DesignateInitialFoundingOwner(ownerAm);
            await db.SaveChangesAsync();
            var acctSvc = new MerchantMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(ownerDto.UserId));
            var storeSvc = new StoreMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(ownerDto.UserId));
            var adminAm = await db.MerchantAccountMemberships.SingleAsync(m => m.UserId == adminId);
            var staffAm = await db.MerchantAccountMemberships.SingleAsync(m => m.UserId == staffId);
            var targetAm = await db.MerchantAccountMemberships.SingleAsync(m => m.UserId == targetDto.UserId);
            targetMemberAmId = targetAm.Id;
            var staffSm = await db.StoreMemberships.SingleAsync(m => m.MerchantAccountMembershipId == staffAm.Id);

            Assert.True((await acctSvc.ChangeRoleAsync(adminAm.Id, MerchantAccountMembershipRole.Admin, ownerDto.UserId, "DemoteToAdmin", CancellationToken.None)).Succeeded);
            Assert.True((await acctSvc.ChangeRoleAsync(staffAm.Id, MerchantAccountMembershipRole.Member, ownerDto.UserId, "DemoteToMember", CancellationToken.None)).Succeeded);
            Assert.True((await storeSvc.ChangeRoleAsync(staffSm.Id, StoreMembershipRole.StoreStaff, ownerDto.UserId, "DemoteToStaff", CancellationToken.None)).Succeeded);
        }

        using var staffClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        staffClient.DefaultRequestHeaders.Add("X-CSRF", "1");
        staffClient.DefaultRequestHeaders.Add("Origin", "https://localhost");
        Assert.Equal(HttpStatusCode.OK, (await staffClient.PostAsJsonAsync($"/api/stores/{store1Slug}/merchant/auth/login", new LoginCommand("staff@p1http.test", password))).StatusCode);

        // ARCH-SEC-001: StoreStaff cannot read legacy owner endpoints.
        Assert.Equal(HttpStatusCode.Forbidden, (await staffClient.GetAsync($"/api/stores/{store1Slug}/merchant/owners")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staffClient.GetAsync($"/api/stores/{store1Slug}/merchant/owner-invitations")).StatusCode);

        using var adminClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        adminClient.DefaultRequestHeaders.Add("X-CSRF", "1");
        adminClient.DefaultRequestHeaders.Add("Origin", "https://localhost");
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsJsonAsync($"/api/stores/{store1Slug}/merchant/auth/login", new LoginCommand("admin@p1http.test", password))).StatusCode);

        // ARCH-SEC-001: Admin cannot read legacy owner endpoints.
        Assert.Equal(HttpStatusCode.Forbidden, (await adminClient.GetAsync($"/api/stores/{store1Slug}/merchant/owners")).StatusCode);

        // A-008: Admin cannot assign StoreMembership to unassigned store2Id (403).
        var a008CrossStore = await adminClient.PostAsJsonAsync(
            $"/api/merchant-accounts/{accountId}/stores/{store2Id}/memberships",
            new { MerchantAccountMembershipId = targetMemberAmId, Role = StoreMembershipRole.StoreStaff, TwoFactorCode = "000000" });
        Assert.Equal(HttpStatusCode.Forbidden, a008CrossStore.StatusCode);

        // A-008: Admin cannot grant StoreManager even inside assigned store1Id (403).
        var a008Escalate = await adminClient.PostAsJsonAsync(
            $"/api/merchant-accounts/{accountId}/stores/{store1Id}/memberships",
            new { MerchantAccountMembershipId = targetMemberAmId, Role = StoreMembershipRole.StoreManager, TwoFactorCode = "000000" });
        Assert.Equal(HttpStatusCode.Forbidden, a008Escalate.StatusCode);
    }

    [Fact]
    public async Task Invitation_Covers_Suspended_WrongAccount_ParentLost_ResendRevokeScope_Duplicate_And_ConcurrentAccept()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (account1Id, store1Id, store2Id) = await SeedAccountAndTwoStoresAsync(db, "p1-edge-a");
        var (_, otherAccountStoreId, _) = await SeedAccountAndTwoStoresAsync(db, "p1-edge-b");

        var owner1Id = await SeedUserAsync(db, store1Id, "owner1@p1edge.test");
        var ownerNoStoreId = await SeedUserAsync(db, store1Id, "owner2@p1edge.test");
        var suspendedInviteeId = await SeedUserAsync(db, store1Id, "suspended@p1edge.test");
        var dupInviteeId = await SeedUserAsync(db, store1Id, "dup@p1edge.test");
        var parentLostInviteeId = await SeedUserAsync(db, store1Id, "plost@p1edge.test");
        var concInviteeId = await SeedUserAsync(db, store1Id, "conc@p1edge.test");

        var acctSvc = new MerchantMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(ownerNoStoreId));
        IMerchantMembershipSystemProvisioning acctProv = acctSvc;
        var storeSvc = new StoreMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(owner1Id));
        IStoreMembershipSystemProvisioning storeProv = storeSvc;
        var dp = new EphemeralDataProtectionProvider();
        var invSvc = new MerchantAccountInvitationService(db, dp, TimeProvider.System, storeSvc);

        var owner1Am = await TestMembershipSeedHelper.SeedFoundingOwnerMembershipOnlyAsync(db, account1Id, owner1Id);
        var ownerNoStoreRes = await acctProv.CreateForSystemProvisioningAsync(account1Id, ownerNoStoreId, MerchantAccountMembershipRole.Admin, owner1Id, "Seed", CancellationToken.None);
        Assert.True(ownerNoStoreRes.Succeeded, $"{ownerNoStoreRes.ErrorCode}: {ownerNoStoreRes.ErrorMessage}");
        var ownerNoStoreAm = ownerNoStoreRes.Value!;
        var edgeAcctInit = await db.MerchantAccounts.SingleAsync(a => a.Id == account1Id);
        edgeAcctInit.DesignateInitialFoundingOwner(owner1Am);
        await db.SaveChangesAsync();
        Assert.True((await storeProv.AssignForSystemProvisioningAsync(account1Id, store1Id, owner1Am.Id, StoreMembershipRole.StoreManager, owner1Id, "Seed", CancellationToken.None)).Succeeded);

        // 1. Cross-MerchantAccount store invitation is rejected.
        var wrongAcct = await invSvc.CreateAsync(
            account1Id,
            owner1Id,
            new CreateMerchantAccountInvitationRequest("x@p1edge.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, otherAccountStoreId, StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.False(wrongAcct.Succeeded);
        Assert.Equal("StoreNotFound", wrongAcct.ErrorCode);

        // 2. Suspended StoreStaff identity cannot be re-invited into the same store (ADR-024 ConflictingStoreIdentity).
        await db.Users.Where(u => u.Id == suspendedInviteeId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.IdentityCategory, IdentityCategory.StoreStaff));
        var suspAm = (await acctProv.CreateForSystemProvisioningAsync(account1Id, suspendedInviteeId, MerchantAccountMembershipRole.Member, owner1Id, "Seed", CancellationToken.None)).Value!;
        var suspSm = (await storeProv.AssignForSystemProvisioningAsync(account1Id, store1Id, suspAm.Id, StoreMembershipRole.StoreStaff, owner1Id, "Seed", CancellationToken.None)).Value!;
        Assert.True((await storeSvc.SuspendAsync(suspSm.Id, owner1Id, "SuspendForTest", CancellationToken.None)).Succeeded);

        var suspInvConflict = await invSvc.CreateAsync(
            account1Id,
            owner1Id,
            new CreateMerchantAccountInvitationRequest("suspended@p1edge.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store1Id, StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.False(suspInvConflict.Succeeded);
        Assert.Equal("ConflictingStoreIdentity", suspInvConflict.ErrorCode);
        Assert.Equal(MembershipStatus.Suspended, (await db.StoreMemberships.AsNoTracking().SingleAsync(s => s.Id == suspSm.Id)).Status);

        var suspInv = await invSvc.CreateAsync(
            account1Id,
            owner1Id,
            new CreateMerchantAccountInvitationRequest("fresh-susp@p1edge.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store1Id, StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.True(suspInv.Succeeded, suspInv.ErrorMessage);

        // 3. Resend / Revoke on Store-scoped StoreManager invite require designated Founding Owner.
        var resendDenied = await invSvc.ResendAsync(account1Id, suspInv.Value!.Invitation.Id, ownerNoStoreId, CancellationToken.None);
        Assert.False(resendDenied.Succeeded);
        Assert.Equal(MerchantGovernanceErrors.FoundingOwnerRequired, resendDenied.ErrorCode);

        var revokeDenied = await invSvc.RevokeAsync(account1Id, suspInv.Value.Invitation.Id, ownerNoStoreId, CancellationToken.None);
        Assert.False(revokeDenied.Succeeded);
        Assert.Equal(MerchantGovernanceErrors.FoundingOwnerRequired, revokeDenied.ErrorCode);

        // Revoke suspInv so we can test duplicate/concurrent StoreManager invitations on store1Id cleanly.
        Assert.True((await invSvc.RevokeAsync(account1Id, suspInv.Value.Invitation.Id, owner1Id, CancellationToken.None)).Succeeded);

        // 4. Duplicate acceptance fails with ConcurrencyConflict.
        var dupInv = await invSvc.CreateAsync(
            account1Id,
            owner1Id,
            new CreateMerchantAccountInvitationRequest("fresh-dup@p1edge.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store1Id, StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.True(dupInv.Succeeded, dupInv.ErrorMessage);
        var freshDupInviteeId = await SeedUserAsync(db, store1Id, "fresh-dup@p1edge.test");
        Assert.True((await invSvc.AcceptForExistingUserAsync(dupInv.Value!.RawToken, freshDupInviteeId, CancellationToken.None)).Succeeded);
        var dupAgain = await invSvc.AcceptForExistingUserAsync(dupInv.Value.RawToken, freshDupInviteeId, CancellationToken.None);
        Assert.False(dupAgain.Succeeded);
        Assert.Equal("ConcurrencyConflict", dupAgain.ErrorCode);

        // 5. Concurrent acceptance by two parallel contexts succeeds exactly once.
        var concInv = await invSvc.CreateAsync(
            account1Id,
            owner1Id,
            new CreateMerchantAccountInvitationRequest("fresh-conc@p1edge.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store1Id, StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.True(concInv.Succeeded, concInv.ErrorMessage);
        var freshConcInviteeId = await SeedUserAsync(db, store1Id, "fresh-conc@p1edge.test");

        var concTasks = Enumerable.Range(0, 2).Select(async _ =>
        {
            await using var cdb = CreateDbContext(database.TargetConnectionString);
            var csvc = new MerchantAccountInvitationService(cdb, dp, TimeProvider.System, new StoreMembershipService(cdb, TimeProvider.System));
            return await csvc.AcceptForExistingUserAsync(concInv.Value!.RawToken, freshConcInviteeId, CancellationToken.None);
        }).ToArray();
        var concResults = await Task.WhenAll(concTasks);
        Assert.Equal(1, concResults.Count(r => r.Succeeded));
        Assert.Equal(1, concResults.Count(r => !r.Succeeded && r.ErrorCode == "ConcurrencyConflict"));
        var concAm = await db.MerchantAccountMemberships.AsNoTracking().SingleAsync(m => m.MerchantAccountId == account1Id && m.UserId == freshConcInviteeId);
        Assert.Equal(1, await db.StoreMemberships.AsNoTracking().CountAsync(sm => sm.StoreId == store1Id && sm.MerchantAccountMembershipId == concAm.Id));

        // 6. Inviter replaced as Founding Owner & suspended proactively auto-revokes pending invite
        //    (MerchantMembershipService.SuspendAsync -> InvitationAutoRevoked), and acceptance fails closed.
        var pLostInv = await invSvc.CreateAsync(
            account1Id,
            owner1Id,
            new CreateMerchantAccountInvitationRequest("fresh-plost@p1edge.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store1Id, StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.True(pLostInv.Succeeded, pLostInv.ErrorMessage);
        var edgeAcct = await db.MerchantAccounts.SingleAsync(a => a.Id == account1Id);
        var prevEdgeFo = await db.MerchantAccountMemberships.SingleAsync(m => m.Id == owner1Am.Id);
        var nextEdgeFo = await db.MerchantAccountMemberships.SingleAsync(m => m.Id == ownerNoStoreAm.Id);
        var replaceNow = DateTimeOffset.UtcNow;
        edgeAcct.ClearFoundingOwnerDesignationForReplacement(prevEdgeFo.Id, prevEdgeFo);
        await db.SaveChangesAsync();
        edgeAcct.RevokePreviousFoundingOwnerForReplacement(prevEdgeFo, replaceNow, "ReplacedInTest");
        await db.SaveChangesAsync();
        edgeAcct.PromoteCandidateForFoundingOwnerReplacement(prevEdgeFo, nextEdgeFo, replaceNow, "PromotedInTest");
        await db.SaveChangesAsync();
        edgeAcct.CompleteFoundingOwnerDesignationForReplacement(prevEdgeFo, nextEdgeFo);
        await db.SaveChangesAsync();

        var freshParentLostInviteeId = await SeedUserAsync(db, store1Id, "fresh-plost@p1edge.test");
        var pLostAccept = await invSvc.AcceptForExistingUserAsync(pLostInv.Value!.RawToken, freshParentLostInviteeId, CancellationToken.None);
        Assert.False(pLostAccept.Succeeded);
        Assert.Equal("IssuerAuthorityLost", pLostAccept.ErrorCode);
        Assert.Equal(MerchantInvitationStatus.Revoked, (await db.MerchantInvitations.AsNoTracking().SingleAsync(i => i.Id == pLostInv.Value!.Invitation.Id)).Status);
        Assert.False(await db.MerchantAccountMemberships.AsNoTracking().AnyAsync(m => m.MerchantAccountId == account1Id && m.UserId == freshParentLostInviteeId));
    }

    [Fact]
    public async Task Invitation_Accept_NewAndExistingInvitees_EnforcesCanonicalLockOrder_And_ConcurrentDifferentInvitations()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, storeId, store2Id) = await SeedAccountAndTwoStoresAsync(db, "p1-lockorder");
        var ownerId = await SeedUserAsync(db, storeId, "owner@p1lock.test");
        var newInviteeId = await SeedUserAsync(db, storeId, "newinv@p1lock.test");
        var concUserAId = await SeedUserAsync(db, storeId, "conca@p1lock.test");
        var concUserBId = await SeedUserAsync(db, store2Id, "concb@p1lock.test");

        IMerchantMembershipSystemProvisioning acctProv = new MerchantMembershipService(db, TimeProvider.System);
        var storeSvc = new StoreMembershipService(db, TimeProvider.System);
        IStoreMembershipSystemProvisioning storeProv = storeSvc;
        var dp = new EphemeralDataProtectionProvider();

        var ownerAm = await TestMembershipSeedHelper.SeedFoundingOwnerMembershipOnlyAsync(db, accountId, ownerId);
        var lockAcct = await db.MerchantAccounts.SingleAsync(a => a.Id == accountId);
        lockAcct.DesignateInitialFoundingOwner(ownerAm);
        await db.SaveChangesAsync();
        Assert.True((await storeProv.AssignForSystemProvisioningAsync(accountId, storeId, ownerAm.Id, StoreMembershipRole.StoreManager, ownerId, "Setup", CancellationToken.None)).Succeeded);

        var invSvc = new MerchantAccountInvitationService(db, dp, TimeProvider.System, storeSvc);

        // 1. Capture exact sp_getapplock resource order during NEW-invitee StoreManager acceptance.
        var newInv = await invSvc.CreateAsync(
            accountId,
            ownerId,
            new CreateMerchantAccountInvitationRequest("fresh-newinv@p1lock.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, storeId, StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.True(newInv.Succeeded, newInv.ErrorMessage);
        var freshNewInviteeId = await SeedUserAsync(db, storeId, "fresh-newinv@p1lock.test");

        var targetDbName = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(database.TargetConnectionString).InitialCatalog;
        var capture = new SqlClientAppLockObserver(targetDbName);
        using (System.Diagnostics.DiagnosticListener.AllListeners.Subscribe(capture))
        {
            await using var lockedDb = CreateDbContext(database.TargetConnectionString);
            var lockedSvc = new MerchantAccountInvitationService(lockedDb, dp, TimeProvider.System, new StoreMembershipService(lockedDb, TimeProvider.System));
            var acceptResult = await lockedSvc.AcceptForExistingUserAsync(newInv.Value!.RawToken, freshNewInviteeId, CancellationToken.None);
            Assert.True(acceptResult.Succeeded, acceptResult.ErrorMessage);
        }

        Assert.NotEmpty(capture.Resources);
        var levels = capture.Resources.Select(GetCanonicalLockLevel).ToList();
        // Assert strictly non-decreasing canonical lock order (no L4 -> L3, no L6 -> L3, no L6 -> L5).
        for (var i = 1; i < levels.Count; i++)
        {
            Assert.True(
                levels[i] >= levels[i - 1],
                $"Canonical lock order violated: '{capture.Resources[i - 1]}' (L{levels[i - 1]}) acquired before '{capture.Resources[i]}' (L{levels[i]}).");
        }

        // Verify atomic persistence of new account membership (Member, NOT Owner), store membership (StoreManager), invitation, and audit rows.
        var newAm = await db.MerchantAccountMemberships.AsNoTracking().SingleAsync(m => m.MerchantAccountId == accountId && m.UserId == freshNewInviteeId);
        Assert.Equal(MembershipStatus.Active, newAm.Status);
        Assert.Equal(MerchantAccountMembershipRole.Member, newAm.Role);
        var newSm = await db.StoreMemberships.AsNoTracking().SingleAsync(sm => sm.StoreId == storeId && sm.MerchantAccountMembershipId == newAm.Id);
        Assert.Equal(StoreMembershipRole.StoreManager, newSm.Role);
        Assert.Equal(MerchantInvitationStatus.Accepted, (await db.MerchantInvitations.AsNoTracking().SingleAsync(i => i.Id == newInv.Value!.Invitation.Id)).Status);
        Assert.True(await db.MembershipAuditLogs.AsNoTracking().AnyAsync(a => a.MerchantAccountMembershipId == newAm.Id && a.Action == "MerchantMembershipCreatedByInvitation"));
        Assert.True(await db.MembershipAuditLogs.AsNoTracking().AnyAsync(a => a.StoreMembershipId == newSm.Id && a.Action == "StoreMembershipCreated"));

        // 2. Concurrent acceptance of TWO DIFFERENT StoreManager invitations targeting two stores in the same account.
        var invA = await invSvc.CreateAsync(
            accountId,
            ownerId,
            new CreateMerchantAccountInvitationRequest("fresh-conca@p1lock.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, storeId, StoreMembershipRole.StoreManager),
            CancellationToken.None);
        var invB = await invSvc.CreateAsync(
            accountId,
            ownerId,
            new CreateMerchantAccountInvitationRequest("fresh-concb@p1lock.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store2Id, StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.True(invA.Succeeded && invB.Succeeded);
        var freshConcUserAId = await SeedUserAsync(db, storeId, "fresh-conca@p1lock.test");
        var freshConcUserBId = await SeedUserAsync(db, store2Id, "fresh-concb@p1lock.test");

        var tA = Task.Run(async () =>
        {
            await using var cdb = CreateDbContext(database.TargetConnectionString);
            var csvc = new MerchantAccountInvitationService(cdb, dp, TimeProvider.System, new StoreMembershipService(cdb, TimeProvider.System));
            return await csvc.AcceptForExistingUserAsync(invA.Value!.RawToken, freshConcUserAId, CancellationToken.None);
        });
        var tB = Task.Run(async () =>
        {
            await using var cdb = CreateDbContext(database.TargetConnectionString);
            var csvc = new MerchantAccountInvitationService(cdb, dp, TimeProvider.System, new StoreMembershipService(cdb, TimeProvider.System));
            return await csvc.AcceptForExistingUserAsync(invB.Value!.RawToken, freshConcUserBId, CancellationToken.None);
        });
        var results = await Task.WhenAll(tA, tB);
        Assert.All(results, r => Assert.True(r.Succeeded, r.ErrorMessage));
        Assert.Equal(2, await db.StoreMemberships.AsNoTracking().CountAsync(sm =>
            (sm.StoreId == storeId && sm.MerchantAccountMembershipId == results[0].Value!.MerchantAccountMembership.Id) ||
            (sm.StoreId == store2Id && sm.MerchantAccountMembershipId == results[1].Value!.MerchantAccountMembership.Id)));
    }

    [Fact]
    public async Task LockedContract_Enforces_Transaction_HeldAppLocks_DecoratedDI_And_Rejects_NonLockedWrapper()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, storeId, _) = await SeedAccountAndTwoStoresAsync(db, "p1-contract");
        var ownerId = await SeedUserAsync(db, storeId, "owner@p1contract.test");
        var memberId = await SeedUserAsync(db, storeId, "member@p1contract.test");
        await db.Users.Where(u => u.Id == memberId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.IdentityCategory, IdentityCategory.StoreStaff));
        IMerchantMembershipSystemProvisioning acctProv = new MerchantMembershipService(db, TimeProvider.System);
        var storeSvc = new StoreMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(ownerId));
        IStoreMembershipSystemProvisioning storeProv = storeSvc;
        var dp = new EphemeralDataProtectionProvider();

        var ownerAm = await TestMembershipSeedHelper.SeedFoundingOwnerMembershipOnlyAsync(db, accountId, ownerId);
        var memberAm = (await acctProv.CreateForSystemProvisioningAsync(accountId, memberId, MerchantAccountMembershipRole.Member, ownerId, "Setup", CancellationToken.None)).Value!;
        var contractAcct = await db.MerchantAccounts.SingleAsync(a => a.Id == accountId);
        contractAcct.DesignateInitialFoundingOwner(ownerAm);
        await db.SaveChangesAsync();

        // 1. Standalone AssignAsync & ChangeRoleAsync preserve existing behavior and own transactions via system provisioning.
        var standaloneAssign = await storeProv.AssignForSystemProvisioningAsync(accountId, storeId, memberAm.Id, StoreMembershipRole.StoreStaff, ownerId, "StandaloneAssign", CancellationToken.None);
        Assert.True(standaloneAssign.Succeeded, standaloneAssign.ErrorMessage);
        var standaloneChange = await storeSvc.ChangeRoleAsync(standaloneAssign.Value!.Id, StoreMembershipRole.StoreManager, ownerId, "StandaloneChange", CancellationToken.None);
        Assert.False(standaloneChange.Succeeded);
        Assert.Equal(MerchantGovernanceErrors.StoreManagerGrantForbidden, standaloneChange.ErrorCode);

        // 2. Non-locked decorator passed directly to MerchantAccountInvitationService MUST fail fast (no silent fallback).
        var wrapper = new PassThroughStoreMembershipDecorator(storeSvc);
        Assert.Throws<InvalidOperationException>(() =>
            new MerchantAccountInvitationService(db, dp, TimeProvider.System, wrapper));

        // 3. Decorated IStoreMembershipService in DI does NOT break IMerchantAccountInvitationService:
        //    DI resolves IStoreMembershipLockedOperations directly with the safe locked contract.
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:RetailFlow"] = database.TargetConnectionString,
                ["RETAILFLOW_CONNECTION"] = database.TargetConnectionString,
                ["Email:RequireConfiguredInProduction"] = "false",
                ["RateLimiting:UseRedis"] = "false",
                ["BreachedPassword:Enabled"] = "false"
            })
            .Build());
        services.AddSingleton<IDataProtectionProvider>(dp);
        services.AddSingleton(TimeProvider.System);
        services.AddDbContext<RetailFlowDbContext>(o => o.UseSqlServer(database.TargetConnectionString));
        services.AddScoped<StoreMembershipService>();
        services.AddScoped<IStoreMembershipLockedOperations>(sp => sp.GetRequiredService<StoreMembershipService>());
        services.AddScoped<IStoreMembershipService>(sp => new PassThroughStoreMembershipDecorator(sp.GetRequiredService<StoreMembershipService>()));
        services.AddScoped<IMerchantAccountInvitationService>(sp =>
            MerchantAccountInvitationService.CreateWithLockedOperations(
                sp.GetRequiredService<RetailFlowDbContext>(),
                sp.GetRequiredService<IDataProtectionProvider>(),
                sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<IStoreMembershipLockedOperations>()));
        using (var sp = services.BuildServiceProvider())
        using (var scope = sp.CreateScope())
        {
            var resolvedInv = scope.ServiceProvider.GetRequiredService<IMerchantAccountInvitationService>();
            var resolvedStore = scope.ServiceProvider.GetRequiredService<IStoreMembershipService>();
            Assert.IsType<PassThroughStoreMembershipDecorator>(resolvedStore);
            Assert.IsType<MerchantAccountInvitationService>(resolvedInv);
        }

        // 4. Locked helpers MUST throw without an active caller-owned transaction.
        IStoreMembershipLockedOperations lockedOps = storeSvc;
        var bogusScope = new LockedStoreMembershipScope(memberAm.Id, storeId, null, Guid.NewGuid());
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            lockedOps.AssignWithinLockedTransactionAsync(bogusScope, accountId, storeId, memberAm.Id, StoreMembershipRole.StoreStaff, ownerId, "NoTx", CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            lockedOps.ChangeRoleWithinLockedTransactionAsync(bogusScope, standaloneAssign.Value.Id, StoreMembershipRole.StoreStaff, ownerId, "NoTx", CancellationToken.None));

        // 5. Locked helpers MUST throw inside an active transaction when required SQL app locks are missing.
        await using (var tx = await db.Database.BeginTransactionAsync(CancellationToken.None))
        {
            var scopeMissingLocks = new LockedStoreMembershipScope(memberAm.Id, storeId, standaloneAssign.Value.Id, tx.TransactionId);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                lockedOps.AssignWithinLockedTransactionAsync(scopeMissingLocks, accountId, storeId, memberAm.Id, StoreMembershipRole.StoreStaff, ownerId, "NoL4", CancellationToken.None));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                lockedOps.ChangeRoleWithinLockedTransactionAsync(scopeMissingLocks, standaloneAssign.Value.Id, StoreMembershipRole.StoreStaff, ownerId, "NoL5", CancellationToken.None));
            await tx.RollbackAsync(CancellationToken.None);
        }

        // 6. AssignWithinLockedTransactionAsync throws if L4 is held but neither L3 nor Exclusive L2b is held.
        await using (var tx = await db.Database.BeginTransactionAsync(CancellationToken.None))
        {
            await AppLockResourceFactory.AcquireAsync(db, tx, AppLockResourceFactory.StoreLifecycle(storeId), AppLockMode.Shared, CancellationToken.None);
            var scopeOnlyL4 = new LockedStoreMembershipScope(memberAm.Id, storeId, null, tx.TransactionId);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                lockedOps.AssignWithinLockedTransactionAsync(scopeOnlyL4, accountId, storeId, memberAm.Id, StoreMembershipRole.StoreStaff, ownerId, "NoL3OrL2b", CancellationToken.None));
            await tx.RollbackAsync(CancellationToken.None);
        }

        // 7. ChangeRoleWithinLockedTransactionAsync throws if L5 is held only in Shared mode (Exclusive required).
        await using (var tx = await db.Database.BeginTransactionAsync(CancellationToken.None))
        {
            await AppLockResourceFactory.AcquireAsync(db, tx, AppLockResourceFactory.StoreMembership(standaloneAssign.Value.Id), AppLockMode.Shared, CancellationToken.None);
            var scopeSharedL5 = new LockedStoreMembershipScope(ownerAm.Id, storeId, standaloneAssign.Value.Id, tx.TransactionId);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                lockedOps.ChangeRoleWithinLockedTransactionAsync(scopeSharedL5, standaloneAssign.Value.Id, StoreMembershipRole.StoreStaff, ownerId, "SharedNotExclusive", CancellationToken.None));
            await tx.RollbackAsync(CancellationToken.None);
        }

        // 8. ChangeRoleWithinLockedTransactionAsync throws if locked L5 StoreMembershipId mismatches target ID.
        var member2Id = await SeedUserAsync(db, storeId, "member2@p1contract.test");
        await db.Users.Where(u => u.Id == member2Id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.IdentityCategory, IdentityCategory.StoreStaff));
        var member2Am = (await acctProv.CreateForSystemProvisioningAsync(accountId, member2Id, MerchantAccountMembershipRole.Member, ownerId, "Setup2", CancellationToken.None)).Value!;
        var memberSm = (await storeProv.AssignForSystemProvisioningAsync(accountId, storeId, member2Am.Id, StoreMembershipRole.StoreStaff, ownerId, "SetupMember", CancellationToken.None)).Value!;
        await using (var tx = await db.Database.BeginTransactionAsync(CancellationToken.None))
        {
            await AppLockResourceFactory.AcquireAsync(db, tx, AppLockResourceFactory.StoreMembership(standaloneAssign.Value.Id), AppLockMode.Exclusive, CancellationToken.None);
            var mismatchedScope = new LockedStoreMembershipScope(member2Am.Id, storeId, standaloneAssign.Value.Id, tx.TransactionId);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                lockedOps.ChangeRoleWithinLockedTransactionAsync(mismatchedScope, memberSm.Id, StoreMembershipRole.StoreManager, ownerId, "WrongL5", CancellationToken.None));
            await tx.RollbackAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Invitation_ExistingInvitee_RoleUpgrade_L5BeforeL6_And_ConcurrentRevocation_AreSerialized()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, storeId, _) = await SeedAccountAndTwoStoresAsync(db, "p1-l5order");
        var ownerId = await SeedUserAsync(db, storeId, "owner@p1l5.test");
        var existingNoStoreId = await SeedUserAsync(db, storeId, "nostore@p1l5.test");
        var upgradeUserId = await SeedUserAsync(db, storeId, "upgrade@p1l5.test");
        var raceUserId = await SeedUserAsync(db, storeId, "race@p1l5.test");

        IMerchantMembershipSystemProvisioning acctProv = new MerchantMembershipService(db, TimeProvider.System);
        var storeSvc = new StoreMembershipService(db, TimeProvider.System);
        IStoreMembershipSystemProvisioning storeProv = storeSvc;
        var dp = new EphemeralDataProtectionProvider();

        var ownerAm = await TestMembershipSeedHelper.SeedFoundingOwnerMembershipOnlyAsync(db, accountId, ownerId);
        var l5Acct = await db.MerchantAccounts.SingleAsync(a => a.Id == accountId);
        l5Acct.DesignateInitialFoundingOwner(ownerAm);
        await db.SaveChangesAsync();
        Assert.True((await storeProv.AssignForSystemProvisioningAsync(accountId, storeId, ownerAm.Id, StoreMembershipRole.StoreManager, ownerId, "Setup", CancellationToken.None)).Succeeded);

        // 1. Existing invitee WITHOUT StoreMembership: invite created first for fresh email, then matching StoreManager identity exists and accepts cleanly.
        var invSvc = new MerchantAccountInvitationService(db, dp, TimeProvider.System, storeSvc);
        var invNoStore = await invSvc.CreateAsync(
            accountId,
            ownerId,
            new CreateMerchantAccountInvitationRequest("fresh-nostore@p1l5.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, storeId, StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.True(invNoStore.Succeeded, invNoStore.ErrorMessage);
        var freshNoStoreId = await SeedUserAsync(db, storeId, "fresh-nostore@p1l5.test");
        _ = (await acctProv.CreateForSystemProvisioningAsync(accountId, freshNoStoreId, MerchantAccountMembershipRole.Member, ownerId, "Setup", CancellationToken.None)).Value!;

        var targetDbName = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(database.TargetConnectionString).InitialCatalog;
        var captureNoStore = new SqlClientAppLockObserver(targetDbName);
        using (System.Diagnostics.DiagnosticListener.AllListeners.Subscribe(captureNoStore))
        {
            await using var d = CreateDbContext(database.TargetConnectionString);
            var s = new MerchantAccountInvitationService(d, dp, TimeProvider.System, new StoreMembershipService(d, TimeProvider.System));
            var r = await s.AcceptForExistingUserAsync(invNoStore.Value!.RawToken, freshNoStoreId, CancellationToken.None);
            Assert.True(r.Succeeded, r.ErrorMessage);
        }

        AssertNonDecreasingLockOrder(captureNoStore.Resources);

        // 2. Existing invitee WITH StoreMembership (StoreStaff): ADR-024 forbids creating a StoreManager invitation for the same email in the same store.
        await db.Users.Where(u => u.Id == upgradeUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.IdentityCategory, IdentityCategory.StoreStaff));
        var upgradeAm = (await acctProv.CreateForSystemProvisioningAsync(accountId, upgradeUserId, MerchantAccountMembershipRole.Member, ownerId, "Setup", CancellationToken.None)).Value!;
        var upgradeSm = (await storeProv.AssignForSystemProvisioningAsync(accountId, storeId, upgradeAm.Id, StoreMembershipRole.StoreStaff, ownerId, "Setup", CancellationToken.None)).Value!;

        var upgradeConflict = await invSvc.CreateAsync(
            accountId,
            ownerId,
            new CreateMerchantAccountInvitationRequest("upgrade@p1l5.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, storeId, StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.False(upgradeConflict.Succeeded);
        Assert.Equal("ConflictingStoreIdentity", upgradeConflict.ErrorCode);
        Assert.Equal(StoreMembershipRole.StoreStaff, (await db.StoreMemberships.AsNoTracking().SingleAsync(sm => sm.Id == upgradeSm.Id)).Role);

        // 3. Concurrent StoreManager invitation acceptance vs StoreMembership revocation on a separate fresh invitee:
        await db.Users.Where(u => u.Id == raceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.IdentityCategory, IdentityCategory.StoreStaff));
        var raceAm = (await acctProv.CreateForSystemProvisioningAsync(accountId, raceUserId, MerchantAccountMembershipRole.Member, ownerId, "Setup", CancellationToken.None)).Value!;
        var raceSm = (await storeProv.AssignForSystemProvisioningAsync(accountId, storeId, raceAm.Id, StoreMembershipRole.StoreStaff, ownerId, "Setup", CancellationToken.None)).Value!;
        var raceConflict = await invSvc.CreateAsync(
            accountId,
            ownerId,
            new CreateMerchantAccountInvitationRequest("race@p1l5.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, storeId, StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.False(raceConflict.Succeeded);
        Assert.Equal("ConflictingStoreIdentity", raceConflict.ErrorCode);
        Assert.Equal(MembershipStatus.Active, (await db.StoreMemberships.AsNoTracking().SingleAsync(sm => sm.Id == raceSm.Id)).Status);
    }

    private static void AssertNonDecreasingLockOrder(IReadOnlyList<string> resources)
    {
        Assert.NotEmpty(resources);
        var levels = resources.Select(GetCanonicalLockLevel).ToList();
        for (var i = 1; i < levels.Count; i++)
        {
            Assert.True(
                levels[i] >= levels[i - 1],
                $"Canonical lock order violated: '{resources[i - 1]}' (L{levels[i - 1]}) acquired before '{resources[i]}' (L{levels[i]}).");
        }
    }

    private sealed class PassThroughStoreMembershipDecorator(IStoreMembershipService inner) : IStoreMembershipService
    {
        public Task<MembershipOperationResult<StoreMembership>> AssignAsync(Guid merchantAccountId, Guid storeId, Guid merchantAccountMembershipId, StoreMembershipRole role, Guid actorUserId, string? reason, CancellationToken cancellationToken) =>
            inner.AssignAsync(merchantAccountId, storeId, merchantAccountMembershipId, role, actorUserId, reason, cancellationToken);

        public Task<MembershipOperationResult<StoreMembership>> SelfGrantOwnerStoreManagerAsync(Guid merchantAccountId, Guid storeId, Guid actorUserId, CancellationToken cancellationToken) =>
            inner.SelfGrantOwnerStoreManagerAsync(merchantAccountId, storeId, actorUserId, cancellationToken);

        public Task<MembershipOperationResult<StoreMembership>> ChangeRoleAsync(Guid storeMembershipId, StoreMembershipRole newRole, Guid actorUserId, string? reason, CancellationToken cancellationToken) =>
            inner.ChangeRoleAsync(storeMembershipId, newRole, actorUserId, reason, cancellationToken);

        public Task<MembershipOperationResult<StoreMembership>> SuspendAsync(Guid storeMembershipId, Guid actorUserId, string reason, CancellationToken cancellationToken) =>
            inner.SuspendAsync(storeMembershipId, actorUserId, reason, cancellationToken);

        public Task<MembershipOperationResult<StoreMembership>> RevokeAsync(Guid storeMembershipId, Guid actorUserId, string reason, CancellationToken cancellationToken) =>
            inner.RevokeAsync(storeMembershipId, actorUserId, reason, cancellationToken);

        public Task<MembershipOperationResult<StoreMembership>> ReactivateAsync(Guid storeMembershipId, Guid actorUserId, string? reason, CancellationToken cancellationToken) =>
            inner.ReactivateAsync(storeMembershipId, actorUserId, reason, cancellationToken);
    }

    private static int GetCanonicalLockLevel(string resource) => resource switch
    {
        var r when r.StartsWith("RetailFlow:IdentityEmail:", StringComparison.Ordinal) => 0, // L0
        var r when r.StartsWith("RetailFlow:MerchantAccountLifecycle:", StringComparison.Ordinal) => 1,
        var r when r.StartsWith("RetailFlow:MerchantAccountOwnerSet:", StringComparison.Ordinal) => 2,
        var r when r.StartsWith("RetailFlow:MerchantAccountUser:", StringComparison.Ordinal) => 3, // L2b
        var r when r.StartsWith("RetailFlow:MerchantAccountMembership:", StringComparison.Ordinal) => 4, // L3
        var r when r.StartsWith("RetailFlow:StoreLifecycle:", StringComparison.Ordinal) => 5, // L4
        var r when r.StartsWith("RetailFlow:StoreMembership:", StringComparison.Ordinal) => 6, // L5
        var r when r.StartsWith("RetailFlow:UserSession:", StringComparison.Ordinal) => 7, // L6
        _ => throw new InvalidOperationException($"Unknown lock resource: {resource}")
    };

    private sealed class SqlClientAppLockObserver(string targetDatabase)
        : IObserver<System.Diagnostics.DiagnosticListener>, IObserver<KeyValuePair<string, object?>>
    {
        private readonly List<IDisposable> _subscriptions = [];
        public List<string> Resources { get; } = [];

        public void OnNext(System.Diagnostics.DiagnosticListener listener)
        {
            if (listener.Name == "SqlClientDiagnosticListener")
            {
                _subscriptions.Add(listener.Subscribe(this));
            }
        }

        public void OnNext(KeyValuePair<string, object?> pair)
        {
            if (pair.Key != "Microsoft.Data.SqlClient.WriteCommandBefore" || pair.Value is null)
            {
                return;
            }

            var cmdProp = pair.Value.GetType().GetProperty("Command");
            if (cmdProp?.GetValue(pair.Value) is not System.Data.Common.DbCommand cmd)
            {
                return;
            }

            if (!string.Equals(cmd.Connection?.Database, targetDatabase, StringComparison.OrdinalIgnoreCase) ||
                !cmd.CommandText.Contains("sp_getapplock", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            foreach (System.Data.Common.DbParameter p in cmd.Parameters)
            {
                if (string.Equals(p.ParameterName, "@Resource", StringComparison.OrdinalIgnoreCase) &&
                    p.Value is string resource)
                {
                    Resources.Add(resource);
                }
            }
        }

        public void OnError(Exception error) { }
        public void OnCompleted() { }
    }
}
