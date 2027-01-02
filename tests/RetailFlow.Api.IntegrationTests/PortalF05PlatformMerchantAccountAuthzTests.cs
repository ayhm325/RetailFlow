using System.Data.Common;
using System.Net;
using System.Net.Http.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using RetailFlow.Api.IntegrationTests.Helpers;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;
using RetailFlow.Infrastructure.Stores;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// PORTAL-F05 / S2-AUTHZ-F01 Phase 2: Proves fail-closed service-layer authorization in
/// <see cref="PlatformMerchantAccountService"/> (<c>ListAsync</c> and <c>GetByIdAsync</c>),
/// mandatory <see cref="ICurrentActorAccessor"/> constructor injection, zero company/store
/// database reads on rejection, and HTTP endpoint defense-in-depth.
/// </summary>
public sealed class PortalF05PlatformMerchantAccountAuthzTests
{
    private const string StrongPassword = "RetailFlow!Str0ng#Pass2026";

    private sealed class RecordingSqlInterceptor : DbCommandInterceptor
    {
        public List<string> ExecutedSql { get; } = [];

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            ExecutedSql.Add(command.CommandText);
            return base.ReaderExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            ExecutedSql.Add(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public bool TouchedMerchantOrStoreTables =>
            ExecutedSql.Any(sql =>
                sql.Contains("MerchantAccounts", StringComparison.OrdinalIgnoreCase) ||
                sql.Contains("Stores", StringComparison.OrdinalIgnoreCase));
    }

    private static RetailFlowDbContext CreateDbContext(
        string connectionString,
        RecordingSqlInterceptor? interceptor = null)
    {
        var builder = new DbContextOptionsBuilder<RetailFlowDbContext>()
            .UseSqlServer(connectionString);
        if (interceptor is not null)
        {
            builder.AddInterceptors(interceptor);
        }

        return new RetailFlowDbContext(builder.Options);
    }

