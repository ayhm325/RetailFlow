using System.Net;
using System.Net.Http.Json;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using RetailFlow.Api.Auth;

using RetailFlow.Api.IntegrationTests.Helpers;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

public sealed class Adr024PortalAndStoreStaffTests
{
    private const string StrongPassword = "RetailFlow!Str0ng#Pass2026";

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

    private static HttpClient CreateHttpsClient(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true
        });
        client.DefaultRequestHeaders.Add("X-CSRF", "1");
        return client;
    }

    [Fact]
    public async Task Adr024_CompanySlug_StoreIdFreeLogin_PlatformIsolation_And_SessionMerchantAccountId()
    {
        await using var dbHandle = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = CreateFactory(dbHandle.TargetConnectionString);
        using (var migScope = factory.Services.CreateScope())
        {
            await migScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>().Database.MigrateAsync();
        }
        using var client = CreateHttpsClient(factory);

        Guid accountId;
        var companySlug = $"acme-{Guid.NewGuid():N}"[..16];
        var founderEmail = $"founder.{Guid.NewGuid():N}@example.test";
        var adminEmail = $"admin.{Guid.NewGuid():N}@example.test";
        Guid founderUserId;
        Guid adminUserId;

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
            var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();
            var now = DateTimeOffset.UtcNow;

            if (!await roleManager.RoleExistsAsync(IdentityRoleNames.PlatformAdmin))
            {
                await roleManager.CreateAsync(new RetailFlowIdentityRole
                {
                    Id = RetailFlowIdentityRole.GetSystemRoleId(AppRole.PlatformAdmin),
                    Name = IdentityRoleNames.PlatformAdmin,
                    NormalizedName = IdentityRoleNames.PlatformAdmin.ToUpperInvariant()
                });
            }
            if (!await roleManager.RoleExistsAsync(IdentityRoleNames.MerchantOwner))
            {
                await roleManager.CreateAsync(new RetailFlowIdentityRole
                {
                    Id = RetailFlowIdentityRole.GetSystemRoleId(AppRole.MerchantOwner),
                    Name = IdentityRoleNames.MerchantOwner,
                    NormalizedName = IdentityRoleNames.MerchantOwner.ToUpperInvariant()
                });
            }

            // Seed company with 0 stores, explicit Slug and optional LogoUrl.
            accountId = Guid.NewGuid();
            var account = MerchantAccount.Create(
                accountId,
                "Acme Holdings",
                now,
                slug: companySlug,
                logoUrl: "https://cdn.example.test/acme-logo.png");
            db.MerchantAccounts.Add(account);

            // Seed PlatformAdmin (StoreId = null, IdentityCategory = PlatformAdmin).
            adminUserId = Guid.NewGuid();
            scopeAccessor.SetCurrent(IdentityLookupScope.ForPlatform());
            var adminUser = new RetailFlowIdentityUser
            {
                Id = adminUserId,
                UserName = adminUserId.ToString("N"),
                Email = adminEmail,
                DisplayName = "Platform Admin",
                StoreId = null,
                IdentityCategory = IdentityCategory.PlatformAdmin,
                IsActive = true,
                EmailConfirmed = true,
                CreatedAtUtc = now
            };
            Assert.True((await userManager.CreateAsync(adminUser, StrongPassword)).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(adminUser, IdentityRoleNames.PlatformAdmin)).Succeeded);

            // Seed FoundingOwner (StoreId = null, IdentityCategory = FoundingOwner, 0 stores).
            await db.SaveChangesAsync();
            (founderUserId, _) = await TestIdentityProvisioner.SeedDesignatedFoundingOwnerAsync(
                scope.ServiceProvider,
                account,
                founderEmail,
                "Acme Founder",
                StrongPassword);

            // CO-01: Platform-scoped lookup MUST NOT return the Company FoundingOwner user (both have StoreId == null).
            scopeAccessor.SetCurrent(IdentityLookupScope.ForPlatform());
            var leakedFounder = await userManager.FindByEmailAsync(founderEmail);
            Assert.Null(leakedFounder);

            // CO-01 inverse: Company-scoped lookup MUST NOT return PlatformAdmin.
            scopeAccessor.SetCurrent(IdentityLookupScope.ForCompany(accountId));
            var leakedAdmin = await userManager.FindByEmailAsync(adminEmail);
            Assert.Null(leakedAdmin);
        }

        // Duplicate company Slug rejected by UX_MerchantAccounts_Slug.
        using (var dupScope = factory.Services.CreateScope())
        {
            var db = dupScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            db.MerchantAccounts.Add(MerchantAccount.Create(Guid.NewGuid(), "Dup Co", DateTimeOffset.UtcNow, slug: companySlug));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        // PlatformAdmin MUST be rejected on Company login.
        var adminOnCompany = await client.PostAsJsonAsync(
            $"/api/companies/{companySlug}/auth/login",
            new { email = adminEmail, password = StrongPassword });
        Assert.Equal(HttpStatusCode.Unauthorized, adminOnCompany.StatusCode);

        // FoundingOwner with 0 stores logs in via /api/companies/{companySlug}/auth/login!
        var founderLogin = await client.PostAsJsonAsync(
            $"/api/companies/{companySlug}/auth/login",
            new { email = founderEmail, password = StrongPassword });
        Assert.Equal(HttpStatusCode.OK, founderLogin.StatusCode);

        // CO-02: Verify SessionTickets.MerchantAccountId persisted & StoreId is NULL.
        using (var verifyScope = factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var savedAccount = await db.MerchantAccounts.AsNoTracking().SingleAsync(a => a.Id == accountId);
            Assert.Equal(companySlug, savedAccount.Slug);
            Assert.Equal("https://cdn.example.test/acme-logo.png", savedAccount.LogoUrl);

            var ticket = await db.SessionTickets.AsNoTracking()
                .SingleAsync(t => t.UserId == founderUserId);
            Assert.Null(ticket.StoreId);
            Assert.Equal(accountId, ticket.MerchantAccountId);
        }
    }

    [Fact]
    public async Task Adr024_StoreStaffInvitation_PreservesStoreManager_BlocksCustomerReuse_And_DirectAddReturns410()
    {
        await using var dbHandle = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = CreateFactory(dbHandle.TargetConnectionString);
        using (var migScope = factory.Services.CreateScope())
        {
            await migScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>().Database.MigrateAsync();
        }

        var slug = $"shop-{Guid.NewGuid():N}"[..16];
        var managerEmail = $"mgr.{Guid.NewGuid():N}@example.test";
        var staffEmail = $"staff.{Guid.NewGuid():N}@example.test";
        var customerEmail = $"cust.{Guid.NewGuid():N}@example.test";
        Guid accountId;
        Guid storeId;
        Guid managerUserId;
        Guid managerStoreMembershipId;
        Guid founderUserId;
        string rawInviteToken;

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();
            var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
            var invitationService = scope.ServiceProvider.GetRequiredService<IMerchantAccountInvitationService>();
            var now = DateTimeOffset.UtcNow;

            foreach (var appRole in new[] { AppRole.Customer, AppRole.MerchantOwner })
            {
                var roleName = IdentityRoleNames.FromAppRole(appRole);
                if (!await roleManager.RoleExistsAsync(roleName))
                {
                    await roleManager.CreateAsync(new RetailFlowIdentityRole
                    {
                        Id = RetailFlowIdentityRole.GetSystemRoleId(appRole),
                        Name = roleName,
                        NormalizedName = roleName.ToUpperInvariant()
                    });
                }
            }

            accountId = Guid.NewGuid();
            var account = MerchantAccount.Create(accountId, "Shop Co", now);
            var store = Store.Create(Guid.NewGuid(), accountId, "Main Shop", slug, StoreType.OnlineOnly, StoreStatus.Active, now);
            storeId = store.Id;
            var currency = await db.Currencies.SingleAsync(c => c.Code == "JOD");
            var settings = StoreSettings.Create(Guid.NewGuid(), store, currency, "Asia/Amman", deliveryEnabled: true, pickupEnabled: false);
            db.MerchantAccounts.Add(account);
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);

            // Seed FoundingOwner (Company scope, StoreId = null per ADR-024)
            await db.SaveChangesAsync();
            (founderUserId, _) = await TestIdentityProvisioner.SeedDesignatedFoundingOwnerAsync(
                scope.ServiceProvider,
                account,
                $"fo.{Guid.NewGuid():N}@example.test",
                "Founder",
                StrongPassword);

            // Seed StoreManager (Store scope)
            scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeId));
            managerUserId = Guid.NewGuid();
            var manager = new RetailFlowIdentityUser
            {
                Id = managerUserId,
                UserName = managerUserId.ToString("N"),
                Email = managerEmail,
                DisplayName = "Store Manager",
                StoreId = storeId,
                IdentityCategory = IdentityCategory.StoreManager,
                IsActive = true,
                EmailConfirmed = true,
                CreatedAtUtc = now
            };
            Assert.True((await userManager.CreateAsync(manager, StrongPassword)).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(manager, IdentityRoleNames.MerchantOwner)).Succeeded);
            var managerMam = MerchantAccountMembership.Create(Guid.NewGuid(), accountId, managerUserId, MerchantAccountMembershipRole.Member, now);
            var managerSm = StoreMembership.Create(Guid.NewGuid(), accountId, storeId, managerMam.Id, StoreMembershipRole.StoreManager, now);
            managerStoreMembershipId = managerSm.Id;
            db.MerchantAccountMemberships.Add(managerMam);
            db.StoreMemberships.Add(managerSm);

            // Seed Customer
            var custId = Guid.NewGuid();
            var customer = new RetailFlowIdentityUser
            {
                Id = custId,
                UserName = custId.ToString("N"),
                Email = customerEmail,
                DisplayName = "Shopper",
                StoreId = storeId,
                IdentityCategory = IdentityCategory.Customer,
                IsActive = true,
                EmailConfirmed = true,
                CreatedAtUtc = now
            };
            Assert.True((await userManager.CreateAsync(customer, StrongPassword)).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(customer, IdentityRoleNames.Customer)).Succeeded);

            await db.SaveChangesAsync();

            // Multiple Scoped Identities (ADR-024):
            // 1. Existing Customer email IS allowed to receive a StoreStaff invitation (separate UserId, own password).
            var staffForCustomerEmail = await invitationService.CreateAsync(
                accountId,
                managerUserId,
                new CreateMerchantAccountInvitationRequest(
                    Email: customerEmail,
                    Scope: MerchantInvitationScope.Store,
                    MerchantAccountRole: MerchantAccountMembershipRole.Member,
                    StoreId: storeId,
                    StoreMembershipRole: StoreMembershipRole.StoreStaff),
                CancellationToken.None);
            Assert.True(staffForCustomerEmail.Succeeded, $"{staffForCustomerEmail.ErrorCode}: {staffForCustomerEmail.ErrorMessage}");

            // 2. Existing StoreManager in the SAME store MUST NOT also become StoreStaff.
            var managerStaffConflict = await invitationService.CreateAsync(
                accountId,
                managerUserId,
                new CreateMerchantAccountInvitationRequest(
                    Email: managerEmail,
                    Scope: MerchantInvitationScope.Store,
                    MerchantAccountRole: MerchantAccountMembershipRole.Member,
                    StoreId: storeId,
                    StoreMembershipRole: StoreMembershipRole.StoreStaff),
                CancellationToken.None);
            Assert.False(managerStaffConflict.Succeeded);
            Assert.Contains(managerStaffConflict.ErrorCode, new[] { "ConflictingStoreIdentity", "SelfInvitationForbidden" });

            // FoundingOwner MUST NOT be able to issue a StoreStaff invitation.
            var founderStaffAttempt = await invitationService.CreateAsync(
                accountId,
                founderUserId,
                new CreateMerchantAccountInvitationRequest(
                    Email: staffEmail,
                    Scope: MerchantInvitationScope.Store,
                    MerchantAccountRole: MerchantAccountMembershipRole.Member,
                    StoreId: storeId,
                    StoreMembershipRole: StoreMembershipRole.StoreStaff),
                CancellationToken.None);
            Assert.False(founderStaffAttempt.Succeeded);
            Assert.Equal("Forbidden", founderStaffAttempt.ErrorCode);

            // StoreManager creates a valid StoreStaff invitation.
            var created = await invitationService.CreateAsync(
                accountId,
                managerUserId,
                new CreateMerchantAccountInvitationRequest(
                    Email: staffEmail,
                    Scope: MerchantInvitationScope.Store,
                    MerchantAccountRole: MerchantAccountMembershipRole.Member,
                    StoreId: storeId,
                    StoreMembershipRole: StoreMembershipRole.StoreStaff),
                CancellationToken.None);
            Assert.True(created.Succeeded, $"{created.ErrorCode}: {created.ErrorMessage}");
            rawInviteToken = created.Value!.RawToken;
        }

        // SS-02: Accept StoreStaff invitation — creates dedicated StoreStaff identity & preserves StoreManager!
        using (var acceptScope = factory.Services.CreateScope())
        {
            var authService = acceptScope.ServiceProvider.GetRequiredService<IAuthService>();
            var db = acceptScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

            var accepted = await authService.AcceptMerchantInvitationAsync(
                storeId,
                new AcceptMerchantInvitationCommand(rawInviteToken, "New Staff", StrongPassword),
                CancellationToken.None);

            var staffUser = await db.Users.AsNoTracking().SingleAsync(u => u.Id == accepted.UserId);
            Assert.Equal(IdentityCategory.StoreStaff, staffUser.IdentityCategory);
            Assert.Equal(storeId, staffUser.StoreId);

            // Existing StoreManager MUST remain Active!
            var managerSm = await db.StoreMemberships.AsNoTracking().SingleAsync(sm => sm.Id == managerStoreMembershipId);
            Assert.Equal(MembershipStatus.Active, managerSm.Status);
            Assert.Equal(StoreMembershipRole.StoreManager, managerSm.Role);
        }

        // SS-01: Bilingual renderer produces distinct StoreStaff email content.
        var renderer = new BilingualEmailTemplateRenderer();
        var staffEmailContent = renderer.RenderMerchantInvitation(
            MerchantInvitationEmailKind.StoreStaff,
            "Main Shop",
            "https://example.test/s/main/accept-invitation?token=abc");
        Assert.Contains("Store Staff", staffEmailContent.Subject);
        Assert.Contains("موظف", staffEmailContent.Subject);

        // Customer MUST be rejected on /api/stores/{slug}/merchant/auth/login.
        using var client = CreateHttpsClient(factory);
        var customerOnMerchantLogin = await client.PostAsJsonAsync(
            $"/api/stores/{slug}/merchant/auth/login",
            new { email = customerEmail, password = StrongPassword });
        Assert.Equal(HttpStatusCode.Unauthorized, customerOnMerchantLogin.StatusCode);

        // StoreStaff succeeds on /api/stores/{slug}/merchant/auth/login.
        var staffMerchantLogin = await client.PostAsJsonAsync(
            $"/api/stores/{slug}/merchant/auth/login",
            new { email = staffEmail, password = StrongPassword });
        Assert.Equal(HttpStatusCode.OK, staffMerchantLogin.StatusCode);
    }

    [Fact]
    public async Task Adr024_SingleCompanyExclusivity_BlocksCrossCompany_AllowsSameCompanySelfManager_And_CustomerAnywhere()
    {
        await using var dbHandle = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = CreateFactory(dbHandle.TargetConnectionString);
        using (var migScope = factory.Services.CreateScope())
        {
            await migScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>().Database.MigrateAsync();
        }

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();
        var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
        var invService = scope.ServiceProvider.GetRequiredService<IMerchantAccountInvitationService>();
        var authService = scope.ServiceProvider.GetRequiredService<IAuthService>();
        var now = DateTimeOffset.UtcNow;

        foreach (var appRole in new[] { AppRole.Customer, AppRole.MerchantOwner })
        {
            var roleName = IdentityRoleNames.FromAppRole(appRole);
            if (!await roleManager.RoleExistsAsync(roleName))
            {
                await roleManager.CreateAsync(new RetailFlowIdentityRole
                {
                    Id = RetailFlowIdentityRole.GetSystemRoleId(appRole),
                    Name = roleName,
                    NormalizedName = roleName.ToUpperInvariant()
                });
            }
        }

        var sharedEmail = $"ahmed.{Guid.NewGuid():N}@example.test";
        var company1 = MerchantAccount.Create(Guid.NewGuid(), "Company 1", now);
        var company2 = MerchantAccount.Create(Guid.NewGuid(), "Company 2", now);
        var store1 = Store.Create(Guid.NewGuid(), company1.Id, "Store 1", $"s1-{Guid.NewGuid():N}"[..12], StoreType.OnlineOnly, StoreStatus.Active, now);
        var store2 = Store.Create(Guid.NewGuid(), company2.Id, "Store 2", $"s2-{Guid.NewGuid():N}"[..12], StoreType.OnlineOnly, StoreStatus.Active, now);
        db.MerchantAccounts.AddRange(company1, company2);
        db.Stores.AddRange(store1, store2);

        await db.SaveChangesAsync();

        // Seed FoundingOwner 1 (sharedEmail) in Company 1.
        var (fo1Id, _) = await TestIdentityProvisioner.SeedDesignatedFoundingOwnerAsync(
            scope.ServiceProvider,
            company1,
            sharedEmail,
            "Ahmed Company 1",
            StrongPassword);

        // Seed FoundingOwner 2 (different email) in Company 2.
        var (fo2Id, _) = await TestIdentityProvisioner.SeedDesignatedFoundingOwnerAsync(
            scope.ServiceProvider,
            company2,
            $"fo2.{Guid.NewGuid():N}@example.test",
            "Company 2 Founder",
            StrongPassword);

        // 1. Cross-company invitation MUST fail (CrossCompanyIdentityConflict).
        var crossCompanyInvite = await invService.CreateAsync(
            company2.Id,
            fo2Id,
            new CreateMerchantAccountInvitationRequest(
                Email: sharedEmail,
                Scope: MerchantInvitationScope.Store,
                MerchantAccountRole: MerchantAccountMembershipRole.Member,
                StoreId: store2.Id,
                StoreMembershipRole: StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.False(crossCompanyInvite.Succeeded);
        Assert.Equal("CrossCompanyIdentityConflict", crossCompanyInvite.ErrorCode);

        // 2. Same-company: FoundingOwner CAN invite their OWN email as StoreManager of Store 1 (separate UserId).
        var selfManagerInvite = await invService.CreateAsync(
            company1.Id,
            fo1Id,
            new CreateMerchantAccountInvitationRequest(
                Email: sharedEmail,
                Scope: MerchantInvitationScope.Store,
                MerchantAccountRole: MerchantAccountMembershipRole.Member,
                StoreId: store1.Id,
                StoreMembershipRole: StoreMembershipRole.StoreManager),
            CancellationToken.None);
        Assert.True(selfManagerInvite.Succeeded, $"{selfManagerInvite.ErrorCode}: {selfManagerInvite.ErrorMessage}");

        // 3. Same email CAN register as Customer in Store 2 (a different company!).
        scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(store2.Id));
        var customerInStore2 = await authService.RegisterCustomerAsync(
            store2.Id,
            new RegisterCustomerCommand(sharedEmail, "Ahmed Shopper", StrongPassword),
            CancellationToken.None);
        Assert.NotNull(customerInStore2);
        Assert.NotEqual(fo1Id, customerInStore2!.UserId);
    }

    private static WebApplicationFactory<Program> CreateProductionFourPortalFactory(string connectionString) =>
        new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(Environments.Production);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var settings = new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:RetailFlow"] = connectionString,
                        ["RETAILFLOW_CONNECTION"] = connectionString,
                        ["Email:RequireConfiguredInProduction"] = "false",
                        ["BreachedPassword:Enabled"] = "false"
                    };
                    TestDataProtectionCertHelper.ApplyTestCertificate(settings);
                    TestRedisConfigurationHelper.ApplyTestRedisConfig(settings);
                    TestPortalOriginsHelper.ApplyDefaultPortalOrigins(settings);
                    config.AddInMemoryCollection(settings);
                });
                TestRedisConfigurationHelper.UseInMemoryRateLimiterForTestOnly(builder);
                TestPlatformAuditLogPermissionHelper.UseAuthorizedGateForTestOnly(builder);
            });

    [Fact]
    public async Task OdPortal02_HttpCrossPortalCookieReplay_CustomerCookieOnMerchantOrigin_Returns401()
    {
        await using var dbHandle = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = CreateProductionFourPortalFactory(dbHandle.TargetConnectionString);
        using (var migScope = factory.Services.CreateScope())
        {
            await migScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>().Database.MigrateAsync();
        }

        var now = DateTimeOffset.UtcNow;
        var slug = $"replay-{Guid.NewGuid():N}"[..16];
        var customerEmail = $"cust.{Guid.NewGuid():N}@example.test";

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();
            var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
            var authService = scope.ServiceProvider.GetRequiredService<IAuthService>();

            var customerRoleName = IdentityRoleNames.FromAppRole(AppRole.Customer);
            if (!await roleManager.RoleExistsAsync(customerRoleName))
            {
                await roleManager.CreateAsync(new RetailFlowIdentityRole
                {
                    Id = RetailFlowIdentityRole.GetSystemRoleId(AppRole.Customer),
                    Name = customerRoleName,
                    NormalizedName = customerRoleName.ToUpperInvariant()
                });
            }

            var currency = await db.Currencies.FirstAsync(c => c.Code == "JOD");
            var company = MerchantAccount.Create(Guid.NewGuid(), "Replay Co", now);
            var store = Store.Create(Guid.NewGuid(), company.Id, "Replay Store", slug, StoreType.OnlineOnly, StoreStatus.Active, now);
            var settings = StoreSettings.Create(Guid.NewGuid(), store, currency, "Asia/Amman", deliveryEnabled: true, pickupEnabled: false);
            db.MerchantAccounts.Add(company);
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            await db.SaveChangesAsync();

            scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(store.Id));
            var registered = await authService.RegisterCustomerAsync(
                store.Id,
                new RegisterCustomerCommand(customerEmail, "Replay Customer", StrongPassword),
                CancellationToken.None);
            Assert.NotNull(registered);
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(scope.ServiceProvider, store.Id, customerEmail);
        }

        using var storefrontClient = TestPortalOriginsHelper.CreatePortalClient(
            factory,
            PortalKind.Storefront,
            new WebApplicationFactoryClientOptions { HandleCookies = false, AllowAutoRedirect = false });
        storefrontClient.DefaultRequestHeaders.Add("X-CSRF", "1");

        var loginResp = await storefrontClient.PostAsJsonAsync(
            $"/api/stores/{slug}/auth/login",
            new { email = customerEmail, password = StrongPassword });
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

        var sessionCookie = loginResp.Headers.GetValues("Set-Cookie")
            .First(h => h.StartsWith("__Host-RetailFlow.Session=", StringComparison.Ordinal))
            .Split(';', 2)[0];

        // Control: same cookie on storefront origin returns 200 OK
        using var storefrontMeReq = new HttpRequestMessage(HttpMethod.Get, $"/api/stores/{slug}/auth/me");
        storefrontMeReq.Headers.Add("Cookie", sessionCookie);
        var storefrontMeResp = await storefrontClient.SendAsync(storefrontMeReq);
        Assert.Equal(HttpStatusCode.OK, storefrontMeResp.StatusCode);

        // Replay: Customer (storefront) cookie sent to Merchant endpoint on merchant origin
        // MUST pass PortalHostBoundaryMiddleware (Host=merchant, Endpoint=Merchant) and be rejected (401)
        // by SqlSessionTicketStore.RetrieveAsync(key, HttpContext, ct) due to rf:portal=storefront mismatch.
        using var merchantClient = TestPortalOriginsHelper.CreatePortalClient(
            factory,
            PortalKind.Merchant,
            new WebApplicationFactoryClientOptions { HandleCookies = false, AllowAutoRedirect = false });
        using var replayReq = new HttpRequestMessage(HttpMethod.Get, $"/api/stores/{slug}/merchant/auth/me");
        replayReq.Headers.Add("Cookie", sessionCookie);
        var replayResp = await merchantClient.SendAsync(replayReq);
        Assert.Equal(HttpStatusCode.Unauthorized, replayResp.StatusCode);
    }

    [Theory]
    [InlineData(PortalKind.Platform, "/api/platform/auth/me")]
    [InlineData(PortalKind.Company, "/api/companies/demo-company/auth/me")]
    [InlineData(PortalKind.Merchant, "/api/stores/demo-store/merchant/auth/me")]
    [InlineData(PortalKind.Storefront, "/api/stores/demo-store/auth/me")]
    public async Task OdPortal02_PortalHostMatrix_Enforces421OnWrongPortalHosts_And401OnDesignatedPortal(
        PortalKind designatedPortal,
        string path)
    {
        await using var dbHandle = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = CreateProductionFourPortalFactory(dbHandle.TargetConnectionString);
        using (var migScope = factory.Services.CreateScope())
        {
            var db = migScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            await db.Database.MigrateAsync();
            var now = DateTimeOffset.UtcNow;
            var currency = await db.Currencies.FirstAsync(c => c.Code == "JOD");
            var company = MerchantAccount.Create(Guid.NewGuid(), "Demo Company", now, slug: "demo-company");
            var store = Store.Create(Guid.NewGuid(), company.Id, "Demo Store", "demo-store", StoreType.OnlineOnly, StoreStatus.Active, now);
            var settings = StoreSettings.Create(Guid.NewGuid(), store, currency, "Asia/Amman", deliveryEnabled: true, pickupEnabled: false);
            db.MerchantAccounts.Add(company);
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        foreach (var candidatePortal in Enum.GetValues<PortalKind>())
        {
            using var client = TestPortalOriginsHelper.CreatePortalClient(
                factory,
                candidatePortal,
                new WebApplicationFactoryClientOptions { HandleCookies = false, AllowAutoRedirect = false });
            using var resp = await client.GetAsync(path);

            if (candidatePortal == designatedPortal)
            {
                Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
            }
            else
            {
                Assert.Equal(HttpStatusCode.MisdirectedRequest, resp.StatusCode);
            }
        }
    }
}
