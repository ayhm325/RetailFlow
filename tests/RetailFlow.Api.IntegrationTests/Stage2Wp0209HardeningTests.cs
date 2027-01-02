using RetailFlow.Api.IntegrationTests.Helpers;
using System.Net;
using System.Net.Http.Json;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using RetailFlow.Api.Auth;
using RetailFlow.Application.Identity;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// WP-02-09 final hardening and security regression suite:
/// - Cross-store ValidatePrincipal enforces home-store collision/SecurityStamp/IsActive/MFA checks
///   while preserving ShouldRenew = false and restoring route Store scope.
/// - Customer-only cookies remain strictly store-bound without destroying Store A tickets.
/// - Deterministic concurrent Owner-set / Admin-to-Owner serialization via L2 -> L3 app locks.
/// - 2-Merchant OWASP isolation matrix and partial Store revocation verification.
/// </summary>
public sealed class Stage2Wp0209HardeningTests
{
    private static RetailFlowDbContext CreateDbContext(string connectionString) =>
        new(new DbContextOptionsBuilder<RetailFlowDbContext>()
            .UseSqlServer(connectionString)
            .Options);

    private static WebApplicationFactory<Program> CreateFactory(string connectionString)
    {
        return new WebApplicationFactory<Program>()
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
                    services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.Zero);
                });
            });
    }

    private static async Task<(Guid AccountId, Guid StoreId)> SeedAccountAndStoreAsync(
        string connectionString,
        Guid? existingAccountId,
        string slug)
    {
        var now = DateTimeOffset.UtcNow;
        var accountId = existingAccountId ?? Guid.NewGuid();
        var storeId = Guid.NewGuid();

        await using var db = CreateDbContext(connectionString);
        if (!existingAccountId.HasValue)
        {
            db.MerchantAccounts.Add(MerchantAccount.Create(accountId, slug, now));
        }

        var currency = await db.Currencies.FirstAsync(c => c.Code == "JOD");
        var store = Store.Create(storeId, accountId, slug, slug, StoreType.OnlineOnly, StoreStatus.Active, now);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, currency, "Asia/Amman", deliveryEnabled: true, pickupEnabled: false);
        db.Stores.Add(store);
        db.StoreSettings.Add(settings);
        await db.SaveChangesAsync();
        return (accountId, storeId);
    }

    private static async Task<Guid> SeedMembershipAsync(
        RetailFlowDbContext db,
        Guid accountId,
        Guid userId,
        MerchantAccountMembershipRole accountRole,
        Guid actorId,
        params (Guid StoreId, StoreMembershipRole Role)[] stores)
    {
        var now = DateTimeOffset.UtcNow;
        var acctMembership = accountRole == MerchantAccountMembershipRole.Owner
            ? MerchantAccountMembership.CreateInitialFoundingOwner(
                Guid.NewGuid(),
                accountId,
                userId,
                now)
            : MerchantAccountMembership.Create(
                Guid.NewGuid(),
                accountId,
                userId,
                accountRole,
                now);
        db.MerchantAccountMemberships.Add(acctMembership);

        Guid? firstStoreMembershipId = null;
        foreach (var (storeId, role) in stores)
        {
            var sm = StoreMembership.Create(
                Guid.NewGuid(),
                accountId,
                storeId,
                acctMembership.Id,
                role,
                now);
            db.StoreMemberships.Add(sm);
            firstStoreMembershipId ??= sm.Id;
        }

        db.MembershipAuditLogs.Add(MembershipAuditLog.Create(
            Guid.NewGuid(),
            accountId,
            stores.Length > 0 ? stores[0].StoreId : null,
            acctMembership.Id,
            firstStoreMembershipId,
            actorId,
            "Wp0209SeedMembership",
            previousRole: null,
            newRole: (short)accountRole,
            previousStatus: null,
            newStatus: MembershipStatus.Active,
            reason: null,
            now));

        await db.SaveChangesAsync();
        return acctMembership.Id;
    }

    [Fact]
    public async Task CrossStoreMerchant_ValidatePrincipal_EnforcesHomeStoreChecks_AndNeverRenewsCrossScope()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            await db.Database.MigrateAsync();
        }

        var (accountA, storeA1) = await SeedAccountAndStoreAsync(database.TargetConnectionString, null, "wp0209-a1");
        var (_, storeA2) = await SeedAccountAndStoreAsync(database.TargetConnectionString, accountA, "wp0209-a2");
        const string email = "multi@wp0209.test";
        const string password = "Str0ngPassphrase!2026";
        Guid merchantId;

        await using var factory = CreateFactory(database.TargetConnectionString);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
            var dto = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider,
                storeA1,
                new CreateMerchantUserCommand(email, "Multi Owner", password),
                CancellationToken.None);
            merchantId = dto.UserId;
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(scope.ServiceProvider, storeA1, email);

            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var acctMembershipId = await db.MerchantAccountMemberships
                .Where(m => m.MerchantAccountId == accountA && m.UserId == merchantId)
                .Select(m => m.Id)
                .SingleAsync();
            var smA2 = StoreMembership.Create(
                Guid.NewGuid(),
                accountA,
                storeA2,
                acctMembershipId,
                StoreMembershipRole.StoreManager,
                DateTimeOffset.UtcNow);
            db.StoreMemberships.Add(smA2);
            await db.SaveChangesAsync();
        }

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true
        });
        client.DefaultRequestHeaders.Add("X-CSRF", "1");
        client.DefaultRequestHeaders.Add("Origin", "https://localhost");

        using var loginResp = await client.PostAsJsonAsync(
            "/api/stores/wp0209-a1/merchant/auth/login",
            new LoginCommand(email, password));
        Assert.True(loginResp.StatusCode == HttpStatusCode.OK, $"Expected 200 on login, got {(int)loginResp.StatusCode}: {await loginResp.Content.ReadAsStringAsync()}");

        DateTimeOffset expiresBefore;
        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            expiresBefore = await db.SessionTickets
                .Where(t => t.UserId == merchantId)
                .Select(t => t.ExpiresAtUtc)
                .SingleAsync();
        }

        // 1. Valid cross-store Merchant request succeeds and does NOT renew SessionTicket.
        using var okA2 = await client.GetAsync("/api/stores/wp0209-a2/merchant/orders");
        Assert.Equal(HttpStatusCode.OK, okA2.StatusCode);

        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            var expiresAfter = await db.SessionTickets
                .Where(t => t.UserId == merchantId)
                .Select(t => t.ExpiresAtUtc)
                .SingleAsync();
            Assert.Equal(expiresBefore, expiresAfter);
        }

        // 2. Rotate SecurityStamp in home store (A1) -> cross-store request to A2 must FAIL CLOSED (401).
        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            await db.Users
                .Where(u => u.Id == merchantId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.SecurityStamp, Guid.NewGuid().ToString("N")));
        }

        using var deniedAfterStamp = await client.GetAsync("/api/stores/wp0209-a2/merchant/orders");
        Assert.Equal(HttpStatusCode.Unauthorized, deniedAfterStamp.StatusCode);

        // 3. Re-login, then deactivate user (IsActive = false) in A1 -> cross-store request to A2 must FAIL CLOSED (401).
        using var loginResp2 = await client.PostAsJsonAsync(
            "/api/stores/wp0209-a1/merchant/auth/login",
            new LoginCommand(email, password));
        Assert.Equal(HttpStatusCode.OK, loginResp2.StatusCode);

        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            await db.Users
                .Where(u => u.Id == merchantId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false));
        }

        using var deniedInactive = await client.GetAsync("/api/stores/wp0209-a2/merchant/orders");
        Assert.Equal(HttpStatusCode.Unauthorized, deniedInactive.StatusCode);
    }

    [Fact]
    public async Task CrossStoreMerchant_MfaDisabledInHomeStore_RejectsCrossStoreRequest()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            await db.Database.MigrateAsync();
        }

        var (accountA, storeA1) = await SeedAccountAndStoreAsync(database.TargetConnectionString, null, "wp0209-mfa-a1");
        var (_, storeA2) = await SeedAccountAndStoreAsync(database.TargetConnectionString, accountA, "wp0209-mfa-a2");

        await using var dbSeed = CreateDbContext(database.TargetConnectionString);
        var userId = Guid.NewGuid();
        var user = new RetailFlowIdentityUser
        {
            Id = userId,
            StoreId = storeA1,
            UserName = userId.ToString("N"),
            NormalizedUserName = userId.ToString("N").ToUpperInvariant(),
            Email = "mfa@wp0209.test",
            NormalizedEmail = "MFA@WP0209.TEST",
            DisplayName = "MFA User",
            IsActive = true,
            EmailConfirmed = true,
            TwoFactorEnabled = false,
            MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        dbSeed.Users.Add(user);
        await dbSeed.SaveChangesAsync();
        await SeedMembershipAsync(
            dbSeed,
            accountA,
            userId,
            MerchantAccountMembershipRole.Owner,
            userId,
            (storeA1, StoreMembershipRole.StoreManager),
            (storeA2, StoreMembershipRole.StoreManager));

        var scopeAccessor = new IdentityLookupScopeAccessor();
        scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeA2));
        var roleStore = new Microsoft.AspNetCore.Identity.EntityFrameworkCore.RoleStore<RetailFlowIdentityRole, RetailFlowDbContext, Guid>(dbSeed);
        var userStore = new ScopedUserStore(
            dbSeed,
            scopeAccessor,
            new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider(),
            Options.Create(new IdentityOptions()));
        var userManager = new UserManager<RetailFlowIdentityUser>(
            userStore,
            Options.Create(new IdentityOptions()),
            new PasswordHasher<RetailFlowIdentityUser>(),
            [],
            [],
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            new ServiceCollection()
                .AddLogging()
                .AddScoped<ISecurityStampValidator, SecurityStampValidator<RetailFlowIdentityUser>>()
                .AddSingleton<IUserClaimsPrincipalFactory<RetailFlowIdentityUser>, TestClaimsFactory>()
                .AddSingleton(userStore)
                .BuildServiceProvider(),
            NullLogger<UserManager<RetailFlowIdentityUser>>.Instance);

        var sp = new ServiceCollection()
            .AddLogging()
            .AddAuthentication()
            .AddCookie(IdentityConstants.ApplicationScheme)
            .Services
            .AddSingleton<IHttpContextAccessor, HttpContextAccessor>()
            .AddSingleton<UserManager<RetailFlowIdentityUser>>(userManager)
            .AddSingleton<IUserClaimsPrincipalFactory<RetailFlowIdentityUser>, TestClaimsFactory>()
            .AddSingleton<ISecurityStampValidator, SecurityStampValidator<RetailFlowIdentityUser>>()
            .AddSingleton<SignInManager<RetailFlowIdentityUser>>(s =>
                new SignInManager<RetailFlowIdentityUser>(
                    userManager,
                    s.GetRequiredService<IHttpContextAccessor>(),
                    s.GetRequiredService<IUserClaimsPrincipalFactory<RetailFlowIdentityUser>>(),
                    Options.Create(new IdentityOptions()),
                    NullLogger<SignInManager<RetailFlowIdentityUser>>.Instance,
                    s.GetRequiredService<IAuthenticationSchemeProvider>(),
                    new DefaultUserConfirmation<RetailFlowIdentityUser>()))
            .BuildServiceProvider();

        var httpContext = new DefaultHttpContext { RequestServices = sp };
        sp.GetRequiredService<IHttpContextAccessor>().HttpContext = httpContext;
        var principal = new System.Security.Claims.ClaimsPrincipal(
            new System.Security.Claims.ClaimsIdentity(
                [
                    new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, userId.ToString()),
                    new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Role, nameof(AppRole.MerchantOwner)),
                    new System.Security.Claims.Claim("store_id", storeA1.ToString()),
                    new System.Security.Claims.Claim("amr", "mfa"),
                    new System.Security.Claims.Claim("mfa_enrolled", "true")
                ],
                IdentityConstants.ApplicationScheme));
        var props = new AuthenticationProperties { IssuedUtc = DateTimeOffset.UtcNow };
        var validateCtx = new CookieValidatePrincipalContext(
            httpContext,
            new AuthenticationScheme(IdentityConstants.ApplicationScheme, null, typeof(CookieAuthenticationHandler)),
            new CookieAuthenticationOptions(),
            new AuthenticationTicket(principal, props, IdentityConstants.ApplicationScheme));

        var events = new RetailFlowCookieEvents(
            userManager,
            dbSeed,
            scopeAccessor,
            Options.Create(new PlatformSecurityOptions { RequireMerchantMfa = true }),
            TimeProvider.System,
            NullLogger<RetailFlowCookieEvents>.Instance,
            Options.Create(new PortalOriginsOptions()),
            new Microsoft.Extensions.Hosting.Internal.HostingEnvironment
            {
                EnvironmentName = Microsoft.Extensions.Hosting.Environments.Development
            });

        // Verify cross-store MFA-disabled fails closed (rejects principal) AND restores route scope A2 AND ShouldRenew=false.
        await events.ValidatePrincipal(validateCtx);
        Assert.Null(validateCtx.Principal);
        Assert.False(validateCtx.ShouldRenew);
        Assert.Equal(storeA2, scopeAccessor.Current?.StoreId);
    }

    [Fact]
    public async Task Concurrent_OwnerDemotion_And_AdminPromotion_SerializeUnderL2L3_PreservingLastActiveOwner()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var dbSetup = CreateDbContext(database.TargetConnectionString);
        await dbSetup.Database.MigrateAsync();

        var (accountId, storeId) = await SeedAccountAndStoreAsync(database.TargetConnectionString, null, "wp0209-race");
        var owner1Id = Guid.NewGuid();
        var adminId = Guid.NewGuid();

        foreach (var (uid, email) in new[] { (owner1Id, "o1@wp0209.test"), (adminId, "adm@wp0209.test") })
        {
            dbSetup.Users.Add(new RetailFlowIdentityUser
            {
                Id = uid,
                StoreId = storeId,
                UserName = uid.ToString("N"),
                NormalizedUserName = uid.ToString("N").ToUpperInvariant(),
                Email = email,
                NormalizedEmail = email.ToUpperInvariant(),
                DisplayName = email,
                IsActive = true,
                EmailConfirmed = true,
                SecurityStamp = Guid.NewGuid().ToString("N"),
                CreatedAtUtc = DateTimeOffset.UtcNow
            });
        }
        await dbSetup.SaveChangesAsync();

        var owner1MembershipId = await SeedMembershipAsync(dbSetup, accountId, owner1Id, MerchantAccountMembershipRole.Owner, owner1Id, (storeId, StoreMembershipRole.StoreManager));
        var adminMembershipId = await SeedMembershipAsync(dbSetup, accountId, adminId, MerchantAccountMembershipRole.Admin, owner1Id, (storeId, StoreMembershipRole.StoreManager));

        var foAcct = await dbSetup.MerchantAccounts.SingleAsync(a => a.Id == accountId);
        var foMem = await dbSetup.MerchantAccountMemberships.SingleAsync(m => m.Id == owner1MembershipId);
        foAcct.DesignateInitialFoundingOwner(foMem);
        await dbSetup.SaveChangesAsync();

        await using var db1 = CreateDbContext(database.TargetConnectionString);
        await using var db2 = CreateDbContext(database.TargetConnectionString);
        var svc1 = new MerchantMembershipService(db1, TimeProvider.System, TestCurrentActorAccessor.ForUser(owner1Id));
        var svc2 = new MerchantMembershipService(db2, TimeProvider.System, TestCurrentActorAccessor.ForUser(owner1Id));

        // Simultaneously promote Admin -> Owner and attempt to demote the original Owner -> Admin.
        var promoteTask = svc1.ChangeRoleAsync(adminMembershipId, MerchantAccountMembershipRole.Owner, owner1Id, "Promote", CancellationToken.None);
        var demoteTask = svc2.ChangeRoleAsync(owner1MembershipId, MerchantAccountMembershipRole.Admin, owner1Id, "Demote", CancellationToken.None);

        var results = await Task.WhenAll(promoteTask, demoteTask);

        // Under the single-FoundingOwner invariant (v8), both interactive promotion to Owner
        // and demotion from Owner are rejected with AdditionalOwnerDisabled, leaving exactly 1 active Owner.
        await using var dbVerify = CreateDbContext(database.TargetConnectionString);
        var activeOwners = await dbVerify.MerchantAccountMemberships
            .CountAsync(m => m.MerchantAccountId == accountId && m.Role == MerchantAccountMembershipRole.Owner && m.Status == MembershipStatus.Active);
        Assert.Equal(1, activeOwners);
        Assert.False(results[0].Succeeded);
        Assert.Equal("AdditionalOwnerDisabled", results[0].ErrorCode);
        Assert.False(results[1].Succeeded);
        Assert.Equal("AdditionalOwnerDisabled", results[1].ErrorCode);
    }

    [Fact]
    public async Task PartialStoreRevocation_And_TwoMerchantIsolation_EnforcedFailClosed()
    {
        await using var database = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            await db.Database.MigrateAsync();
        }

        var (accountA, storeA1) = await SeedAccountAndStoreAsync(database.TargetConnectionString, null, "wp0209-iso-a1");
        var (_, storeA2) = await SeedAccountAndStoreAsync(database.TargetConnectionString, accountA, "wp0209-iso-a2");
        var (accountB, storeB1) = await SeedAccountAndStoreAsync(database.TargetConnectionString, null, "wp0209-iso-b1");
        const string password = "Str0ngPassphrase!2026";
        Guid ownerAId;

        await using var factory = CreateFactory(database.TargetConnectionString);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
            var ownerA = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider,
                storeA1,
                new CreateMerchantUserCommand("ownera@wp0209.test", "Owner A", password),
                CancellationToken.None);
            ownerAId = ownerA.UserId;
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(scope.ServiceProvider, storeA1, "ownera@wp0209.test");

            await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider,
                storeB1,
                new CreateMerchantUserCommand("ownerb@wp0209.test", "Owner B", password),
                CancellationToken.None);
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(scope.ServiceProvider, storeB1, "ownerb@wp0209.test");

            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var acctMembershipA = await db.MerchantAccountMemberships
                .Where(m => m.MerchantAccountId == accountA && m.UserId == ownerAId)
                .Select(m => m.Id)
                .SingleAsync();
            db.StoreMemberships.Add(StoreMembership.Create(
                Guid.NewGuid(),
                accountA,
                storeA2,
                acctMembershipA,
                StoreMembershipRole.StoreManager,
                DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }

        using var clientA = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true
        });
        clientA.DefaultRequestHeaders.Add("X-CSRF", "1");
        clientA.DefaultRequestHeaders.Add("Origin", "https://localhost");

        using var loginA = await clientA.PostAsJsonAsync(
            "/api/stores/wp0209-iso-a1/merchant/auth/login",
            new LoginCommand("ownera@wp0209.test", password));
        Assert.True(loginA.StatusCode == HttpStatusCode.OK, $"Expected 200 on loginA, got {(int)loginA.StatusCode}: {await loginA.Content.ReadAsStringAsync()}");

        // Cross-account access to Account B memberships returns 403 Forbidden.
        using var crossAcct = await clientA.GetAsync($"/api/merchant-accounts/{accountB}/memberships");
        Assert.Equal(HttpStatusCode.Forbidden, crossAcct.StatusCode);

        // Cross-account store access returns 403 Forbidden.
        using var crossStore = await clientA.GetAsync("/api/stores/wp0209-iso-b1/merchant/orders");
        Assert.Equal(HttpStatusCode.Forbidden, crossStore.StatusCode);

        // Revoke Store A1 membership only -> A1 denied (403), A2 remains alive (200).
        await using (var db = CreateDbContext(database.TargetConnectionString))
        {
            var smA1 = await db.StoreMemberships.SingleAsync(sm => sm.StoreId == storeA1);
            smA1.Revoke("PartialRevokeTest", DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await clientA.GetAsync("/api/stores/wp0209-iso-a1/merchant/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await clientA.GetAsync("/api/stores/wp0209-iso-a2/merchant/orders")).StatusCode);
    }

    private sealed class TestClaimsFactory : IUserClaimsPrincipalFactory<RetailFlowIdentityUser>
    {
        public Task<System.Security.Claims.ClaimsPrincipal> CreateAsync(RetailFlowIdentityUser user) =>
            Task.FromResult(new System.Security.Claims.ClaimsPrincipal(
                new System.Security.Claims.ClaimsIdentity(
                    [
                        new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, user.Id.ToString()),
                        new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Role, nameof(AppRole.MerchantOwner)),
                        new System.Security.Claims.Claim("store_id", user.StoreId?.ToString() ?? string.Empty)
                    ],
                    IdentityConstants.ApplicationScheme)));
    }
}
