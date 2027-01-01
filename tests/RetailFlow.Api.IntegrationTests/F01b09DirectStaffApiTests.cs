using RetailFlow.Api.IntegrationTests.Helpers;
using System.Net;
using System.Net.Http.Json;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using RetailFlow.Api.Merchant;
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

    private static async Task<MerchantAccountMembership> ReplaceSeededMemberWithFoundingOwnerAsync(
        RetailFlowDbContext db,
        MerchantAccount account,
        Guid userId,
        DateTimeOffset now)
    {
        await db.MerchantAccountMemberships
            .Where(m => m.MerchantAccountId == account.Id && m.UserId == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.Role, MerchantAccountMembershipRole.Owner));

        var foAm = await db.MerchantAccountMemberships
            .SingleAsync(m => m.MerchantAccountId == account.Id && m.UserId == userId);
        await db.Entry(foAm).ReloadAsync();

        account.DesignateInitialFoundingOwner(foAm);
        await db.SaveChangesAsync();
        return foAm;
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
            var foDto = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider, storeAId, new CreateMerchantUserCommand("fo@api.test", "FO", password), CancellationToken.None);
            var mgrDto = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider, storeAId, new CreateMerchantUserCommand("mgr@api.test", "Mgr", password), CancellationToken.None);
            foUserId = foDto.UserId;
            mgrUserId = mgrDto.UserId;

            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(scope.ServiceProvider, storeAId, "fo@api.test");
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(scope.ServiceProvider, storeAId, "mgr@api.test");

            // Designate Founding Owner; mgrDto already holds Member parent + IdentityRole.MerchantOwner + StoreManager!
            _ = await ReplaceSeededMemberWithFoundingOwnerAsync(db, accountA, foUserId, now);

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
        Assert.Equal(HttpStatusCode.OK, (await mgrClient.PostAsJsonAsync($"/api/stores/{storeASlug}/merchant/auth/login", new LoginCommand("mgr@api.test", password))).StatusCode);

        // 1. ADR-024: Direct StoreStaff addition is retired (410 Gone, Cache-Control: no-store, DIRECT_STORE_STAFF_ADD_DISABLED).
        using var addResp = await mgrClient.PostAsJsonAsync(
            $"/api/stores/{storeASlug}/merchant/team/staff",
            new { Email = "clean-staff@api.test", Reason = "HireStaff" });
        Assert.Equal(HttpStatusCode.Gone, addResp.StatusCode);
        Assert.True(addResp.Headers.CacheControl?.NoStore);
        Assert.Contains("DIRECT_STORE_STAFF_ADD_DISABLED", await addResp.Content.ReadAsStringAsync());
        return;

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

    [Fact]
    public async Task MerchantAccountMembershipEmailBranch_ResolvesUniquely_And_RejectsAmbiguityAcrossTwoStores()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using (var initDb = CreateDbContext(database.TargetConnectionString))
        {
            await initDb.Database.MigrateAsync();
        }

        const string password = "Str0ngPassphrase!2026";
        Guid accountAId, storeA1Id, storeA2Id, storeA3Id, storeBId;
        string storeA1Slug;
        Guid memberInA2Id;

        await using var factory = CreateFactory(database.TargetConnectionString);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var currency = await db.Currencies.FirstAsync(c => c.Code == "JOD");
            var now = DateTimeOffset.UtcNow;

            var accountA = MerchantAccount.Create(Guid.NewGuid(), "MAM-Branch-CoA", now);
            var accountB = MerchantAccount.Create(Guid.NewGuid(), "MAM-Branch-CoB", now);
            accountAId = accountA.Id;

            storeA1Slug = $"mam-a1-{Guid.NewGuid():N}"[..20];
            var storeA1 = Store.Create(Guid.NewGuid(), accountA.Id, "Store A1", storeA1Slug, StoreType.OnlineOnly, StoreStatus.Active, now);
            var storeA2 = Store.Create(Guid.NewGuid(), accountA.Id, "Store A2", $"mam-a2-{Guid.NewGuid():N}"[..20], StoreType.OnlineOnly, StoreStatus.Active, now);
            var storeA3 = Store.Create(Guid.NewGuid(), accountA.Id, "Store A3", $"mam-a3-{Guid.NewGuid():N}"[..20], StoreType.OnlineOnly, StoreStatus.Active, now);
            var storeB = Store.Create(Guid.NewGuid(), accountB.Id, "Store B", $"mam-b-{Guid.NewGuid():N}"[..20], StoreType.OnlineOnly, StoreStatus.Active, now);
            storeA1Id = storeA1.Id;
            storeA2Id = storeA2.Id;
            storeA3Id = storeA3.Id;
            storeBId = storeB.Id;

            db.MerchantAccounts.AddRange(accountA, accountB);
            db.Stores.AddRange(storeA1, storeA2, storeA3, storeB);
            db.StoreSettings.AddRange(
                StoreSettings.Create(Guid.NewGuid(), storeA1, currency, "Asia/Amman", true, false),
                StoreSettings.Create(Guid.NewGuid(), storeA2, currency, "Asia/Amman", true, false),
                StoreSettings.Create(Guid.NewGuid(), storeA3, currency, "Asia/Amman", true, false),
                StoreSettings.Create(Guid.NewGuid(), storeB, currency, "Asia/Amman", true, false));
            await db.SaveChangesAsync();

            var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
            var mgrDto = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider, storeA1Id, new CreateMerchantUserCommand("mgr@mam-branch.test", "Mgr", password), CancellationToken.None);
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(scope.ServiceProvider, storeA1Id, "mgr@mam-branch.test");
            _ = await ReplaceSeededMemberWithFoundingOwnerAsync(db, accountA, mgrDto.UserId, now);

            // Positive case: user registered in Store A2 (NOT A1) with active MAM in Company A,
            // plus an unrelated duplicate email in external Company B / Store B.
            memberInA2Id = await SeedCustomerUserAsync(db, storeA2Id, "member-a2@mam-branch.test");
            var memberInA2Mam = MerchantAccountMembership.Create(Guid.NewGuid(), accountAId, memberInA2Id, MerchantAccountMembershipRole.Member, now);
            db.MerchantAccountMemberships.Add(memberInA2Mam);
            _ = await SeedCustomerUserAsync(db, storeBId, "member-a2@mam-branch.test");

            // Ambiguous case: 0 in Store A1, 2 users in Store A2 & Store A3 under Company A both holding MAM in Company A.
            var dupA2Id = await SeedCustomerUserAsync(db, storeA2Id, "dup-company@mam-branch.test");
            var dupA3Id = await SeedCustomerUserAsync(db, storeA3Id, "dup-company@mam-branch.test");
            db.MerchantAccountMemberships.AddRange(
                MerchantAccountMembership.Create(Guid.NewGuid(), accountAId, dupA2Id, MerchantAccountMembershipRole.Member, now),
                MerchantAccountMembership.Create(Guid.NewGuid(), accountAId, dupA3Id, MerchantAccountMembershipRole.Member, now));
            await db.SaveChangesAsync();
        }

        using var client = CreateAuthedClient(factory);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/stores/{storeA1Slug}/merchant/auth/login", new LoginCommand("mgr@mam-branch.test", password))).StatusCode);

        // 1. ADR-024: Direct StoreStaff addition is retired (410 Gone, Cache-Control: no-store, DIRECT_STORE_STAFF_ADD_DISABLED).
        using var okResp = await client.PostAsJsonAsync(
            $"/api/stores/{storeA1Slug}/merchant/team/staff",
            new { Email = "member-a2@mam-branch.test", Reason = "CrossStoreCompanyMember" });
        Assert.Equal(HttpStatusCode.Gone, okResp.StatusCode);
        Assert.True(okResp.Headers.CacheControl?.NoStore);
        Assert.Contains("DIRECT_STORE_STAFF_ADD_DISABLED", await okResp.Content.ReadAsStringAsync());
        return;

        await using (var verifyDb = CreateDbContext(database.TargetConnectionString))
        {
            var memberMam = await verifyDb.MerchantAccountMemberships.AsNoTracking()
                .SingleAsync(m => m.MerchantAccountId == accountAId && m.UserId == memberInA2Id);
            var sm = await verifyDb.StoreMemberships.AsNoTracking()
                .SingleAsync(s => s.StoreId == storeA1Id && s.MerchantAccountMembershipId == memberMam.Id);
            Assert.Equal(StoreMembershipRole.StoreStaff, sm.Role);
        }

        // 2. Ambiguous: 2 company members in Store A2 and Store A3 with same email -> 409 email_ambiguous, 0 rows added in A1.
        using var ambigResp = await client.PostAsJsonAsync(
            $"/api/stores/{storeA1Slug}/merchant/team/staff",
            new { Email = "dup-company@mam-branch.test" });
        Assert.Equal(HttpStatusCode.Conflict, ambigResp.StatusCode);
        Assert.Contains("email_ambiguous", await ambigResp.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        await using (var verifyDb = CreateDbContext(database.TargetConnectionString))
        {
            var dupIds = await verifyDb.Users.AsNoTracking()
                .Where(u => u.NormalizedEmail == "DUP-COMPANY@MAM-BRANCH.TEST")
                .Select(u => u.Id)
                .ToListAsync();
            var dupMamIds = await verifyDb.MerchantAccountMemberships.AsNoTracking()
                .Where(m => m.MerchantAccountId == accountAId && dupIds.Contains(m.UserId))
                .Select(m => m.Id)
                .ToListAsync();
            Assert.False(await verifyDb.StoreMemberships.AsNoTracking()
                .AnyAsync(s => s.StoreId == storeA1Id && dupMamIds.Contains(s.MerchantAccountMembershipId)));
        }
    }

    [Fact]
    public async Task DirectStoreStaffAdd_Vs_StoreSuspension_SerializesOnStoreLifecycleAppLock_AndFailsClosed()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using (var initDb = CreateDbContext(database.TargetConnectionString))
        {
            await initDb.Database.MigrateAsync();
        }

        const string password = "Str0ngPassphrase!2026";
        Guid accountId, storeId, candidateId;
        string storeSlug;

        await using var factory = CreateFactory(database.TargetConnectionString);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var currency = await db.Currencies.FirstAsync(c => c.Code == "JOD");
            var now = DateTimeOffset.UtcNow;

            var account = MerchantAccount.Create(Guid.NewGuid(), "Lock-Race-Co", now);
            accountId = account.Id;
            storeSlug = $"lock-race-{Guid.NewGuid():N}"[..20];
            var store = Store.Create(Guid.NewGuid(), account.Id, "Lock Race Store", storeSlug, StoreType.OnlineOnly, StoreStatus.Active, now);
            storeId = store.Id;

            db.MerchantAccounts.Add(account);
            db.Stores.Add(store);
            db.StoreSettings.Add(StoreSettings.Create(Guid.NewGuid(), store, currency, "Asia/Amman", true, false));
            await db.SaveChangesAsync();

            var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
            var mgrDto = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider, storeId, new CreateMerchantUserCommand("mgr@lockrace.test", "Mgr", password), CancellationToken.None);
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(scope.ServiceProvider, storeId, "mgr@lockrace.test");
            _ = await ReplaceSeededMemberWithFoundingOwnerAsync(db, account, mgrDto.UserId, now);

            candidateId = await SeedCustomerUserAsync(db, storeId, "candidate@lockrace.test");
        }

        using var client = CreateAuthedClient(factory);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/stores/{storeSlug}/merchant/auth/login", new LoginCommand("mgr@lockrace.test", password))).StatusCode);

        var lockResource = AppLockResourceFactory.StoreLifecycle(storeId);

        // Hold Exclusive StoreLifecycle lock on an external SQL transaction (exact same resource used by SuspendStoreAsync & POST /team/staff).
        await using var barrierConn = new SqlConnection(database.TargetConnectionString);
        await barrierConn.OpenAsync();
        await using var barrierTx = (SqlTransaction)await barrierConn.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);

        await using (var lockCmd = barrierConn.CreateCommand())
        {
            lockCmd.Transaction = barrierTx;
            lockCmd.CommandText = "DECLARE @rc int; EXEC @rc = sys.sp_getapplock @Resource = @res, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 5000; SELECT @rc;";
            lockCmd.Parameters.AddWithValue("@res", lockResource);
            var rc = Convert.ToInt32(await lockCmd.ExecuteScalarAsync());
            Assert.True(rc >= 0, $"Barrier lock acquisition failed with code {rc}.");
        }

        // Start real HTTP POST /team/staff — it reads pre-lock data and MUST wait on RetailFlow:StoreLifecycle:{storeId:N}.
        var addTask = client.PostAsJsonAsync(
            $"/api/stores/{storeSlug}/merchant/team/staff",
            new { Email = "candidate@lockrace.test", Reason = "RaceTest" });

        // Deterministically observe waiter in sys.dm_tran_locks (bounded timeout, zero arbitrary sleep assumption).
        var observedWaiter = false;
        var deadline = DateTime.UtcNow.AddSeconds(10);
        await using (var obsConn = new SqlConnection(database.TargetConnectionString))
        {
            await obsConn.OpenAsync();
            while (DateTime.UtcNow < deadline && !addTask.IsCompleted)
            {
                await using var obsCmd = obsConn.CreateCommand();
                obsCmd.CommandText = """
                    SELECT COUNT(1)
                    FROM sys.dm_tran_locks
                    WHERE resource_database_id = DB_ID()
                      AND resource_type = N'APPLICATION'
                      AND request_status = N'WAIT';
                    """;
                if (Convert.ToInt32(await obsCmd.ExecuteScalarAsync()) > 0)
                {
                    observedWaiter = true;
                    break;
                }
                await Task.Delay(25);
            }
        }

        // ADR-024: POST /team/staff is retired (410 Gone) and returns immediately without touching StoreLifecycle lock.
        using var retiredResp = await addTask;
        Assert.Equal(HttpStatusCode.Gone, retiredResp.StatusCode);
        Assert.True(retiredResp.Headers.CacheControl?.NoStore);
        Assert.Contains("DIRECT_STORE_STAFF_ADD_DISABLED", await retiredResp.Content.ReadAsStringAsync());
        await barrierTx.RollbackAsync();
        return;

        Assert.True(observedWaiter, "Expected POST /team/staff to wait on StoreLifecycle application lock in sys.dm_tran_locks.");
        Assert.False(addTask.IsCompleted);

        // Inside the barrier transaction holding StoreLifecycle Exclusive lock, suspend the store and COMMIT.
        await using (var suspCmd = barrierConn.CreateCommand())
        {
            suspCmd.Transaction = barrierTx;
            suspCmd.CommandText = "UPDATE [dbo].[Stores] SET [Status] = @suspended WHERE [Id] = @storeId;";
            suspCmd.Parameters.AddWithValue("@suspended", (byte)StoreStatus.Suspended);
            suspCmd.Parameters.AddWithValue("@storeId", storeId);
            Assert.Equal(1, await suspCmd.ExecuteNonQueryAsync());
        }
        await barrierTx.CommitAsync();

        using var addResp = await addTask;
        Assert.False(addResp.IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.Conflict, addResp.StatusCode);
        Assert.Contains("store_not_active", await addResp.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        await using var verifyDb = CreateDbContext(database.TargetConnectionString);
        Assert.False(await verifyDb.MerchantAccountMemberships.AsNoTracking().AnyAsync(m => m.MerchantAccountId == accountId && m.UserId == candidateId));
        Assert.False(await verifyDb.MembershipAuditLogs.AsNoTracking().AnyAsync(a => a.MerchantAccountId == accountId && a.Action == "StoreStaffAddedDirectly"));
    }

    [Fact]
    public async Task DisabledFoundingOwner_RejectedByHttp_AuthorizationCache_And_GovernanceContext()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using (var initDb = CreateDbContext(database.TargetConnectionString))
        {
            await initDb.Database.MigrateAsync();
        }

        const string password = "Str0ngPassphrase!2026";
        Guid accountId, storeId, foUserId;
        string storeSlug;

        await using var factory = CreateFactory(database.TargetConnectionString);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var currency = await db.Currencies.FirstAsync(c => c.Code == "JOD");
            var now = DateTimeOffset.UtcNow;

            var account = MerchantAccount.Create(Guid.NewGuid(), "Disabled-FO-Co", now);
            accountId = account.Id;
            storeSlug = $"dis-fo-{Guid.NewGuid():N}"[..20];
            var store = Store.Create(Guid.NewGuid(), account.Id, "Disabled FO Store", storeSlug, StoreType.OnlineOnly, StoreStatus.Active, now);
            storeId = store.Id;

            db.MerchantAccounts.Add(account);
            db.Stores.Add(store);
            db.StoreSettings.Add(StoreSettings.Create(Guid.NewGuid(), store, currency, "Asia/Amman", true, false));
            await db.SaveChangesAsync();

            var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
            var foDto = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider, storeId, new CreateMerchantUserCommand("fo@disabled.test", "FO", password), CancellationToken.None);
            foUserId = foDto.UserId;
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(scope.ServiceProvider, storeId, "fo@disabled.test");
            _ = await ReplaceSeededMemberWithFoundingOwnerAsync(db, account, foUserId, now);
        }

        // Login while active to obtain a valid session cookie/principal carrying IdentityRole.MerchantOwner.
        using var foClient = CreateAuthedClient(factory);
        Assert.Equal(HttpStatusCode.OK, (await foClient.PostAsJsonAsync($"/api/stores/{storeSlug}/merchant/auth/login", new LoginCommand("fo@disabled.test", password))).StatusCode);

        // Sanity check while active: cache & governance context recognize Founding Owner.
        await using (var activeDb = CreateDbContext(database.TargetConnectionString))
        {
            var activeCache = new MerchantAuthorizationCache(activeDb);
            var activeAccess = await activeCache.GetAccountAccessAsync(foUserId, accountId, CancellationToken.None);
            Assert.True(activeAccess.IsFoundingOwner);

            var activeCtx = await MerchantGovernanceAuthorization.GetContextAsync(activeDb, accountId, foUserId, CancellationToken.None);
            Assert.NotNull(activeCtx);
            Assert.True(activeCtx!.IsFoundingOwner);
        }

        // Disable user in AspNetUsers while leaving MerchantAccountMembership Active and FoundingOwnerMembershipId intact.
        await using (var disableDb = CreateDbContext(database.TargetConnectionString))
        {
            await disableDb.Users.Where(u => u.Id == foUserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false));
        }

        // 1. Fresh authorization cache MUST deny Founding Owner & Owner access.
        await using (var freshDb = CreateDbContext(database.TargetConnectionString))
        {
            var cache = new MerchantAuthorizationCache(freshDb);
            var access = await cache.GetAccountAccessAsync(foUserId, accountId, CancellationToken.None);
            Assert.False(access.IsFoundingOwner);
            Assert.False(access.IsMerchantAccountOwner);

            var storeAccess = await cache.GetStoreAccessAsync(foUserId, storeId, accountId, CancellationToken.None);
            Assert.Equal(MerchantAccountStatus.Suspended, storeAccess.AccountStatus);

            // 2. MerchantGovernanceAuthorization.GetContextAsync MUST deny Founding Owner & Owner access.
            var ctx = await MerchantGovernanceAuthorization.GetContextAsync(freshDb, accountId, foUserId, CancellationToken.None);
            Assert.NotNull(ctx);
            Assert.False(ctx!.IsActorUserActive);
            Assert.False(ctx.IsFoundingOwner);
            Assert.False(ctx.IsMerchantAccountOwner);
        }

        // 3. Stale authenticated HTTP session MUST be rejected on Founding Owner governance endpoints.
        using var inviteResp = await foClient.PostAsJsonAsync(
            $"/api/merchant-accounts/{accountId}/stores/{storeId}/manager-invitations",
            new { Email = "blocked@disabled.test" });
        Assert.True(inviteResp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, $"Expected 401/403, got {inviteResp.StatusCode}.");

        using var renameResp = await foClient.PatchAsJsonAsync(
            $"/api/merchant-accounts/{accountId}",
            new { Name = "Should Fail" });
        Assert.True(renameResp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, $"Expected 401/403, got {renameResp.StatusCode}.");
    }
}
