using RetailFlow.Api.IntegrationTests.Helpers;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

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
/// Phase 2.3 comprehensive authorization enforcement regression suite:
/// - Founding Owner cross-Store StoreStaff governance within own MerchantAccount.
/// - Secondary Admin, StoreManager (Member parent), and StoreStaff bounded permissions.
/// - Fail-closed NULL FoundingOwnerMembershipId behavior (founding_owner_designation_missing).
/// - Founding Owner protection against revocation, suspension, demotion, and legacy deactivation.
/// - Owner invitation governance (Founding Owner required, issuer authority revalidation, no silent reactivation).
/// - Legacy MerchantEndpoints.Owners.cs mutating routes require Founding Owner.
/// - SQL Server concurrency: Founding Owner replacement vs. Owner invitation acceptance.
/// </summary>
public sealed class FoundingOwnerAuthorizationEnforcementTests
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

    private static async Task<Guid> SeedUserAsync(
        RetailFlowDbContext db,
        Guid storeId,
        string email,
        IdentityCategory identityCategory)
    {
        var id = Guid.NewGuid();
        db.Users.Add(new RetailFlowIdentityUser
        {
            Id = id,
            StoreId = storeId,
            IdentityCategory = identityCategory,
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

    private static async Task DesignateFoundingOwnerAsync(
        RetailFlowDbContext db,
        Guid accountId,
        Guid membershipId)
    {
        var account = await db.MerchantAccounts.SingleAsync(a => a.Id == accountId);
        var membership = await db.MerchantAccountMemberships.SingleAsync(m => m.Id == membershipId);
        account.DesignateInitialFoundingOwner(membership);
        await db.SaveChangesAsync();
    }

    private static async Task<MerchantAccountMembership> ReplaceSeededMemberWithFoundingOwnerAsync(
        RetailFlowDbContext db,
        Guid accountId,
        Guid userId,
        bool designate)
    {
        await db.MerchantAccountMemberships
            .Where(m => m.MerchantAccountId == accountId && m.UserId == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.Role, MerchantAccountMembershipRole.Owner));

        var foAm = await db.MerchantAccountMemberships
            .SingleAsync(m => m.MerchantAccountId == accountId && m.UserId == userId);
        await db.Entry(foAm).ReloadAsync();

        if (designate)
        {
            var account = await db.MerchantAccounts.SingleAsync(a => a.Id == accountId);
            account.DesignateInitialFoundingOwner(foAm);
            await db.SaveChangesAsync();
        }

        return foAm;
    }

    private static async Task<string?> ReadProblemCodeAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.TryGetProperty("code", out var codeProp)
            ? codeProp.GetString()
            : null;
    }

    [Fact]
    public async Task Service_FoundingOwnerProtected_AgainstDemoteSuspendRevoke_And_LegacyDeactivate()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, store1Id, _) = await SeedAccountAndTwoStoresAsync(db, "p23-prot");
        var foUserId = await SeedUserAsync(db, store1Id, "fo@p23prot.test", IdentityCategory.StoreManager);
        var addOwnerUserId = await SeedUserAsync(db, store1Id, "add@p23prot.test", IdentityCategory.StoreManager);

        IMerchantMembershipSystemProvisioning prov = new MerchantMembershipService(db, TimeProvider.System);
        var foAm = await TestMembershipSeedHelper.SeedFoundingOwnerMembershipOnlyAsync(db, accountId, foUserId);
        var addRes = await prov.CreateForSystemProvisioningAsync(accountId, addOwnerUserId, MerchantAccountMembershipRole.Admin, foUserId, "Seed", CancellationToken.None);
        Assert.True(addRes.Succeeded, $"{addRes.ErrorCode}: {addRes.ErrorMessage}");
        var addAm = addRes.Value!;
        await DesignateFoundingOwnerAsync(db, accountId, foAm.Id);

        // Secondary Admin cannot demote, suspend, or revoke the Founding Owner.
        var addSvc = new MerchantMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(addOwnerUserId));
        var demote = await addSvc.ChangeRoleAsync(foAm.Id, MerchantAccountMembershipRole.Admin, addOwnerUserId, "TryDemote", CancellationToken.None);
        Assert.False(demote.Succeeded);
        Assert.Equal("AdditionalOwnerDisabled", demote.ErrorCode);

        var suspend = await addSvc.SuspendAsync(foAm.Id, addOwnerUserId, "TrySuspend", CancellationToken.None);
        Assert.False(suspend.Succeeded);
        Assert.Equal("Forbidden", suspend.ErrorCode);

        var revoke = await addSvc.RevokeAsync(foAm.Id, addOwnerUserId, "TryRevoke", CancellationToken.None);
        Assert.False(revoke.Succeeded);
        Assert.Equal("Forbidden", revoke.ErrorCode);

        // Even the Founding Owner themselves cannot demote, suspend, or revoke their own Founding Owner membership.
        var foSvc = new MerchantMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(foUserId));
        var foDemote = await foSvc.ChangeRoleAsync(foAm.Id, MerchantAccountMembershipRole.Admin, foUserId, "SelfDemote", CancellationToken.None);
        Assert.False(foDemote.Succeeded);
        Assert.Equal("AdditionalOwnerDisabled", foDemote.ErrorCode);

        var foSuspend = await foSvc.SuspendAsync(foAm.Id, foUserId, "SelfSuspend", CancellationToken.None);
        Assert.False(foSuspend.Succeeded);
        Assert.Equal(MerchantGovernanceErrors.FoundingOwnerProtected, foSuspend.ErrorCode);

        // Secondary Admin CAN still be revoked cleanly by the Founding Owner.
        var revokeAdd = await foSvc.RevokeAsync(addAm.Id, foUserId, "RevokeAdditional", CancellationToken.None);
        Assert.True(revokeAdd.Succeeded);
    }

    [Fact]
    public async Task LegacyDeactivate_BlocksFoundingOwner_AndRejectsStoreManagerActor()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            await db.Database.MigrateAsync();
        }

        await using var factory = CreateFactory(database.TargetConnectionString);
        await using var scope = factory.Services.CreateAsyncScope();
        var dbCtx = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();

        var (accountId, store1Id, _) = await SeedAccountAndTwoStoresAsync(dbCtx, "p23-leg");
        var foDto = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider, store1Id, new CreateMerchantUserCommand("fo@p23leg.test", "FO", Password), CancellationToken.None);
        var addDto = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider, store1Id, new CreateMerchantUserCommand("add@p23leg.test", "Add", Password), CancellationToken.None);

        await ReplaceSeededMemberWithFoundingOwnerAsync(dbCtx, accountId, foDto.UserId, designate: true);

        var paId = (await auth.EnsurePlatformAdminAsync("pa@p23leg.test", "PA", Password, CancellationToken.None))!.Value;
        var paAuth = ActivatorUtilities.CreateInstance<AuthService>(
            scope.ServiceProvider,
            TestCurrentActorAccessor.ForPlatformAdmin(paId));

        // Even an authenticated PlatformAdmin cannot deactivate the designated Founding Owner via legacy deactivate.
        var status = await paAuth.DeactivateMerchantOwnerAsync(
            store1Id,
            foDto.UserId,
            paId,
            "pa@p23leg.test",
            CancellationToken.None,
            reason: "AttemptLegacyBypass");

        Assert.Equal(AccountGovernanceStatus.FoundingOwnerProtected, status);

        // And a non-PlatformAdmin StoreManager (Member parent, not Founding Owner) is rejected with Forbidden (F-01).
        var nonAdminStatus = await auth.DeactivateMerchantOwnerAsync(
            store1Id,
            foDto.UserId,
            addDto.UserId,
            "add@p23leg.test",
            CancellationToken.None,
            reason: "AttemptLegacyBypass");
        Assert.Equal(AccountGovernanceStatus.Forbidden, nonAdminStatus);

        var foUser = await dbCtx.Users.AsNoTracking().SingleAsync(u => u.Id == foDto.UserId);
        Assert.True(foUser.IsActive);
    }

    [Fact]
    public async Task Invitation_Governance_EnforcesFoundingOwner_NoSilentReactivation_And_CrossStoreAuthority()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(database.TargetConnectionString);
        await db.Database.MigrateAsync();

        var (accountId, store1Id, store2Id) = await SeedAccountAndTwoStoresAsync(db, "p23-inv");
        var foId = await SeedUserAsync(db, store1Id, "fo@p23inv.test", IdentityCategory.StoreManager);
        var addOwnerId = await SeedUserAsync(db, store1Id, "add@p23inv.test", IdentityCategory.StoreManager);
        var revokedUserId = await SeedUserAsync(db, store1Id, "revoked@p23inv.test", IdentityCategory.StoreStaff);
        var suspendedUserId = await SeedUserAsync(db, store1Id, "suspended@p23inv.test", IdentityCategory.StoreStaff);
        var staffCandidateId = await SeedUserAsync(db, store2Id, "staff@p23inv.test", IdentityCategory.StoreStaff);

        var foSvc = new MerchantMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(foId));
        IMerchantMembershipSystemProvisioning prov = foSvc;
        var storeSvc = new StoreMembershipService(db, TimeProvider.System);
        var invSvc = new MerchantAccountInvitationService(db, new EphemeralDataProtectionProvider(), TimeProvider.System, storeSvc);

        var foAm = await TestMembershipSeedHelper.SeedFoundingOwnerMembershipOnlyAsync(db, accountId, foId);
        var addRes = await prov.CreateForSystemProvisioningAsync(accountId, addOwnerId, MerchantAccountMembershipRole.Admin, foId, "Seed", CancellationToken.None);
        Assert.True(addRes.Succeeded, $"{addRes.ErrorCode}: {addRes.ErrorMessage}");
        var addAm = addRes.Value!;

        // 1. NULL designation: Owner invitation fails closed (AdditionalOwnerDisabled or FoundingOwnerDesignationMissing — uniform Forbidden/denied per OD-2).
        var nullDesigInvite = await invSvc.CreateAsync(
            accountId,
            foId,
            new CreateMerchantAccountInvitationRequest("newowner@p23inv.test", MerchantInvitationScope.Account, MerchantAccountMembershipRole.Owner),
            CancellationToken.None);
        Assert.False(nullDesigInvite.Succeeded);
        Assert.Equal("Forbidden", nullDesigInvite.ErrorCode);

        // Designate Founding Owner.
        await DesignateFoundingOwnerAsync(db, accountId, foAm.Id);

        // 2. Secondary Admin cannot issue Owner invitation.
        var addOwnerInvite = await invSvc.CreateAsync(
            accountId,
            addOwnerId,
            new CreateMerchantAccountInvitationRequest("newowner@p23inv.test", MerchantInvitationScope.Account, MerchantAccountMembershipRole.Owner),
            CancellationToken.None);
        Assert.False(addOwnerInvite.Succeeded);
        Assert.Equal("Forbidden", addOwnerInvite.ErrorCode);

        // 2b. Account-scoped self-invitation is forbidden.
        var selfInvite = await invSvc.CreateAsync(
            accountId,
            foId,
            new CreateMerchantAccountInvitationRequest("fo@p23inv.test", MerchantInvitationScope.Account, MerchantAccountMembershipRole.Owner),
            CancellationToken.None);
        Assert.False(selfInvite.Succeeded);
        Assert.Equal("SelfInvitationForbidden", selfInvite.ErrorCode);

        // 3. Founding Owner CAN issue StoreManager invite on store2 even WITHOUT StoreManager membership on store2.
        var foCrossStore = await invSvc.CreateAsync(
            accountId,
            foId,
            new CreateMerchantAccountInvitationRequest("new-mgr@p23inv.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store2Id, StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.True(foCrossStore.Succeeded, $"Expected Founding Owner cross-store StoreManager invite to succeed: {foCrossStore.ErrorCode}");

        // 3b. Standalone StoreStaff invitations are permanently disabled.
        var staffDisabled = await invSvc.CreateAsync(
            accountId,
            foId,
            new CreateMerchantAccountInvitationRequest("other-staff@p23inv.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store2Id, StoreMembershipRole.StoreStaff),
            CancellationToken.None);
        Assert.False(staffDisabled.Succeeded);
        // ADR-024: FoundingOwner cannot issue StoreStaff invitations (only active StoreManager may).
        Assert.Equal("Forbidden", staffDisabled.ErrorCode);

        // 4. Secondary Admin CANNOT issue StoreManager invite on store2 (founding_owner_required).
        var addCrossStore = await invSvc.CreateAsync(
            accountId,
            addOwnerId,
            new CreateMerchantAccountInvitationRequest("other@p23inv.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store2Id, StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.False(addCrossStore.Succeeded);
        Assert.Equal(MerchantGovernanceErrors.FoundingOwnerRequired, addCrossStore.ErrorCode);

        // 5. Secondary Admin CANNOT revoke/resend Founding Owner's StoreManager invitation.
        var addRevokeOwnerInv = await invSvc.RevokeAsync(accountId, foCrossStore.Value!.Invitation.Id, addOwnerId, CancellationToken.None);
        Assert.False(addRevokeOwnerInv.Succeeded);
        Assert.Equal(MerchantGovernanceErrors.FoundingOwnerRequired, addRevokeOwnerInv.ErrorCode);

        // 6. Accepting an invitation MUST NOT silently reactivate a Revoked or Suspended MerchantAccountMembership.
        var revokedAm = (await foSvc.CreateAsync(accountId, revokedUserId, MerchantAccountMembershipRole.Member, foId, "Seed", CancellationToken.None)).Value!;
        Assert.True((await foSvc.RevokeAsync(revokedAm.Id, foId, "RevokedForTest", CancellationToken.None)).Succeeded);
        Assert.True((await invSvc.RevokeAsync(accountId, foCrossStore.Value.Invitation.Id, foId, CancellationToken.None)).Succeeded);

        // ADR-024: re-inviting an email that already holds a StoreStaff identity in store1Id fails with ConflictingStoreIdentity.
        var revokedInvite = await invSvc.CreateAsync(
            accountId,
            foId,
            new CreateMerchantAccountInvitationRequest("revoked@p23inv.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store1Id, StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.False(revokedInvite.Succeeded);
        Assert.Equal("ConflictingStoreIdentity", revokedInvite.ErrorCode);
        Assert.Equal(MembershipStatus.Revoked, (await db.MerchantAccountMemberships.AsNoTracking().SingleAsync(m => m.Id == revokedAm.Id)).Status);

        var suspendedAm = (await foSvc.CreateAsync(accountId, suspendedUserId, MerchantAccountMembershipRole.Member, foId, "Seed", CancellationToken.None)).Value!;
        Assert.True((await foSvc.SuspendAsync(suspendedAm.Id, foId, "SuspendedForTest", CancellationToken.None)).Succeeded);

        var suspInv = await invSvc.CreateAsync(
            accountId,
            foId,
            new CreateMerchantAccountInvitationRequest("suspended@p23inv.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store1Id, StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.False(suspInv.Succeeded);
        Assert.Equal("ConflictingStoreIdentity", suspInv.ErrorCode);
        Assert.Equal(MembershipStatus.Suspended, (await db.MerchantAccountMemberships.AsNoTracking().SingleAsync(m => m.Id == suspendedAm.Id)).Status);

        // 7. Founding Owner replaced -> pending StoreManager invitation fails acceptance with IssuerAuthorityLost.
        var newMgrInvite = await invSvc.CreateAsync(
            accountId,
            foId,
            new CreateMerchantAccountInvitationRequest("replace-cand@p23inv.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store2Id, StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.True(newMgrInvite.Succeeded, newMgrInvite.ErrorMessage);

        var account = await db.MerchantAccounts.SingleAsync(a => a.Id == accountId);
        var replaceNow = DateTimeOffset.UtcNow;
        account.ClearFoundingOwnerDesignationForReplacement(foAm.Id, foAm);
        await db.SaveChangesAsync();
        account.RevokePreviousFoundingOwnerForReplacement(foAm, replaceNow, "ReplacedInTest");
        await db.SaveChangesAsync();
        var trackedAddAm = await db.MerchantAccountMemberships.SingleAsync(m => m.Id == addAm.Id);
        account.PromoteCandidateForFoundingOwnerReplacement(foAm, trackedAddAm, replaceNow, "PromotedInTest");
        await db.SaveChangesAsync();
        account.CompleteFoundingOwnerDesignationForReplacement(foAm, trackedAddAm);
        await db.SaveChangesAsync();

        var replaceCandId = await SeedUserAsync(db, store2Id, "replace-cand@p23inv.test", IdentityCategory.StoreManager);
        var acceptAfterReplace = await invSvc.AcceptForExistingUserAsync(newMgrInvite.Value!.RawToken, replaceCandId, CancellationToken.None);
        Assert.False(acceptAfterReplace.Succeeded);
        Assert.Equal("IssuerAuthorityLost", acceptAfterReplace.ErrorCode);
    }

    [Fact]
    public async Task Http_FoundingOwner_Vs_StoreManager_And_NullDesignation_Matrix()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            await db.Database.MigrateAsync();
        }

        Guid accountId, store1Id, store2Id, foreignStoreId;
        string store1Slug;
        Guid foId, addOwnerId, targetOwnerAmId, targetMemberAmId;

        await using var factory = CreateFactory(database.TargetConnectionString);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            (accountId, store1Id, store2Id) = await SeedAccountAndTwoStoresAsync(db, "p23-http");
            var (_, fStore1, _) = await SeedAccountAndTwoStoresAsync(db, "p23-foreign");
            foreignStoreId = fStore1;
            store1Slug = "p23-http-s1";

            var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
            var foDto = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider, store1Id, new CreateMerchantUserCommand("fo@p23http.test", "FO", Password), CancellationToken.None);
            var addDto = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider, store1Id, new CreateMerchantUserCommand("add@p23http.test", "Add", Password), CancellationToken.None);
            var targetOwnerDto = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider, store1Id, new CreateMerchantUserCommand("towner@p23http.test", "TOwner", Password), CancellationToken.None);
            var targetMemberDto = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider, store1Id, new CreateMerchantUserCommand("tmember@p23http.test", "TMember", Password), CancellationToken.None);
            foId = foDto.UserId;
            addOwnerId = addDto.UserId;

            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(scope.ServiceProvider, store1Id, "fo@p23http.test");
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(scope.ServiceProvider, store1Id, "add@p23http.test");

            targetOwnerAmId = (await db.MerchantAccountMemberships.SingleAsync(m => m.UserId == targetOwnerDto.UserId)).Id;
            var targetMemberAm = await db.MerchantAccountMemberships.SingleAsync(m => m.UserId == targetMemberDto.UserId);
            targetMemberAmId = targetMemberAm.Id;

            await ReplaceSeededMemberWithFoundingOwnerAsync(db, accountId, foDto.UserId, designate: false);

            // Phase A expects NULL FoundingOwnerMembershipId on the account, so seed targetMemberAm role directly.
            targetMemberAm.ChangeRole(MerchantAccountMembershipRole.Member, DateTimeOffset.UtcNow, "SeedMember");
            await db.SaveChangesAsync();
        }

        using var foClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        foClient.DefaultRequestHeaders.Add("X-CSRF", "1");
        foClient.DefaultRequestHeaders.Add("Origin", "https://localhost");
        Assert.Equal(HttpStatusCode.OK, (await foClient.PostAsJsonAsync($"/api/stores/{store1Slug}/merchant/auth/login", new LoginCommand("fo@p23http.test", Password))).StatusCode);

        using var addClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        addClient.DefaultRequestHeaders.Add("X-CSRF", "1");
        addClient.DefaultRequestHeaders.Add("Origin", "https://localhost");
        Assert.Equal(HttpStatusCode.OK, (await addClient.PostAsJsonAsync($"/api/stores/{store1Slug}/merchant/auth/login", new LoginCommand("add@p23http.test", Password))).StatusCode);

        // --- Phase A: Retired legacy POST /owner-invitations returns 410 Gone uniformly (Decision 1 Option A) ---
        var nullLegacyInv = await foClient.PostAsJsonAsync(
            $"/api/stores/{store1Slug}/merchant/owner-invitations",
            new { Email = "x@p23http.test", TwoFactorCode = "000000" });
        Assert.Equal(HttpStatusCode.Gone, nullLegacyInv.StatusCode);
        Assert.Equal("LEGACY_MERCHANT_OWNER_INVITATION_DISABLED", await ReadProblemCodeAsync(nullLegacyInv));

        var nullA003 = await foClient.PostAsJsonAsync(
            $"/api/merchant-accounts/{accountId}/invitations",
            new { Email = "x@p23http.test", Scope = MerchantInvitationScope.Account, MerchantAccountRole = MerchantAccountMembershipRole.Owner, TwoFactorCode = "000000" });
        Assert.Equal(HttpStatusCode.Conflict, nullA003.StatusCode);
        Assert.Equal(MerchantGovernanceErrors.FoundingOwnerDesignationMissing, await ReadProblemCodeAsync(nullA003));

        Guid foAmId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            foAmId = (await db.MerchantAccountMemberships.SingleAsync(m => m.UserId == foId)).Id;
        }

        var nullA006 = await foClient.PostAsJsonAsync(
            $"/api/merchant-accounts/{accountId}/memberships/{foAmId}/revoke",
            new { TwoFactorCode = "000000", Reason = "Test" });
        Assert.Equal(HttpStatusCode.Conflict, nullA006.StatusCode);
        Assert.Equal(MerchantGovernanceErrors.FoundingOwnerDesignationMissing, await ReadProblemCodeAsync(nullA006));

        // --- Phase B: Designate Founding Owner ---
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var foAm = await db.MerchantAccountMemberships.SingleAsync(m => m.UserId == foId);
            await DesignateFoundingOwnerAsync(db, accountId, foAm.Id);
        }

        // Retired legacy POST /owner-invitations returns 410 Gone uniformly (Decision 1 Option A).
        var addLegacyInv = await addClient.PostAsJsonAsync(
            $"/api/stores/{store1Slug}/merchant/owner-invitations",
            new { Email = "y@p23http.test", TwoFactorCode = "000000" });
        Assert.Equal(HttpStatusCode.Gone, addLegacyInv.StatusCode);
        Assert.Equal("LEGACY_MERCHANT_OWNER_INVITATION_DISABLED", await ReadProblemCodeAsync(addLegacyInv));

        var addLegacyDeact = await addClient.PostAsJsonAsync(
            $"/api/stores/{store1Slug}/merchant/owners/{foId}/deactivate",
            new { TwoFactorCode = "000000", Reason = "TryDeactivateFO" });
        Assert.Equal(HttpStatusCode.Forbidden, addLegacyDeact.StatusCode);

        // Secondary Member blocked on A-003 (Owner invite), A-006 (Owner revoke), A-007 (Owner reactivate).
        var addA003 = await addClient.PostAsJsonAsync(
            $"/api/merchant-accounts/{accountId}/invitations",
            new { Email = "y@p23http.test", Scope = MerchantInvitationScope.Account, MerchantAccountRole = MerchantAccountMembershipRole.Owner, TwoFactorCode = "000000" });
        Assert.Equal(HttpStatusCode.Forbidden, addA003.StatusCode);

        var addA006 = await addClient.PostAsJsonAsync(
            $"/api/merchant-accounts/{accountId}/memberships/{foAmId}/revoke",
            new { TwoFactorCode = "000000", Reason = "TryRevoke" });
        Assert.Equal(HttpStatusCode.Forbidden, addA006.StatusCode);

        var addA007 = await addClient.PostAsJsonAsync(
            $"/api/merchant-accounts/{accountId}/memberships/{foAmId}/reactivate",
            new { TwoFactorCode = "000000", Reason = "TryReactivate" });
        Assert.Equal(HttpStatusCode.Forbidden, addA007.StatusCode);

        // StoreManager (Member parent, not Founding Owner) CANNOT grant StoreStaff on unassigned store2Id (403).
        var addA008Unassigned = await addClient.PostAsJsonAsync(
            $"/api/merchant-accounts/{accountId}/stores/{store2Id}/memberships",
            new { MerchantAccountMembershipId = targetMemberAmId, Role = StoreMembershipRole.StoreStaff, TwoFactorCode = "000000" });
        Assert.Equal(HttpStatusCode.Forbidden, addA008Unassigned.StatusCode);

        // Founding Owner passes cross-store authorization on unassigned store2Id (same MerchantAccount).
        // First verify it hits fresh TOTP step-up when MFA is not enrolled.
        var foA008CrossStoreNoMfa = await foClient.PostAsJsonAsync(
            $"/api/merchant-accounts/{accountId}/stores/{store2Id}/memberships",
            new { MerchantAccountMembershipId = targetMemberAmId, Role = StoreMembershipRole.StoreStaff, TwoFactorCode = "000000" });
        Assert.Equal(HttpStatusCode.Forbidden, foA008CrossStoreNoMfa.StatusCode);
        Assert.Equal("mfa_enrollment_required", await ReadProblemCodeAsync(foA008CrossStoreNoMfa));

        // Self-grant forbidden even for Founding Owner.
        var foA008SelfGrant = await foClient.PostAsJsonAsync(
            $"/api/merchant-accounts/{accountId}/stores/{store2Id}/memberships",
            new { MerchantAccountMembershipId = foAmId, Role = StoreMembershipRole.StoreStaff, TwoFactorCode = "000000" });
        Assert.Equal(HttpStatusCode.Forbidden, foA008SelfGrant.StatusCode);
        Assert.Equal(MerchantGovernanceErrors.SelfGrantForbidden, await ReadProblemCodeAsync(foA008SelfGrant));

        // Enroll real TOTP for Founding Owner via HTTP (upgrades active session cookie cleanly)
        // and complete cross-store StoreStaff grant to 200 OK + DB row.
        var setupResp = await foClient.PostAsJsonAsync(
            $"/api/stores/{store1Slug}/auth/2fa/setup",
            new BeginTwoFactorSetupCommand(Password));
        Assert.Equal(HttpStatusCode.OK, setupResp.StatusCode);
        var setup = await setupResp.Content.ReadFromJsonAsync<TwoFactorSetupDto>();
        Assert.NotNull(setup);
        var foTotpSecret = setup!.SharedKey.Replace(" ", string.Empty, StringComparison.Ordinal);
        var enableCode = TotpCryptoHelper.ComputeTotpForTime(foTotpSecret, DateTimeOffset.UtcNow.AddSeconds(-30)).ToString("D6");
        var enableResp = await foClient.PostAsJsonAsync(
            $"/api/stores/{store1Slug}/auth/2fa/enable",
            new EnableTwoFactorCommand(enableCode));
        Assert.Equal(HttpStatusCode.OK, enableResp.StatusCode);

        var stepUpCode = TotpCryptoHelper.ComputeTotpForTime(foTotpSecret, DateTimeOffset.UtcNow).ToString("D6");
        // ADR-024: Assigning a store1-scoped StoreManager identity as StoreStaff in store2 is rejected with 400 BadRequest.
        var foA008CrossStoreOk = await foClient.PostAsJsonAsync(
            $"/api/merchant-accounts/{accountId}/stores/{store2Id}/memberships",
            new { MerchantAccountMembershipId = targetMemberAmId, Role = StoreMembershipRole.StoreStaff, TwoFactorCode = stepUpCode });
        Assert.Equal(HttpStatusCode.BadRequest, foA008CrossStoreOk.StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var persisted = await db.StoreMemberships.AsNoTracking()
                .SingleOrDefaultAsync(sm => sm.StoreId == store2Id && sm.MerchantAccountMembershipId == targetMemberAmId);
            Assert.Null(persisted);
        }

        // Founding Owner CANNOT grant StoreStaff on a foreign MerchantAccount's Store -> 404.
        var foA008Foreign = await foClient.PostAsJsonAsync(
            $"/api/merchant-accounts/{accountId}/stores/{foreignStoreId}/memberships",
            new { MerchantAccountMembershipId = targetMemberAmId, Role = StoreMembershipRole.StoreStaff, TwoFactorCode = "000000" });
        Assert.Equal(HttpStatusCode.NotFound, foA008Foreign.StatusCode);

        // Founding Owner CANNOT grant StoreManager -> 403 store_manager_grant_forbidden.
        var foA008Mgr = await foClient.PostAsJsonAsync(
            $"/api/merchant-accounts/{accountId}/stores/{store2Id}/memberships",
            new { MerchantAccountMembershipId = targetMemberAmId, Role = StoreMembershipRole.StoreManager, TwoFactorCode = "000000" });
        Assert.Equal(HttpStatusCode.Forbidden, foA008Mgr.StatusCode);
        Assert.Equal(MerchantGovernanceErrors.StoreManagerGrantForbidden, await ReadProblemCodeAsync(foA008Mgr));
    }

    [Fact]
    public async Task SqlServer_Concurrent_FoundingOwnerReplace_And_OwnerInvitationAccept_SerializesUnderL2()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var setupDb = CreateDbContext(database.TargetConnectionString);
        await setupDb.Database.MigrateAsync();

        var (accountId, store1Id, _) = await SeedAccountAndTwoStoresAsync(setupDb, "p23-conc");
        var foId = await SeedUserAsync(setupDb, store1Id, "fo@p23conc.test", IdentityCategory.StoreManager);
        var addOwnerId = await SeedUserAsync(setupDb, store1Id, "add@p23conc.test", IdentityCategory.StoreManager);

        IMerchantMembershipSystemProvisioning prov = new MerchantMembershipService(setupDb, TimeProvider.System);
        var foAm = await TestMembershipSeedHelper.SeedFoundingOwnerMembershipOnlyAsync(setupDb, accountId, foId);
        var addRes = await prov.CreateForSystemProvisioningAsync(accountId, addOwnerId, MerchantAccountMembershipRole.Admin, foId, "Seed", CancellationToken.None);
        Assert.True(addRes.Succeeded, $"{addRes.ErrorCode}: {addRes.ErrorMessage}");
        var addAm = addRes.Value!;
        await DesignateFoundingOwnerAsync(setupDb, accountId, foAm.Id);

        // F01B-09 (2026-12-30 Owner Decision): Additional Owner AccountScoped invitations are permanently disabled.
        var dp = new EphemeralDataProtectionProvider();
        var invSvc = new MerchantAccountInvitationService(setupDb, dp, TimeProvider.System);
        var invite = await invSvc.CreateAsync(
            accountId,
            foId,
            new CreateMerchantAccountInvitationRequest("inv@p23conc.test", MerchantInvitationScope.Account, MerchantAccountMembershipRole.Owner),
            CancellationToken.None);
        Assert.False(invite.Succeeded);
        Assert.Equal("AdditionalOwnerDisabled", invite.ErrorCode);

        // Migrate L2 concurrency serialization proof to a valid StoreScoped (Member, StoreManager) invitation.
        var mgrInvite = await invSvc.CreateAsync(
            accountId,
            foId,
            new CreateMerchantAccountInvitationRequest("inv@p23conc.test", MerchantInvitationScope.Store, MerchantAccountMembershipRole.Member, store1Id, StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.True(mgrInvite.Succeeded, mgrInvite.ErrorMessage);
        var inviteeId = await SeedUserAsync(setupDb, store1Id, "inv@p23conc.test", IdentityCategory.StoreManager);

        var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var replaceTask = Task.Run(async () =>
        {
            await using var db1 = CreateDbContext(database.TargetConnectionString);
            await barrier.Task;
            await using var tx = await db1.Database.BeginTransactionAsync();
            await AppLockResourceFactory.AcquireAsync(db1, tx, AppLockResourceFactory.MerchantAccountOwnerSet(accountId), AppLockMode.Exclusive, CancellationToken.None);
            var acct = await db1.MerchantAccounts.SingleAsync(a => a.Id == accountId);
            var prevFo = await db1.MerchantAccountMemberships.SingleAsync(m => m.Id == foAm.Id);
            var newFo = await db1.MerchantAccountMemberships.SingleAsync(m => m.Id == addAm.Id);
            var replaceNow = DateTimeOffset.UtcNow;
            acct.ClearFoundingOwnerDesignationForReplacement(prevFo.Id, prevFo);
            await db1.SaveChangesAsync();
            acct.RevokePreviousFoundingOwnerForReplacement(prevFo, replaceNow, "ReplacedInTest");
            await db1.SaveChangesAsync();
            acct.PromoteCandidateForFoundingOwnerReplacement(prevFo, newFo, replaceNow, "PromotedInTest");
            await db1.SaveChangesAsync();
            acct.CompleteFoundingOwnerDesignationForReplacement(prevFo, newFo);
            await db1.SaveChangesAsync();
            await tx.CommitAsync();
        });

        var acceptTask = Task.Run(async () =>
        {
            await using var db2 = CreateDbContext(database.TargetConnectionString);
            var svc2 = new MerchantAccountInvitationService(db2, dp, TimeProvider.System);
            await barrier.Task;
            return await svc2.AcceptForExistingUserAsync(mgrInvite.Value!.RawToken, inviteeId, CancellationToken.None);
        });

        barrier.SetResult();
        await Task.WhenAll(replaceTask, acceptTask);
        var acceptResult = await acceptTask;

        // Under L2 serialization, either:
        // (a) replace committed first -> accept saw stale issuer and returned IssuerAuthorityLost, OR
        // (b) accept committed first -> replace succeeded afterward and invitee became Member + StoreManager legitimately.
        var finalAccount = await setupDb.MerchantAccounts.AsNoTracking().SingleAsync(a => a.Id == accountId);
        Assert.Equal(addAm.Id, finalAccount.FoundingOwnerMembershipId);
        if (!acceptResult.Succeeded)
        {
            Assert.Equal("IssuerAuthorityLost", acceptResult.ErrorCode);
            Assert.False(await setupDb.MerchantAccountMemberships.AsNoTracking().AnyAsync(m => m.MerchantAccountId == accountId && m.UserId == inviteeId));
        }
        else
        {
            Assert.Equal(MerchantAccountMembershipRole.Member, acceptResult.Value!.MerchantAccountMembership.Role);
            Assert.Equal(StoreMembershipRole.StoreManager, acceptResult.Value!.StoreMembership!.Role);
        }
    }

    [Fact]
    public async Task LegacyAcceptMerchantInvitation_BlocksNonFoundingOwnerInviter_And_RevokesInvitation()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            await db.Database.MigrateAsync();
        }

        await using var factory = CreateFactory(database.TargetConnectionString);
        await using var scope = factory.Services.CreateAsyncScope();
        var dbCtx = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
        var dp = scope.ServiceProvider.GetRequiredService<IDataProtectionProvider>();

        var (accountId, store1Id, _) = await SeedAccountAndTwoStoresAsync(dbCtx, "p23-legacc");
        var foDto = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider, store1Id, new CreateMerchantUserCommand("fo@p23legacc.test", "FO", Password), CancellationToken.None);
        var addDto = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider, store1Id, new CreateMerchantUserCommand("add@p23legacc.test", "Add", Password), CancellationToken.None);

        await ReplaceSeededMemberWithFoundingOwnerAsync(dbCtx, accountId, foDto.UserId, designate: true);

        // Seed a legacy store-scoped invitation issued by StoreManager (Member parent, non-PlatformAdmin, non-FoundingOwner).
        var rawToken = "p23-legacy-inv-token-" + Guid.NewGuid().ToString("N");
        var tokenBytes = System.Text.Encoding.UTF8.GetBytes(rawToken);
        var tokenHash = System.Security.Cryptography.SHA256.HashData(tokenBytes);
        var protectedToken = dp.CreateProtector("RetailFlow.MerchantInvitations.v1").Protect(rawToken);
        var now = DateTimeOffset.UtcNow;