    private static async Task<Guid> SeedPlatformAdminUserAsync(
        RetailFlowDbContext db,
        string email,
        bool isActive = true,
        Guid? storeId = null)
    {
        var role = await db.Roles.FirstOrDefaultAsync(r =>
            r.NormalizedName == IdentityRoleNames.PlatformAdmin.ToUpperInvariant());
        if (role is null)
        {
            role = new RetailFlowIdentityRole
            {
                Id = RetailFlowIdentityRole.GetSystemRoleId(AppRole.PlatformAdmin),
                Name = IdentityRoleNames.PlatformAdmin,
                NormalizedName = IdentityRoleNames.PlatformAdmin.ToUpperInvariant()
            };
            db.Roles.Add(role);
        }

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
            IdentityCategory = storeId.HasValue ? IdentityCategory.StoreManager : IdentityCategory.PlatformAdmin,
            IsActive = isActive,
            EmailConfirmed = true,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = DateTimeOffset.UtcNow
        });
        db.UserRoles.Add(new IdentityUserRole<Guid>
        {
            UserId = userId,
            RoleId = role.Id
        });
        await db.SaveChangesAsync();
        return userId;
    }

    [Fact]
    public async Task ServiceLayer_Constructor_ThrowsArgumentNullException_WhenActorAccessorIsNull()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(testDb.TargetConnectionString);
        await db.Database.MigrateAsync();

        var membershipSvc = new MerchantMembershipService(
            db,
            TimeProvider.System,
            TestCurrentActorAccessor.Anonymous());

        Assert.Throws<ArgumentNullException>(() =>
            new PlatformMerchantAccountService(
                db,
                new PlatformAuditLogService(db, TimeProvider.System),
                membershipSvc,
                TimeProvider.System,
                currentActorAccessor: null!));
    }

    [Fact]
    public async Task ServiceLayer_ListAndGetById_FailClosed_WithoutReadingMerchantAccounts_ForUnauthorizedActors()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        var interceptor = new RecordingSqlInterceptor();
        await using var db = CreateDbContext(testDb.TargetConnectionString, interceptor);
        await db.Database.MigrateAsync();

        var now = DateTimeOffset.UtcNow;
        var activeAdminId = await SeedPlatformAdminUserAsync(db, "active-pa@f05.test", isActive: true, storeId: null);
        var inactiveAdminId = await SeedPlatformAdminUserAsync(db, "inactive-pa@f05.test", isActive: false, storeId: null);

        var account = MerchantAccount.Create(Guid.NewGuid(), "F05 Test Company", now, slug: $"f05-co-{Guid.NewGuid():N}"[..16]);
        var store = Store.Create(Guid.NewGuid(), account.Id, "F05 Store", $"f05-st-{Guid.NewGuid():N}"[..16], StoreType.OnlineOnly, StoreStatus.Active, now);
        db.MerchantAccounts.Add(account);
        db.Stores.Add(store);
        await db.SaveChangesAsync();

        var storeScopedAdminId = await SeedPlatformAdminUserAsync(db, "scoped-pa@f05.test", isActive: true, storeId: store.Id);
        var regularUserId = Guid.NewGuid();
        db.Users.Add(new RetailFlowIdentityUser
        {
            Id = regularUserId,
            UserName = regularUserId.ToString("N"),
            NormalizedUserName = regularUserId.ToString("N").ToUpperInvariant(),
            Email = "regular@f05.test",
            NormalizedEmail = "REGULAR@F05.TEST",
            DisplayName = "Regular User",
            StoreId = store.Id,
            IdentityCategory = IdentityCategory.Customer,
            IsActive = true,
            EmailConfirmed = true,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = now
        });

        // FoundingOwner with StoreId == null granted PlatformAdmin role directly in DB (bypassing ScopedUserStore)
        // MUST still be rejected because IdentityCategory != PlatformAdmin.
        var mismatchedFoId = Guid.NewGuid();
        var paRoleId = await db.Roles
            .Where(r => r.NormalizedName == IdentityRoleNames.PlatformAdmin.ToUpperInvariant())
            .Select(r => r.Id)
            .SingleAsync();
        db.Users.Add(new RetailFlowIdentityUser
        {
            Id = mismatchedFoId,
            UserName = mismatchedFoId.ToString("N"),
            NormalizedUserName = mismatchedFoId.ToString("N").ToUpperInvariant(),
            Email = "mismatched-fo@f05.test",
            NormalizedEmail = "MISMATCHED-FO@F05.TEST",
            DisplayName = "Mismatched FoundingOwner",
            StoreId = null,
            IdentityCategory = IdentityCategory.FoundingOwner,
            IsActive = true,
            EmailConfirmed = true,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = now
        });
        db.UserRoles.Add(new IdentityUserRole<Guid>
        {
            UserId = mismatchedFoId,
            RoleId = paRoleId
        });

        // PlatformAdmin category with StoreId == null and IsActive == true, but WITHOUT any PlatformAdmin role row
        // in AspNetUserRoles -> MUST be rejected (and touch 0 MerchantAccounts/Stores rows).
        var rolelessPaId = Guid.NewGuid();
        db.Users.Add(new RetailFlowIdentityUser
        {
            Id = rolelessPaId,
            UserName = rolelessPaId.ToString("N"),
            NormalizedUserName = rolelessPaId.ToString("N").ToUpperInvariant(),
            Email = "roleless-pa@f05.test",
            NormalizedEmail = "ROLELESS-PA@F05.TEST",
            DisplayName = "Roleless PlatformAdmin",
            StoreId = null,
            IdentityCategory = IdentityCategory.PlatformAdmin,
            IsActive = true,
            EmailConfirmed = true,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = now
        });
        await db.SaveChangesAsync();

        var cases = new ICurrentActorAccessor[]
        {
            TestCurrentActorAccessor.Anonymous(),
            TestCurrentActorAccessor.ForUser(regularUserId, store.Id),
            TestCurrentActorAccessor.ForPlatformAdmin(inactiveAdminId),
            TestCurrentActorAccessor.ForPlatformAdmin(storeScopedAdminId),
            TestCurrentActorAccessor.ForPlatformAdmin(mismatchedFoId),
            TestCurrentActorAccessor.ForPlatformAdmin(rolelessPaId)
        };

        foreach (var accessor in cases)
        {
            var svc = new PlatformMerchantAccountService(
                db,
                new PlatformAuditLogService(db, TimeProvider.System),
                new MerchantMembershipService(db, TimeProvider.System, accessor),
                TimeProvider.System,
                accessor);

            interceptor.ExecutedSql.Clear();
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => svc.ListAsync(CancellationToken.None));
            Assert.False(interceptor.TouchedMerchantOrStoreTables);

            interceptor.ExecutedSql.Clear();
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => svc.GetByIdAsync(account.Id, CancellationToken.None));
            Assert.False(interceptor.TouchedMerchantOrStoreTables);
        }

        // Active platform-scoped PlatformAdmin succeeds for both ListAsync and GetByIdAsync.
        var activeAccessor = TestCurrentActorAccessor.ForPlatformAdmin(activeAdminId);
        var activeSvc = new PlatformMerchantAccountService(
            db,
            new PlatformAuditLogService(db, TimeProvider.System),
            new MerchantMembershipService(db, TimeProvider.System, activeAccessor),
            TimeProvider.System,
            activeAccessor);

        var list = await activeSvc.ListAsync(CancellationToken.None);
        Assert.Contains(list, a => a.Id == account.Id);

        var detail = await activeSvc.GetByIdAsync(account.Id, CancellationToken.None);
        Assert.NotNull(detail);
        Assert.Equal(account.Id, detail!.Id);
    }

    [Fact]
    public async Task HttpEndpoints_MerchantAccounts_Enforce401_403_And_200()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseSetting("environment", "Development");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var settings = new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:RetailFlow"] = testDb.TargetConnectionString,
                        ["RETAILFLOW_CONNECTION"] = testDb.TargetConnectionString,
                        ["Email:RequireConfiguredInProduction"] = "false",
                        ["RateLimiting:UseRedis"] = "false",
                        ["BreachedPassword:Enabled"] = "false"
                    };
                    TestDataProtectionCertHelper.ApplyTestCertificate(settings);
                    config.AddInMemoryCollection(settings);
                });
                builder.ConfigureTestServices(services =>
                {
                    services.Configure<PlatformSecurityOptions>(o =>
                    {
                        o.RequireAdminMfa = false;
                        o.RequireMerchantMfa = false;
                    });
                });
            });

        using (var mig = factory.Services.CreateScope())
        {
            await mig.ServiceProvider.GetRequiredService<RetailFlowDbContext>().Database.MigrateAsync();
        }

        Guid accountId;
        var adminEmail = $"f05-pa-{Guid.NewGuid():N}@example.test";
        var customerEmail = $"f05-cust-{Guid.NewGuid():N}@example.test";
        var storeSlug = $"f05-http-{Guid.NewGuid():N}"[..16];

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();
            var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();

            foreach (var (role, name) in new[]
                     {
                         (AppRole.PlatformAdmin, IdentityRoleNames.PlatformAdmin),
                         (AppRole.Customer, IdentityRoleNames.Customer)
                     })
            {
                if (!await roleManager.RoleExistsAsync(name))
                {
                    await roleManager.CreateAsync(new RetailFlowIdentityRole
                    {
                        Id = RetailFlowIdentityRole.GetSystemRoleId(role),
                        Name = name,
                        NormalizedName = name.ToUpperInvariant()
                    });
                }
            }

            var now = DateTimeOffset.UtcNow;
            var currency = await db.Currencies.FirstAsync();
            var account = MerchantAccount.Create(Guid.NewGuid(), "F05 HTTP Co", now, slug: $"co-{Guid.NewGuid():N}"[..16]);
            var store = Store.Create(Guid.NewGuid(), account.Id, "F05 HTTP Store", storeSlug, StoreType.OnlineOnly, StoreStatus.Active, now);
            db.MerchantAccounts.Add(account);
            db.Stores.Add(store);
            db.StoreSettings.Add(StoreSettings.Create(Guid.NewGuid(), store, currency, "Asia/Amman", deliveryEnabled: true, pickupEnabled: false));
            await db.SaveChangesAsync();
            accountId = account.Id;

            scopeAccessor.SetCurrent(IdentityLookupScope.ForPlatform());
            var adminUser = new RetailFlowIdentityUser
            {
                Id = Guid.NewGuid(),
                UserName = $"pa_{Guid.NewGuid():N}",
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

            scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(store.Id));
            var custUser = new RetailFlowIdentityUser
            {
                Id = Guid.NewGuid(),
                UserName = $"cu_{Guid.NewGuid():N}",
                Email = customerEmail,
                DisplayName = "Customer",
                StoreId = store.Id,
                IdentityCategory = IdentityCategory.Customer,
                IsActive = true,
                EmailConfirmed = true,
                CreatedAtUtc = now
            };
            Assert.True((await userManager.CreateAsync(custUser, StrongPassword)).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(custUser, IdentityRoleNames.Customer)).Succeeded);
            scopeAccessor.Clear();
        }

        // 1. Unauthenticated -> 401
        using var anonClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false
        });
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.GetAsync("/api/platform/merchant-accounts")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.GetAsync($"/api/platform/merchant-accounts/{accountId}")).StatusCode);

        // 2. Authenticated Customer -> 403
        using var custClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true
        });
        custClient.DefaultRequestHeaders.Add("X-CSRF", "1");
        var custLogin = await custClient.PostAsJsonAsync($"/api/stores/{storeSlug}/auth/login", new { Email = customerEmail, Password = StrongPassword });
        Assert.Equal(HttpStatusCode.OK, custLogin.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await custClient.GetAsync("/api/platform/merchant-accounts")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await custClient.GetAsync($"/api/platform/merchant-accounts/{accountId}")).StatusCode);

        // 3. Authenticated Active PlatformAdmin -> 200
        using var adminClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true
        });
        adminClient.DefaultRequestHeaders.Add("X-CSRF", "1");
        var adminLogin = await adminClient.PostAsJsonAsync("/api/platform/auth/login", new { Email = adminEmail, Password = StrongPassword });
        Assert.Equal(HttpStatusCode.OK, adminLogin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync("/api/platform/merchant-accounts")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync($"/api/platform/merchant-accounts/{accountId}")).StatusCode);

        // 4. PlatformAdmin deactivated in DB after obtaining a valid cookie -> subsequent request rejected (401/403).
        using (var deactivateScope = factory.Services.CreateScope())
        {
            var deactivateDb = deactivateScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            await deactivateDb.Users
                .Where(u => u.NormalizedEmail == adminEmail.ToUpperInvariant())
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, false));
        }

        var postDeactivationList = await adminClient.GetAsync("/api/platform/merchant-accounts");
        Assert.True(
            postDeactivationList.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401 or 403 after PlatformAdmin deactivation, got {postDeactivationList.StatusCode}.");

        var postDeactivationDetail = await adminClient.GetAsync($"/api/platform/merchant-accounts/{accountId}");
        Assert.True(
            postDeactivationDetail.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401 or 403 after PlatformAdmin deactivation, got {postDeactivationDetail.StatusCode}.");
    }
}
