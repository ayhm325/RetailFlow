using System.Net;
using System.Net.Http.Json;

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
/// Real HTTP API integration tests for Direct StoreStaff addition (IA-10, IA-11, IA-13)
/// against the registered endpoints on isolated disposable SQL Server LocalDB databases.
/// </summary>
public sealed class F01b09DirectStaffApiTests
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

    private static HttpClient CreateAuthedClient(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true
        });
        client.DefaultRequestHeaders.Add("X-CSRF", "1");
        client.DefaultRequestHeaders.Add("Origin", "https://localhost");
        return client;
    }

    private static async Task<Guid> SeedCustomerUserAsync(
        RetailFlowDbContext db,
        Guid storeId,
        string email,
        bool emailConfirmed = true,
        bool isActive = true)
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
            IsActive = isActive,
            EmailConfirmed = emailConfirmed,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            ConcurrencyStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        return id;
    }

    [Fact]
    public async Task DirectStoreStaffApi_EnforcesEligibility_IA10_IA11_And_IA13_MerchantOwnerIsolation()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using (var initDb = CreateDbContext(database.TargetConnectionString))
        {
            await initDb.Database.MigrateAsync();
        }

        const string password = "Str0ngPassphrase!2026";
        Guid accountAId, storeAId, storeBId, storeCId;
        string storeASlug;
        Guid foUserId, mgrUserId;
        Guid cleanCandidateId, dupInStoreAId;

        await using var factory = CreateFactory(database.TargetConnectionString);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var currency = await db.Currencies.FirstAsync(c => c.Code == "JOD");
            var now = DateTimeOffset.UtcNow;

            var accountA = MerchantAccount.Create(Guid.NewGuid(), "API-Co-A", now);
            var accountB = MerchantAccount.Create(Guid.NewGuid(), "API-Co-B", now);
            var accountC = MerchantAccount.Create(Guid.NewGuid(), "API-Co-C", now);
            accountAId = accountA.Id;

            storeASlug = $"api-a-{Guid.NewGuid():N}"[..20];
            var storeA = Store.Create(Guid.NewGuid(), accountA.Id, "Store A", storeASlug, StoreType.OnlineOnly, StoreStatus.Active, now);
            var storeB = Store.Create(Guid.NewGuid(), accountB.Id, "Store B", $"api-b-{Guid.NewGuid():N}"[..20], StoreType.OnlineOnly, StoreStatus.Active, now);
            var storeC = Store.Create(Guid.NewGuid(), accountC.Id, "Store C", $"api-c-{Guid.NewGuid():N}"[..20], StoreType.OnlineOnly, StoreStatus.Active, now);
            storeAId = storeA.Id;
            storeBId = storeB.Id;
            storeCId = storeC.Id;

            db.MerchantAccounts.AddRange(accountA, accountB, accountC);
            db.Stores.AddRange(storeA, storeB, storeC);
            db.StoreSettings.AddRange(
                StoreSettings.Create(Guid.NewGuid(), storeA, currency, "Asia/Amman", true, false),
                StoreSettings.Create(Guid.NewGuid(), storeB, currency, "Asia/Amman", true, false),
                StoreSettings.Create(Guid.NewGuid(), storeC, currency, "Asia/Amman", true, false));
            await db.SaveChangesAsync();

            var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
            var foDto = await auth.CreateMerchantOwnerAsync(storeAId, new CreateMerchantUserCommand("fo@api.test", "FO", password), CancellationToken.None);
            var mgrDto = await auth.CreateMerchantOwnerAsync(storeAId, new CreateMerchantUserCommand("mgr@api.test", "Mgr", password), CancellationToken.None);
            foUserId = foDto.UserId;
            mgrUserId = mgrDto.UserId;

            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(scope.ServiceProvider, storeAId, "fo@api.test");
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(scope.ServiceProvider, storeAId, "mgr@api.test");

            // Designate Founding Owner; demote mgrDto to Account Member (still retains IdentityRole.MerchantOwner + StoreManager!).
            var foAm = await db.MerchantAccountMemberships.SingleAsync(m => m.UserId == foUserId);
            accountA.DesignateInitialFoundingOwner(foAm);
            await db.SaveChangesAsync();

            var mgrAm = await db.MerchantAccountMemberships.SingleAsync(m => m.UserId == mgrUserId);
            mgrAm.ChangeRole(MerchantAccountMembershipRole.Member, now, "IA13Setup");
            await db.SaveChangesAsync();

            // Seed candidate users:
            cleanCandidateId = await SeedCustomerUserAsync(db, storeAId, "clean-staff@api.test", emailConfirmed: true, isActive: true);
            _ = await SeedCustomerUserAsync(db, storeAId, "unconfirmed@api.test", emailConfirmed: false, isActive: true);
            _ = await SeedCustomerUserAsync(db, storeAId, "inactive@api.test", emailConfirmed: true, isActive: false);

            // IA-11 Case 1: 1 eligible user in Store A + 2 unrelated duplicates in Stores B & C.
            dupInStoreAId = await SeedCustomerUserAsync(db, storeAId, "uniq-in-a@api.test");
            _ = await SeedCustomerUserAsync(db, storeBId, "uniq-in-a@api.test");
            _ = await SeedCustomerUserAsync(db, storeCId, "uniq-in-a@api.test");

            // IA-11 Case 2: 0 matches in Store A + 2 matches outside Store A (Stores B & C) -> MUST reject 409 email_ambiguous!
            _ = await SeedCustomerUserAsync(db, storeBId, "ambig-outside@api.test");
            _ = await SeedCustomerUserAsync(db, storeCId, "ambig-outside@api.test");
        }

        using var mgrClient = CreateAuthedClient(factory);
        Assert.Equal(HttpStatusCode.OK, (await mgrClient.PostAsJsonAsync($"/api/stores/{storeASlug}/auth/login", new LoginCommand("mgr@api.test", password))).StatusCode);

        // 1. Valid direct add creates MerchantAccountMembership(Member) + StoreMembership(StoreStaff) + audit rows.
        using var addResp = await mgrClient.PostAsJsonAsync(
            $"/api/stores/{storeASlug}/merchant/team/staff",
            new { Email = "clean-staff@api.test", Reason = "HireStaff" });
        Assert.Equal(HttpStatusCode.OK, addResp.StatusCode);

        await using (var verifyDb = CreateDbContext(database.TargetConnectionString))
        {
            var mam = await verifyDb.MerchantAccountMemberships.AsNoTracking().SingleAsync(m => m.MerchantAccountId == accountAId && m.UserId == cleanCandidateId);
            Assert.Equal(MerchantAccountMembershipRole.Member, mam.Role);
            var sm = await verifyDb.StoreMemberships.AsNoTracking().SingleAsync(s => s.StoreId == storeAId && s.MerchantAccountMembershipId == mam.Id);
            Assert.Equal(StoreMembershipRole.StoreStaff, sm.Role);
            Assert.True(await verifyDb.MembershipAuditLogs.AsNoTracking().AnyAsync(a => a.StoreMembershipId == sm.Id && a.Action == "StoreStaffAddedDirectly"));
        }

        // 2. Unconfirmed / Inactive / Self-target rejected.
        Assert.Equal(HttpStatusCode.NotFound, (await mgrClient.PostAsJsonAsync($"/api/stores/{storeASlug}/merchant/team/staff", new { Email = "unconfirmed@api.test" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await mgrClient.PostAsJsonAsync($"/api/stores/{storeASlug}/merchant/team/staff", new { Email = "inactive@api.test" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await mgrClient.PostAsJsonAsync($"/api/stores/{storeASlug}/merchant/team/staff", new { Email = "mgr@api.test" })).StatusCode);

        // 3. IA-11 REAL API: 1 match in Store A + 2 unrelated matches in B & C -> MUST select Store A user cleanly!
        using var uniqResp = await mgrClient.PostAsJsonAsync(
            $"/api/stores/{storeASlug}/merchant/team/staff",
            new { Email = "uniq-in-a@api.test" });
        Assert.Equal(HttpStatusCode.OK, uniqResp.StatusCode);
        await using (var verifyDb = CreateDbContext(database.TargetConnectionString))
        {
            Assert.True(await verifyDb.MerchantAccountMemberships.AsNoTracking().AnyAsync(m => m.MerchantAccountId == accountAId && m.UserId == dupInStoreAId));
            Assert.Equal(1, await verifyDb.MerchantAccountMemberships.AsNoTracking().CountAsync(m => m.MerchantAccountId == accountAId && m.UserId == dupInStoreAId));
        }

        // 4. IA-11 REAL API: 0 matches in Store A + 2 matches outside Store A (Stores B & C) -> MUST reject 409 email_ambiguous!
        using var ambigResp = await mgrClient.PostAsJsonAsync(
            $"/api/stores/{storeASlug}/merchant/team/staff",
            new { Email = "ambig-outside@api.test" });
        Assert.Equal(HttpStatusCode.Conflict, ambigResp.StatusCode);
        Assert.Contains("email_ambiguous", await ambigResp.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        // 5. IA-13 REAL API: StoreManager WITH IdentityRole.MerchantOwner (but Account Member) CANNOT issue StoreManager invitation -> 403!
        using var ia13Resp = await mgrClient.PostAsJsonAsync(
            $"/api/merchant-accounts/{accountAId}/stores/{storeAId}/manager-invitations",
            new { Email = "unauthorized-mgr@api.test" });
        Assert.Equal(HttpStatusCode.Forbidden, ia13Resp.StatusCode);

        // 6. IA-10 REAL API: Suspend Store A -> Direct StoreStaff add MUST fail closed with zero new rows!
        await using (var suspDb = CreateDbContext(database.TargetConnectionString))
        {
            _ = await SeedCustomerUserAsync(suspDb, storeAId, "after-suspend@api.test");
            await suspDb.Stores.Where(s => s.Id == storeAId).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, StoreStatus.Suspended));
        }

        using var suspResp = await mgrClient.PostAsJsonAsync(
            $"/api/stores/{storeASlug}/merchant/team/staff",
            new { Email = "after-suspend@api.test" });
        Assert.False(suspResp.IsSuccessStatusCode);
        await using (var verifyDb = CreateDbContext(database.TargetConnectionString))
        {
            var afterSuspendUserId = await verifyDb.Users.AsNoTracking().Where(u => u.NormalizedEmail == "AFTER-SUSPEND@API.TEST").Select(u => u.Id).SingleAsync();
            Assert.False(await verifyDb.MerchantAccountMemberships.AsNoTracking().AnyAsync(m => m.MerchantAccountId == accountAId && m.UserId == afterSuspendUserId));
        }
    }
}
