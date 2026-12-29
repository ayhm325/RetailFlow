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
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, store1Id, store2Id) = await SeedAccountAndTwoStoresAsync(db, "p1-sg");
        var ownerId = await SeedUserAsync(db, store1Id, "owner@p1sg.test");
        var acctSvc = new MerchantMembershipService(db, TimeProvider.System);
        var storeSvc = new StoreMembershipService(db, TimeProvider.System);

        var am = await acctSvc.CreateAsync(accountId, ownerId, MerchantAccountMembershipRole.Owner, ownerId, "Seed", CancellationToken.None);
        Assert.True(am.Succeeded);

        var result = await storeSvc.SelfGrantOwnerStoreManagerAsync(accountId, store2Id, ownerId, CancellationToken.None);
        Assert.False(result.Succeeded);
        Assert.Equal("SelfGrantForbidden", result.ErrorCode);
        Assert.False(await db.StoreMemberships.AnyAsync(sm => sm.StoreId == store2Id && sm.MerchantAccountMembershipId == am.Value!.Id));
    }

    [Fact]
    public async Task Invitation_Rejects_UnassignedStore_SelfInvite_StoreManagerGrant_And_RevokedReactivation()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, store1Id, store2Id) = await SeedAccountAndTwoStoresAsync(db, "p1-inv");
        var owner1Id = await SeedUserAsync(db, store1Id, "owner1@p1inv.test");
        var inviteeId = await SeedUserAsync(db, store1Id, "invitee@p1inv.test");

        var acctSvc = new MerchantMembershipService(db, TimeProvider.System);
        var storeSvc = new StoreMembershipService(db, TimeProvider.System);
        var invSvc = new MerchantAccountInvitationService(db, new EphemeralDataProtectionProvider(), TimeProvider.System, storeSvc);

        var owner1Am = (await acctSvc.CreateAsync(accountId, owner1Id, MerchantAccountMembershipRole.Owner, owner1Id, "Seed", CancellationToken.None)).Value!;
        Assert.True((await storeSvc.AssignAsync(accountId, store1Id, owner1Am.Id, StoreMembershipRole.StoreManager, owner1Id, "Seed", CancellationToken.None)).Succeeded);

        // 1. Unassigned store (store2Id) rejected.
        var unassigned = await invSvc.CreateAsync(
            accountId,
            owner1Id,
            new CreateMerchantAccountInvitationRequest("new@p1inv.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store2Id, StoreMembershipRole.StoreStaff),
            CancellationToken.None);
        Assert.False(unassigned.Succeeded);
        Assert.Equal("Forbidden", unassigned.ErrorCode);

        // 2. Self-invitation rejected.
        var selfInv = await invSvc.CreateAsync(
            accountId,
            owner1Id,
            new CreateMerchantAccountInvitationRequest("owner1@p1inv.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store1Id, StoreMembershipRole.StoreStaff),
            CancellationToken.None);
        Assert.False(selfInv.Succeeded);
        Assert.Equal("SelfInvitationForbidden", selfInv.ErrorCode);

        // 3. Granting StoreManager via store invitation rejected.
        var mgrInv = await invSvc.CreateAsync(
            accountId,
            owner1Id,
            new CreateMerchantAccountInvitationRequest("newmgr@p1inv.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store1Id, StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.False(mgrInv.Succeeded);
        Assert.Equal("StoreManagerGrantForbidden", mgrInv.ErrorCode);

        // 4. Valid StoreStaff invite succeeds; if invitee already has a Revoked StoreMembership, acceptance MUST fail closed.
        var inviteeAm = (await acctSvc.CreateAsync(accountId, inviteeId, MerchantAccountMembershipRole.Member, owner1Id, "Seed", CancellationToken.None)).Value!;
        var inviteeSm = (await storeSvc.AssignAsync(accountId, store1Id, inviteeAm.Id, StoreMembershipRole.StoreStaff, owner1Id, "Seed", CancellationToken.None)).Value!;
        Assert.True((await storeSvc.RevokeAsync(inviteeSm.Id, owner1Id, "RevokedForTest", CancellationToken.None)).Succeeded);

        var validInv = await invSvc.CreateAsync(
            accountId,
            owner1Id,
            new CreateMerchantAccountInvitationRequest("invitee@p1inv.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store1Id, StoreMembershipRole.StoreStaff),
            CancellationToken.None);
        Assert.True(validInv.Succeeded, $"Expected valid StoreStaff invite, got {validInv.ErrorCode}: {validInv.ErrorMessage}");

        var accept = await invSvc.AcceptForExistingUserAsync(validInv.Value!.RawToken, inviteeId, CancellationToken.None);
        Assert.False(accept.Succeeded);
        Assert.Equal("StoreMembershipRevoked", accept.ErrorCode);
        Assert.Equal(MembershipStatus.Revoked, (await db.StoreMemberships.AsNoTracking().SingleAsync(s => s.Id == inviteeSm.Id)).Status);
    }

    [Fact]
    public async Task Invitation_NewUserAcceptsStoreInvite_And_InviterLosingStoreManagerAutoRevokes()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, store1Id, _) = await SeedAccountAndTwoStoresAsync(db, "p1-inv2");
        var ownerId = await SeedUserAsync(db, store1Id, "owner@p1inv2.test");
        var brandNewUserId = await SeedUserAsync(db, store1Id, "brandnew@p1inv2.test");
        var secondUserId = await SeedUserAsync(db, store1Id, "second@p1inv2.test");

        var acctSvc = new MerchantMembershipService(db, TimeProvider.System);
        var storeSvc = new StoreMembershipService(db, TimeProvider.System);
        var invSvc = new MerchantAccountInvitationService(db, new EphemeralDataProtectionProvider(), TimeProvider.System, storeSvc);

        var ownerAm = (await acctSvc.CreateAsync(accountId, ownerId, MerchantAccountMembershipRole.Owner, ownerId, "Seed", CancellationToken.None)).Value!;
        var ownerSm = (await storeSvc.AssignAsync(accountId, store1Id, ownerAm.Id, StoreMembershipRole.StoreManager, ownerId, "Seed", CancellationToken.None)).Value!;

        // 1. Brand-new user with NO prior MerchantAccountMembership accepts StoreStaff invite cleanly.
        var invNew = await invSvc.CreateAsync(
            accountId,
            ownerId,
            new CreateMerchantAccountInvitationRequest("brandnew@p1inv2.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store1Id, StoreMembershipRole.StoreStaff),
            CancellationToken.None);
        Assert.True(invNew.Succeeded);

        var acceptNew = await invSvc.AcceptForExistingUserAsync(invNew.Value!.RawToken, brandNewUserId, CancellationToken.None);
        Assert.True(acceptNew.Succeeded, $"Expected brand-new user accept to succeed, got {acceptNew.ErrorCode}: {acceptNew.ErrorMessage}");
        Assert.Equal(StoreMembershipRole.StoreStaff, acceptNew.Value!.StoreMembership!.Role);

        // 2. Inviter loses StoreManager on store1Id (demoted to StoreStaff) -> pending invite auto-revokes on accept (IssuerAuthorityLost).
        var invSecond = await invSvc.CreateAsync(
            accountId,
            ownerId,
            new CreateMerchantAccountInvitationRequest("second@p1inv2.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store1Id, StoreMembershipRole.StoreStaff),
            CancellationToken.None);
        Assert.True(invSecond.Succeeded);

        Assert.True((await storeSvc.ChangeRoleAsync(ownerSm.Id, StoreMembershipRole.StoreStaff, ownerId, "DemoteInviter", CancellationToken.None)).Succeeded);

        var acceptRevoked = await invSvc.AcceptForExistingUserAsync(invSecond.Value!.RawToken, secondUserId, CancellationToken.None);
        Assert.False(acceptRevoked.Succeeded);
        Assert.Equal("IssuerAuthorityLost", acceptRevoked.ErrorCode);
    }

    [Fact]
    public async Task Http_LegacyOwnerRoutes_And_A008_Reject_Unauthorized_Actors()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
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
            var ownerDto = await auth.CreateMerchantOwnerAsync(store1Id, new CreateMerchantUserCommand("owner@p1http.test", "Owner", password), CancellationToken.None);
            var adminDto = await auth.CreateMerchantOwnerAsync(store1Id, new CreateMerchantUserCommand("admin@p1http.test", "Admin", password), CancellationToken.None);
            var staffDto = await auth.CreateMerchantOwnerAsync(store1Id, new CreateMerchantUserCommand("staff@p1http.test", "Staff", password), CancellationToken.None);
            var targetDto = await auth.CreateMerchantOwnerAsync(store1Id, new CreateMerchantUserCommand("target@p1http.test", "Target", password), CancellationToken.None);
            adminId = adminDto.UserId;
            staffId = staffDto.UserId;

            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(scope.ServiceProvider, store1Id, "owner@p1http.test");
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(scope.ServiceProvider, store1Id, "admin@p1http.test");
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(scope.ServiceProvider, store1Id, "staff@p1http.test");

            // Downgrade adminId -> Account Admin, staffId -> Account Member / StoreStaff.
            var acctSvc = new MerchantMembershipService(db, TimeProvider.System);
            var storeSvc = new StoreMembershipService(db, TimeProvider.System);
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
        Assert.Equal(HttpStatusCode.OK, (await staffClient.PostAsJsonAsync($"/api/stores/{store1Slug}/auth/login", new LoginCommand("staff@p1http.test", password))).StatusCode);

        // ARCH-SEC-001: StoreStaff cannot read legacy owner endpoints.
        Assert.Equal(HttpStatusCode.Forbidden, (await staffClient.GetAsync($"/api/stores/{store1Slug}/merchant/owners")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staffClient.GetAsync($"/api/stores/{store1Slug}/merchant/owner-invitations")).StatusCode);

        using var adminClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        adminClient.DefaultRequestHeaders.Add("X-CSRF", "1");
        adminClient.DefaultRequestHeaders.Add("Origin", "https://localhost");
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsJsonAsync($"/api/stores/{store1Slug}/auth/login", new LoginCommand("admin@p1http.test", password))).StatusCode);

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
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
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

        var acctSvc = new MerchantMembershipService(db, TimeProvider.System);
        var storeSvc = new StoreMembershipService(db, TimeProvider.System);
        var dp = new EphemeralDataProtectionProvider();
        var invSvc = new MerchantAccountInvitationService(db, dp, TimeProvider.System, storeSvc);

        var owner1Am = (await acctSvc.CreateAsync(account1Id, owner1Id, MerchantAccountMembershipRole.Owner, owner1Id, "Seed", CancellationToken.None)).Value!;
        var ownerNoStoreAm = (await acctSvc.CreateAsync(account1Id, ownerNoStoreId, MerchantAccountMembershipRole.Owner, owner1Id, "Seed", CancellationToken.None)).Value!;
        Assert.True((await storeSvc.AssignAsync(account1Id, store1Id, owner1Am.Id, StoreMembershipRole.StoreManager, owner1Id, "Seed", CancellationToken.None)).Succeeded);

        // 1. Cross-MerchantAccount store invitation is rejected.
        var wrongAcct = await invSvc.CreateAsync(
            account1Id,
            owner1Id,
            new CreateMerchantAccountInvitationRequest("x@p1edge.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, otherAccountStoreId, StoreMembershipRole.StoreStaff),
            CancellationToken.None);
        Assert.False(wrongAcct.Succeeded);
        Assert.Equal("StoreNotFound", wrongAcct.ErrorCode);

        // 2. Suspended StoreMembership must NOT be silently reactivated on acceptance.
        var suspAm = (await acctSvc.CreateAsync(account1Id, suspendedInviteeId, MerchantAccountMembershipRole.Member, owner1Id, "Seed", CancellationToken.None)).Value!;
        var suspSm = (await storeSvc.AssignAsync(account1Id, store1Id, suspAm.Id, StoreMembershipRole.StoreStaff, owner1Id, "Seed", CancellationToken.None)).Value!;
        Assert.True((await storeSvc.SuspendAsync(suspSm.Id, owner1Id, "SuspendForTest", CancellationToken.None)).Succeeded);

        var suspInv = await invSvc.CreateAsync(
            account1Id,
            owner1Id,
            new CreateMerchantAccountInvitationRequest("suspended@p1edge.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store1Id, StoreMembershipRole.StoreStaff),
            CancellationToken.None);
        Assert.True(suspInv.Succeeded);

        // 3. Resend / Revoke on Store-scoped invite require active StoreManager on target store.
        var resendDenied = await invSvc.ResendAsync(account1Id, suspInv.Value!.Invitation.Id, ownerNoStoreId, CancellationToken.None);
        Assert.False(resendDenied.Succeeded);
        Assert.Equal("Forbidden", resendDenied.ErrorCode);

        var revokeDenied = await invSvc.RevokeAsync(account1Id, suspInv.Value.Invitation.Id, ownerNoStoreId, CancellationToken.None);
        Assert.False(revokeDenied.Succeeded);
        Assert.Equal("Forbidden", revokeDenied.ErrorCode);

        var suspAccept = await invSvc.AcceptForExistingUserAsync(suspInv.Value.RawToken, suspendedInviteeId, CancellationToken.None);
        Assert.False(suspAccept.Succeeded);
        Assert.Equal("StoreMembershipRevoked", suspAccept.ErrorCode);
        Assert.Equal(MembershipStatus.Suspended, (await db.StoreMemberships.AsNoTracking().SingleAsync(s => s.Id == suspSm.Id)).Status);
        Assert.Equal(MerchantInvitationStatus.Pending, (await db.MerchantInvitations.AsNoTracking().SingleAsync(i => i.Id == suspInv.Value.Invitation.Id)).Status);

        // 4. Duplicate acceptance fails with ConcurrencyConflict.
        var dupInv = await invSvc.CreateAsync(
            account1Id,
            owner1Id,
            new CreateMerchantAccountInvitationRequest("dup@p1edge.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store1Id, StoreMembershipRole.StoreStaff),
            CancellationToken.None);
        Assert.True(dupInv.Succeeded);
        Assert.True((await invSvc.AcceptForExistingUserAsync(dupInv.Value!.RawToken, dupInviteeId, CancellationToken.None)).Succeeded);
        var dupAgain = await invSvc.AcceptForExistingUserAsync(dupInv.Value.RawToken, dupInviteeId, CancellationToken.None);
        Assert.False(dupAgain.Succeeded);
        Assert.Equal("ConcurrencyConflict", dupAgain.ErrorCode);

        // 5. Concurrent acceptance by two parallel contexts succeeds exactly once.
        var concInv = await invSvc.CreateAsync(
            account1Id,
            owner1Id,
            new CreateMerchantAccountInvitationRequest("conc@p1edge.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store1Id, StoreMembershipRole.StoreStaff),
            CancellationToken.None);
        Assert.True(concInv.Succeeded);

        var concTasks = Enumerable.Range(0, 2).Select(async _ =>
        {
            await using var cdb = CreateDbContext(database.TargetConnectionString);
            var csvc = new MerchantAccountInvitationService(cdb, dp, TimeProvider.System, new StoreMembershipService(cdb, TimeProvider.System));
            return await csvc.AcceptForExistingUserAsync(concInv.Value!.RawToken, concInviteeId, CancellationToken.None);
        }).ToArray();
        var concResults = await Task.WhenAll(concTasks);
        Assert.Equal(1, concResults.Count(r => r.Succeeded));
        Assert.Equal(1, concResults.Count(r => !r.Succeeded && r.ErrorCode == "ConcurrencyConflict"));
        var concAm = await db.MerchantAccountMemberships.AsNoTracking().SingleAsync(m => m.MerchantAccountId == account1Id && m.UserId == concInviteeId);
        Assert.Equal(1, await db.StoreMemberships.AsNoTracking().CountAsync(sm => sm.StoreId == store1Id && sm.MerchantAccountMembershipId == concAm.Id));

        // 6. Inviter losing parent MerchantAccountMembership proactively auto-revokes pending invite
        //    (MerchantMembershipService.SuspendAsync -> InvitationAutoRevoked), and acceptance fails closed.
        var pLostInv = await invSvc.CreateAsync(
            account1Id,
            owner1Id,
            new CreateMerchantAccountInvitationRequest("plost@p1edge.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store1Id, StoreMembershipRole.StoreStaff),
            CancellationToken.None);
        Assert.True(pLostInv.Succeeded);
        Assert.True((await acctSvc.SuspendAsync(owner1Am.Id, ownerNoStoreId, "ParentSuspendedForTest", CancellationToken.None)).Succeeded);
        Assert.Equal(MerchantInvitationStatus.Revoked, (await db.MerchantInvitations.AsNoTracking().SingleAsync(i => i.Id == pLostInv.Value!.Invitation.Id)).Status);
        Assert.True(await db.MembershipAuditLogs.AsNoTracking().AnyAsync(a =>
            a.MerchantAccountId == account1Id &&
            a.MerchantAccountMembershipId == owner1Am.Id &&
            a.Action == "InvitationAutoRevoked"));

        var pLostAccept = await invSvc.AcceptForExistingUserAsync(pLostInv.Value!.RawToken, parentLostInviteeId, CancellationToken.None);
        Assert.False(pLostAccept.Succeeded);
        Assert.Equal("ConcurrencyConflict", pLostAccept.ErrorCode);
        Assert.Equal(MerchantInvitationStatus.Revoked, (await db.MerchantInvitations.AsNoTracking().SingleAsync(i => i.Id == pLostInv.Value!.Invitation.Id)).Status);
        Assert.False(await db.MerchantAccountMemberships.AsNoTracking().AnyAsync(m => m.MerchantAccountId == account1Id && m.UserId == parentLostInviteeId));
    }

    [Fact]
    public async Task Invitation_Accept_NewAndExistingInvitees_EnforcesCanonicalLockOrder_And_ConcurrentDifferentInvitations()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, storeId, _) = await SeedAccountAndTwoStoresAsync(db, "p1-lockorder");
        var ownerId = await SeedUserAsync(db, storeId, "owner@p1lock.test");
        var newInviteeId = await SeedUserAsync(db, storeId, "newinv@p1lock.test");
        var concUserAId = await SeedUserAsync(db, storeId, "conca@p1lock.test");
        var concUserBId = await SeedUserAsync(db, storeId, "concb@p1lock.test");

        var acctSvc = new MerchantMembershipService(db, TimeProvider.System);
        var storeSvc = new StoreMembershipService(db, TimeProvider.System);
        var dp = new EphemeralDataProtectionProvider();

        var ownerAm = (await acctSvc.CreateAsync(accountId, ownerId, MerchantAccountMembershipRole.Owner, ownerId, "Setup", CancellationToken.None)).Value!;
        Assert.True((await storeSvc.AssignAsync(accountId, storeId, ownerAm.Id, StoreMembershipRole.StoreManager, ownerId, "Setup", CancellationToken.None)).Succeeded);

        var invSvc = new MerchantAccountInvitationService(db, dp, TimeProvider.System, storeSvc);

        // 1. Capture exact sp_getapplock resource order during NEW-invitee acceptance.
        var newInv = await invSvc.CreateAsync(
            accountId,
            ownerId,
            new CreateMerchantAccountInvitationRequest("newinv@p1lock.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, storeId, StoreMembershipRole.StoreStaff),
            CancellationToken.None);
        Assert.True(newInv.Succeeded);

        var targetDbName = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(database.TargetConnectionString).InitialCatalog;
        var capture = new SqlClientAppLockObserver(targetDbName);
        using (System.Diagnostics.DiagnosticListener.AllListeners.Subscribe(capture))
        {
            await using var lockedDb = CreateDbContext(database.TargetConnectionString);
            var lockedSvc = new MerchantAccountInvitationService(lockedDb, dp, TimeProvider.System, new StoreMembershipService(lockedDb, TimeProvider.System));
            var acceptResult = await lockedSvc.AcceptForExistingUserAsync(newInv.Value!.RawToken, newInviteeId, CancellationToken.None);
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

        // Verify atomic persistence of new account membership, store membership, invitation, and audit rows.
        var newAm = await db.MerchantAccountMemberships.AsNoTracking().SingleAsync(m => m.MerchantAccountId == accountId && m.UserId == newInviteeId);
        Assert.Equal(MembershipStatus.Active, newAm.Status);
        var newSm = await db.StoreMemberships.AsNoTracking().SingleAsync(sm => sm.StoreId == storeId && sm.MerchantAccountMembershipId == newAm.Id);
        Assert.Equal(StoreMembershipRole.StoreStaff, newSm.Role);
        Assert.Equal(MerchantInvitationStatus.Accepted, (await db.MerchantInvitations.AsNoTracking().SingleAsync(i => i.Id == newInv.Value!.Invitation.Id)).Status);
        Assert.True(await db.MembershipAuditLogs.AsNoTracking().AnyAsync(a => a.MerchantAccountMembershipId == newAm.Id && a.Action == "MerchantMembershipCreatedByInvitation"));
        Assert.True(await db.MembershipAuditLogs.AsNoTracking().AnyAsync(a => a.StoreMembershipId == newSm.Id && a.Action == "StoreMembershipCreated"));

        // 2. Concurrent acceptance of TWO DIFFERENT invitations targeting the same account and store.
        var invA = await invSvc.CreateAsync(
            accountId,
            ownerId,
            new CreateMerchantAccountInvitationRequest("conca@p1lock.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, storeId, StoreMembershipRole.StoreStaff),
            CancellationToken.None);
        var invB = await invSvc.CreateAsync(
            accountId,
            ownerId,
            new CreateMerchantAccountInvitationRequest("concb@p1lock.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, storeId, StoreMembershipRole.StoreStaff),
            CancellationToken.None);
        Assert.True(invA.Succeeded && invB.Succeeded);

        var tA = Task.Run(async () =>
        {
            await using var cdb = CreateDbContext(database.TargetConnectionString);
            var csvc = new MerchantAccountInvitationService(cdb, dp, TimeProvider.System, new StoreMembershipService(cdb, TimeProvider.System));
            return await csvc.AcceptForExistingUserAsync(invA.Value!.RawToken, concUserAId, CancellationToken.None);
        });
        var tB = Task.Run(async () =>
        {
            await using var cdb = CreateDbContext(database.TargetConnectionString);
            var csvc = new MerchantAccountInvitationService(cdb, dp, TimeProvider.System, new StoreMembershipService(cdb, TimeProvider.System));
            return await csvc.AcceptForExistingUserAsync(invB.Value!.RawToken, concUserBId, CancellationToken.None);
        });
        var results = await Task.WhenAll(tA, tB);
        Assert.All(results, r => Assert.True(r.Succeeded, r.ErrorMessage));
        Assert.Equal(2, await db.StoreMemberships.AsNoTracking().CountAsync(sm =>
            sm.StoreId == storeId &&
            (sm.MerchantAccountMembershipId == results[0].Value!.MerchantAccountMembership.Id ||
             sm.MerchantAccountMembershipId == results[1].Value!.MerchantAccountMembership.Id)));
    }

    private static int GetCanonicalLockLevel(string resource) => resource switch
    {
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