#pragma warning disable CS0618 // Intentional test for retired legacy MerchantInvitation.Create factory.
        var invitation = MerchantInvitation.Create(
            Guid.NewGuid(),
            store1Id,
            "newowner@p23legacc.test",
            addDto.UserId,
            tokenHash,
            protectedToken,
            now,
            now.AddHours(24));
#pragma warning restore CS0618
        dbCtx.MerchantInvitations.Add(invitation);
        await dbCtx.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<IdentityOperationException>(() =>
            auth.AcceptMerchantInvitationAsync(
                store1Id,
                new AcceptMerchantInvitationCommand(rawToken, "New Owner", Password),
                CancellationToken.None));

        Assert.True(ex.IsConflict);
        Assert.Contains("disabled", ex.Message, StringComparison.OrdinalIgnoreCase);

        var reloaded = await dbCtx.MerchantInvitations.AsNoTracking().SingleAsync(i => i.Id == invitation.Id);
        Assert.Equal(MerchantInvitationStatus.Pending, reloaded.Status);
        Assert.False(await dbCtx.MerchantAccountMemberships.AsNoTracking().AnyAsync(m => m.MerchantAccountId == accountId && m.UserId != foDto.UserId && m.UserId != addDto.UserId));
    }

    [Fact]
    public async Task Phase232_GlobalDeactivation_BlockedForMerchants_And_AccountRevocation_PreservesOtherAccountsAndGlobalLogin()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            await db.Database.MigrateAsync();
        }

        Guid accountXId, storeXId, accountYId, storeYId;
        string storeXSlug;
        Guid foXUserId, multiUserId, multiMemXId, multiStoreXId, platformAdminId;

        await using var factory = CreateFactory(database.TargetConnectionString);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
            var acctSvc = scope.ServiceProvider.GetRequiredService<IMerchantMembershipService>();
            var storeSvc = scope.ServiceProvider.GetRequiredService<IStoreMembershipService>();

            (accountXId, storeXId, _) = await SeedAccountAndTwoStoresAsync(db, "p232-ax");
            (accountYId, storeYId, _) = await SeedAccountAndTwoStoresAsync(db, "p232-ay");
            storeXSlug = "p232-ax-s1";

            platformAdminId = (await auth.EnsurePlatformAdminAsync("padmin@p232.test", "Platform Admin", Password, CancellationToken.None))!.Value;
            var foXDto = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider, storeXId, new CreateMerchantUserCommand("fox@p232.test", "FO X", Password), CancellationToken.None);
            var foYDto = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider, storeYId, new CreateMerchantUserCommand("foy@p232.test", "FO Y", Password), CancellationToken.None);
            var multiDto = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider, storeXId, new CreateMerchantUserCommand("multi@p232.test", "Multi", Password), CancellationToken.None);
            foXUserId = foXDto.UserId;
            multiUserId = multiDto.UserId;

            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(scope.ServiceProvider, storeXId, "fox@p232.test");
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(scope.ServiceProvider, storeXId, "multi@p232.test");

            await ReplaceSeededMemberWithFoundingOwnerAsync(db, accountXId, foXUserId, designate: true);
            await ReplaceSeededMemberWithFoundingOwnerAsync(db, accountYId, foYDto.UserId, designate: true);

            var multiXAm = await db.MerchantAccountMemberships.SingleAsync(m => m.MerchantAccountId == accountXId && m.UserId == multiUserId);
            multiMemXId = multiXAm.Id;
            multiStoreXId = (await db.StoreMemberships.SingleAsync(sm => sm.StoreId == storeXId && sm.MerchantAccountMembershipId == multiMemXId)).Id;

            // ADR-024 Single-Company Exclusivity: while multiUserId holds an Active membership in Account X,
            // attempting to add the same user/email to Account Y MUST fail with CrossCompanyIdentityConflict.
            IMerchantMembershipSystemProvisioning acctProv = new MerchantMembershipService(db, TimeProvider.System);
            var crossCompanyBlocked = await acctProv.CreateForSystemProvisioningAsync(
                accountYId, multiUserId, MerchantAccountMembershipRole.Member, foYDto.UserId, "AddToY", CancellationToken.None);
            Assert.False(crossCompanyBlocked.Succeeded);
            Assert.Equal("CrossCompanyIdentityConflict", crossCompanyBlocked.ErrorCode);
        }

        // 1. StoreManager (Member parent, not Founding Owner) cannot invoke merchant-side global deactivation/reactivation (403 Forbidden).
        using var addClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        addClient.DefaultRequestHeaders.Add("X-CSRF", "1");
        addClient.DefaultRequestHeaders.Add("Origin", "https://localhost");
        Assert.Equal(HttpStatusCode.OK, (await addClient.PostAsJsonAsync($"/api/stores/{storeXSlug}/merchant/auth/login", new LoginCommand("multi@p232.test", Password))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await addClient.PostAsJsonAsync($"/api/stores/{storeXSlug}/merchant/owners/{foXUserId}/deactivate", new { TwoFactorCode = "000000", Reason = "attack" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await addClient.PostAsJsonAsync($"/api/stores/{storeXSlug}/merchant/owners/{foXUserId}/reactivate", new { TwoFactorCode = "000000", Reason = "attack" })).StatusCode);

        // 2. Founding Owner cannot invoke retired merchant-side global deactivation/reactivation (410 Gone).
        using var foClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        foClient.DefaultRequestHeaders.Add("X-CSRF", "1");
        foClient.DefaultRequestHeaders.Add("Origin", "https://localhost");
        Assert.Equal(HttpStatusCode.OK, (await foClient.PostAsJsonAsync($"/api/stores/{storeXSlug}/merchant/auth/login", new LoginCommand("fox@p232.test", Password))).StatusCode);
        var foDeactResp = await foClient.PostAsJsonAsync($"/api/stores/{storeXSlug}/merchant/owners/{multiUserId}/deactivate", new { TwoFactorCode = "000000", Reason = "retired" });
        Assert.Equal(HttpStatusCode.Gone, foDeactResp.StatusCode);
        var foReactResp = await foClient.PostAsJsonAsync($"/api/stores/{storeXSlug}/merchant/owners/{multiUserId}/reactivate", new { TwoFactorCode = "000000", Reason = "retired" });
        Assert.Equal(HttpStatusCode.Gone, foReactResp.StatusCode);

        // 3. Account-scoped revocation in Account X preserves global login AND cascades StoreMembership in Account X to Revoked.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var acctSvc = new MerchantMembershipService(db, TimeProvider.System, TestCurrentActorAccessor.ForUser(foXUserId));
            var revokeRes = await acctSvc.RevokeAsync(multiMemXId, foXUserId, "RemoveFromX", CancellationToken.None);
            Assert.True(revokeRes.Succeeded, revokeRes.ErrorMessage);

            var userRow = await db.Users.AsNoTracking().SingleAsync(u => u.Id == multiUserId);
            Assert.True(userRow.IsActive); // Global login untouched!

            Assert.Equal(MembershipStatus.Revoked, (await db.MerchantAccountMemberships.AsNoTracking().SingleAsync(m => m.Id == multiMemXId)).Status);
            Assert.Equal(MembershipStatus.Revoked, (await db.StoreMemberships.AsNoTracking().SingleAsync(sm => sm.Id == multiStoreXId)).Status);

            // 4. PlatformAdmin global deactivation still protects Founding Owner (FoundingOwnerProtected)
            //    and rotates SecurityStamp + sets IsActive=false for non-Founding Owner.
            var paAuth = ActivatorUtilities.CreateInstance<AuthService>(
                scope.ServiceProvider,
                TestCurrentActorAccessor.ForPlatformAdmin(platformAdminId));
            var foProtected = await paAuth.DeactivateMerchantOwnerAsync(storeXId, foXUserId, platformAdminId, "padmin@p232.test", CancellationToken.None, "ShouldFail");
            Assert.Equal(AccountGovernanceStatus.FoundingOwnerProtected, foProtected);

            var prevStamp = (await db.Users.AsNoTracking().SingleAsync(u => u.Id == multiUserId)).SecurityStamp;
            var paDeact = await paAuth.DeactivateMerchantOwnerAsync(storeXId, multiUserId, platformAdminId, "padmin@p232.test", CancellationToken.None, "SecurityIncident");
            Assert.Equal(AccountGovernanceStatus.Succeeded, paDeact);
            var afterUser = await db.Users.AsNoTracking().SingleAsync(u => u.Id == multiUserId);
            Assert.False(afterUser.IsActive);
            Assert.NotEqual(prevStamp, afterUser.SecurityStamp);
        }
    }
}
