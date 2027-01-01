using RetailFlow.Api.IntegrationTests.Helpers;
using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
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

public sealed class Remediation08Tests
{
    [Fact]
    public async Task D03_RetiredPoliciesRemoved_AndRoleMutationEndpointReturns410NoStore()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = CreateAuthorizedPlatformFactory(testDb.TargetConnectionString);

        // 1. Verify obsolete policies are NOT registered while PlatformAdmin IS registered
        using (var scope = factory.Services.CreateScope())
        {
            var policyProvider = scope.ServiceProvider.GetRequiredService<IAuthorizationPolicyProvider>();
            Assert.NotNull(await policyProvider.GetPolicyAsync("PlatformAdmin"));
            Assert.Null(await policyProvider.GetPolicyAsync(IdentityRoleNames.PlatformSuperAdmin));
            Assert.Null(await policyProvider.GetPolicyAsync(IdentityRoleNames.PlatformOperations));
            Assert.Null(await policyProvider.GetPolicyAsync(IdentityRoleNames.PlatformSupport));
            Assert.Null(await policyProvider.GetPolicyAsync(IdentityRoleNames.PlatformSecurity));
        }

        // 2. Verify POST /api/platform/admins/{id}/roles returns 410 Gone, Cache-Control: no-store, PLATFORM_SCOPED_ROLES_DISABLED
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });
        client.DefaultRequestHeaders.Add("X-CSRF", "1");

        // Send malformed body to prove no request body binding occurs before returning 410
        using var response = await client.PostAsync(
            $"/api/platform/admins/{Guid.NewGuid()}/roles",
            new StringContent("{not-json", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.Gone, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        Assert.Equal("PLATFORM_SCOPED_ROLES_DISABLED", doc.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task D04_AuditFailureRollsBackPlatformMutations_AndSuccessWritesAuditInSameTransaction()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(testDb.TargetConnectionString);
        await db.Database.MigrateAsync();

        var dataProtection = DataProtectionProvider.Create("RetailFlow.Tests");
        var adminId = await F01bTestActorHelper.EnsureActivePlatformAdminAsync(db);
        var actorAccessor = TestCurrentActorAccessor.ForPlatformAdmin(adminId);
        var actor = new PlatformAuditActor(adminId, "admin@retailflow.test", "corr-08", "127.0.0.1");
        var failingAudit = new ThrowingPlatformAuditLogService();
        var failingService = new PlatformStoreService(db, dataProtection, failingAudit, actorAccessor);

        // 1. CreateStore failure on audit rolls back Store + StoreSettings
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            failingService.CreateStoreAsync(
                new CreateStoreCommand("Rollback Store", "rollback-store", StoreType.OnlineOnly, "JOD", "UTC", true, false),
                actor,
                CancellationToken.None));
        db.ChangeTracker.Clear();
        Assert.Equal(0, await db.Stores.CountAsync());
        Assert.Equal(0, await db.StoreSettings.CountAsync());

        // 2. Successful CreateStore persists Store + StoreSettings + StoreCreated audit atomically
        var realAudit = new PlatformAuditLogService(db, TimeProvider.System);
        var realService = new PlatformStoreService(db, dataProtection, realAudit, actorAccessor);
        var created = await realService.CreateStoreAsync(
            new CreateStoreCommand("Committed Store", "committed-store", StoreType.OnlineOnly, "JOD", "UTC", true, false),
            actor,
            CancellationToken.None);
        await realService.ApproveStoreAsync(created.Id, actor, CancellationToken.None);
        db.ChangeTracker.Clear();
        Assert.Equal(1, await db.Stores.CountAsync());
        Assert.True(await db.PlatformAuditLogs.AnyAsync(a => a.Action == "StoreCreated" && a.TargetStoreId == created.Id));

        // 3. UpdateStore failure on audit rolls back StoreType change
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            failingService.UpdateStoreAsync(
                created.Id,
                new UpdatePlatformStoreCommand(StoreType.Physical, true, true),
                actor,
                CancellationToken.None));
        db.ChangeTracker.Clear();
        Assert.Equal(StoreType.OnlineOnly, (await db.Stores.AsNoTracking().SingleAsync(s => s.Id == created.Id)).StoreType);

        // 4. Legacy CreateMerchantInvitation / ResendMerchantInvitation are permanently disabled (IA-01).
        await Assert.ThrowsAsync<StoreOperationException>(() =>
            failingService.CreateMerchantInvitationAsync(
                created.Id,
                actor.UserId!.Value,
                new CreateMerchantInvitationCommand("owner@committed.test"),
                actor,
                CancellationToken.None));
        db.ChangeTracker.Clear();
        Assert.Equal(0, await db.MerchantInvitations.CountAsync());
        Assert.Equal(0, await db.EmailOutboxMessages.CountAsync());

        // Seed valid StoreScoped invitation for revoke audit-failure rollback test.
        var createdAcctId = await db.Stores.AsNoTracking().Where(s => s.Id == created.Id).Select(s => s.MerchantAccountId).SingleAsync();
        var inv = MerchantInvitation.CreateStoreScoped(
            Guid.NewGuid(), createdAcctId, created.Id, MerchantAccountMembershipRole.Member, StoreMembershipRole.StoreManager,
            "owner@committed.test", adminId, System.Security.Cryptography.SHA256.HashData(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)),
            null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(2));
        db.MerchantInvitations.Add(inv);
        await db.SaveChangesAsync();

        // 5. Legacy ResendMerchantInvitation is permanently disabled (IA-01).
        await Assert.ThrowsAsync<StoreOperationException>(() =>
            failingService.ResendMerchantInvitationAsync(created.Id, inv.Id, actor, CancellationToken.None));

        // 6. RevokeMerchantInvitation failure on audit rolls back status transition
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            failingService.RevokeMerchantInvitationAsync(created.Id, inv.Id, actor, CancellationToken.None));
        db.ChangeTracker.Clear();
        Assert.Equal(MerchantInvitationStatus.Pending, (await db.MerchantInvitations.AsNoTracking().SingleAsync(i => i.Id == inv.Id)).Status);
    }

    [Fact]
    public async Task D04_CreateMerchantOwnerAndRealSqlTriggerRollback_VerifyAtomicityOnFreshDbContext()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["AllowedHosts"] = "localhost",
                    ["RETAILFLOW_CONNECTION"] = testDb.TargetConnectionString,
                    ["ConnectionStrings:RetailFlow"] = testDb.TargetConnectionString,
                    ["Email:RequireConfiguredInProduction"] = "false",
                    ["BreachedPassword:Enabled"] = "false",
                    ["RateLimiting:UseRedis"] = "false"
                });
            });
        });

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        await db.Database.MigrateAsync();

        var adminId = await F01bTestActorHelper.EnsureActivePlatformAdminAsync(db);
        var platformStoreService = new PlatformStoreService(
            db,
            scope.ServiceProvider.GetRequiredService<IDataProtectionProvider>(),
            scope.ServiceProvider.GetRequiredService<IPlatformAuditLogService>(),
            F01bTestActorHelper.ForPlatformAdmin(adminId),
            TimeProvider.System);
        var authService = scope.ServiceProvider.GetRequiredService<IAuthService>();
        var actor = new PlatformAuditActor(adminId, "admin-d04@retailflow.test", "corr-d04-real", "127.0.0.1");

        // Create baseline active store for CreateMerchantOwner tests
        var baseStore = await platformStoreService.CreateStoreAsync(
            new CreateStoreCommand("D04 Base Store", "d04-base-store", StoreType.OnlineOnly, "JOD", "UTC", true, false),
            actor,
            CancellationToken.None);
        await platformStoreService.ApproveStoreAsync(baseStore.Id, actor, CancellationToken.None);

        // Business failure test: duplicate slug must persist ZERO extra audit rows
        await Assert.ThrowsAsync<StoreOperationException>(() =>
            platformStoreService.CreateStoreAsync(
                new CreateStoreCommand("Duplicate Store", "d04-base-store", StoreType.OnlineOnly, "JOD", "UTC", true, false),
                actor,
                CancellationToken.None));

        await using (var verifyDb = CreateDbContext(testDb.TargetConnectionString))
        {
            Assert.Equal(1, await verifyDb.Stores.CountAsync(s => s.Slug == "d04-base-store"));
            Assert.Equal(1, await verifyDb.PlatformAuditLogs.CountAsync(a => a.Action == "StoreCreated" && a.TargetStoreId == baseStore.Id));
        }

        // Install a real SQL Server trigger on the disposable DB to force an actual DB-level audit insert failure
        await db.Database.ExecuteSqlRawAsync(@"
CREATE TRIGGER dbo.TR_Test_FailPlatformAuditInsert
ON dbo.PlatformAuditLogs
AFTER INSERT
AS
BEGIN
    RAISERROR('Simulated SQL PlatformAuditLogs insert failure', 16, 1);
    ROLLBACK TRANSACTION;
END");

        try
        {
            // 1. Real DB audit failure rolls back CreateStore (Store + StoreSettings + Audit)
            await using (var triggerScope1 = factory.Services.CreateAsyncScope())
            {
                var scopedStoreService = triggerScope1.ServiceProvider.GetRequiredService<IPlatformStoreService>();
                await Assert.ThrowsAnyAsync<Exception>(() =>
                    scopedStoreService.CreateStoreAsync(
                        new CreateStoreCommand("Trigger Rollback Store", "trigger-rollback-store", StoreType.OnlineOnly, "JOD", "UTC", true, false),
                        actor,
                        CancellationToken.None));
            }

            await using (var verifyDb = CreateDbContext(testDb.TargetConnectionString))
            {
                Assert.False(await verifyDb.Stores.AnyAsync(s => s.Slug == "trigger-rollback-store"));
                Assert.False(await verifyDb.PlatformAuditLogs.AnyAsync(a => a.TargetStoreSlug == "trigger-rollback-store"));
            }

            // 2. Real DB audit failure rolls back CreateMerchantOwner (AspNetUsers + AspNetUserRoles + Audit)
            await using (var triggerScope2 = factory.Services.CreateAsyncScope())
            {
                var scopedAuthService = triggerScope2.ServiceProvider.GetRequiredService<IAuthService>();
                await Assert.ThrowsAnyAsync<Exception>(() =>
                    TestIdentityProvisioner.CreateMerchantOwnerAsync(triggerScope2.ServiceProvider,
                        baseStore.Id,
                        new CreateMerchantUserCommand("rollback-owner@d04.test", "Rollback Owner", "ValidStrong!Password99"),
                        actor,
                        CancellationToken.None));
            }

            await using (var verifyDb = CreateDbContext(testDb.TargetConnectionString))
            {
                Assert.False(await verifyDb.Users.AnyAsync(u => u.NormalizedEmail == "ROLLBACK-OWNER@D04.TEST"));
                Assert.Equal(0, await verifyDb.UserRoles.CountAsync(ur => ur.UserId != adminId));
                Assert.False(await verifyDb.PlatformAuditLogs.AnyAsync(a => a.Action == "LegacyMerchantOwnerCreated" && a.TargetStoreId == baseStore.Id));
            }
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("DROP TRIGGER IF EXISTS dbo.TR_Test_FailPlatformAuditInsert;");
        }

        // 3. Success path: CreateMerchantOwner persists User + MerchantOwner role + exactly 1 audit row
        //    (also proves duplicate-slug rollback above left zero poisoned ChangeTracker entries!)
        var createdOwner = await TestIdentityProvisioner.CreateMerchantOwnerAsync(
            scope.ServiceProvider,
            baseStore.Id,
            new CreateMerchantUserCommand("success-owner@d04.test", "Success Owner", "ValidStrong!Password99"),
            actor,
            CancellationToken.None);

        await using (var verifyDb = CreateDbContext(testDb.TargetConnectionString))
        {
            var persistedUser = await verifyDb.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == createdOwner.UserId);
            Assert.NotNull(persistedUser);
            Assert.Equal(baseStore.Id, persistedUser!.StoreId);

            var hasMerchantRole = await (
                from ur in verifyDb.UserRoles.AsNoTracking()
                join r in verifyDb.Roles.AsNoTracking() on ur.RoleId equals r.Id
                where ur.UserId == createdOwner.UserId && r.Name == IdentityRoleNames.MerchantOwner
                select ur.UserId).AnyAsync();
            Assert.True(hasMerchantRole);

            var auditCount = await verifyDb.PlatformAuditLogs.AsNoTracking()
                .CountAsync(a => a.Action == "LegacyMerchantOwnerCreated" && a.TargetStoreId == baseStore.Id);
            Assert.Equal(1, auditCount);
        }
    }

    [Fact]
    public async Task EO03b_ResolveValidMerchantChallenge_RestoresOrClearsScopeAccessor()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                var values = new Dictionary<string, string?>
                {
                    ["AllowedHosts"] = "localhost",
                    ["RETAILFLOW_CONNECTION"] = testDb.TargetConnectionString,
                    ["ConnectionStrings:RetailFlow"] = testDb.TargetConnectionString,
                    ["Email:RequireConfiguredInProduction"] = "false",
                    ["BreachedPassword:Enabled"] = "false",
                    ["RateLimiting:UseRedis"] = "false"
                };
                config.AddInMemoryCollection(values);
            });
        });

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        await db.Database.MigrateAsync();

        var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
        var authService = (AuthService)scope.ServiceProvider.GetRequiredService<IAuthService>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();

        var now = DateTimeOffset.UtcNow;
        var storeA = Store.Create(Guid.NewGuid(), "Store A", "store-a-eo03b", StoreType.OnlineOnly, StoreStatus.Active, now);
        var storeB = Store.Create(Guid.NewGuid(), "Store B", "store-b-eo03b", StoreType.OnlineOnly, StoreStatus.Active, now);
        db.Stores.AddRange(storeA, storeB);
        await db.SaveChangesAsync();

        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();
        if (!await roleManager.RoleExistsAsync(IdentityRoleNames.MerchantOwner))
        {
            await roleManager.CreateAsync(new RetailFlowIdentityRole
            {
                Id = RetailFlowIdentityRole.MerchantOwnerRoleId,
                Name = IdentityRoleNames.MerchantOwner,
                NormalizedName = IdentityRoleNames.MerchantOwner.ToUpperInvariant()
            });
        }

        scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeA.Id));
        var ownerA = new RetailFlowIdentityUser
        {
            Id = Guid.NewGuid(),
            StoreId = storeA.Id,
            IdentityCategory = IdentityCategory.StoreManager,
            UserName = "eo03b-owner",
            Email = "owner@eo03b.test",
            DisplayName = "EO03b Owner",
            IsActive = true,
            EmailConfirmed = true,
            CreatedAtUtc = now
        };
        await userManager.CreateAsync(ownerA, "ValidStrong!Password99");
        await userManager.AddToRoleAsync(ownerA, IdentityRoleNames.MerchantOwner);
        await TestMembershipSeedHelper.EnsureOwnerMembershipAsync(db, storeA.Id, ownerA.Id);

        var rawToken = "eo03b-challenge-token";
        var tokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
        var challenge = new MfaChallenge
        {
            Id = Guid.NewGuid(),
            UserId = ownerA.Id,
            StoreId = storeA.Id,
            TokenHash = tokenHash,
            Purpose = MfaChallenge.PurposeVerification,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddMinutes(10)
        };
        db.MfaChallenges.Add(challenge);
        await db.SaveChangesAsync();

        // Case 1: previousScope is NULL -> must remain NULL after valid challenge resolution
        scopeAccessor.Clear();
        Assert.Null(scopeAccessor.Current);
        var status1 = await authService.ValidateMfaChallengeAsync(challenge.Id, tokenHash, storeA.Id, CancellationToken.None);
        Assert.True(status1.Active);
        Assert.Null(scopeAccessor.Current);

        // Case 2: previousScope is Store B -> must restore Store B after resolution
        scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeB.Id));
        var status2 = await authService.ValidateMfaChallengeAsync(challenge.Id, tokenHash, storeA.Id, CancellationToken.None);
        Assert.True(status2.Active);
        Assert.NotNull(scopeAccessor.Current);
        Assert.Equal(storeB.Id, scopeAccessor.Current!.StoreId);
    }

    private static RetailFlowDbContext CreateDbContext(string connectionString) =>
        new(new DbContextOptionsBuilder<RetailFlowDbContext>().UseSqlServer(connectionString).Options);

    private static WebApplicationFactory<Program> CreateAuthorizedPlatformFactory(string connectionString) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["AllowedHosts"] = "localhost",
                    ["RETAILFLOW_CONNECTION"] = connectionString,
                    ["ConnectionStrings:RetailFlow"] = connectionString,
                    ["Email:RequireConfiguredInProduction"] = "false",
                    ["PlatformSecurity:RequireAdminMfa"] = "false",
                    ["BreachedPassword:Enabled"] = "false",
                    ["RateLimiting:UseRedis"] = "false"
                });
            });
            builder.ConfigureTestServices(services =>
            {
                services.AddAuthentication("TestAuth")
                    .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, TestPlatformAdminAuthHandler>("TestAuth", _ => { });
                services.PostConfigure<Microsoft.AspNetCore.Authentication.AuthenticationOptions>(opts =>
                {
                    opts.DefaultAuthenticateScheme = "TestAuth";
                    opts.DefaultChallengeScheme = "TestAuth";
                });
            });
        });

    private sealed class ThrowingPlatformAuditLogService : IPlatformAuditLogService
    {
        public Task RecordAsync(RecordPlatformAuditLogCommand command, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Simulated audit log persistence failure.");

        public Task<PagedPlatformAuditLogsDto> ListAsync(PlatformAuditLogQuery query, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<byte[]> ExportCsvAsync(PlatformAuditLogQuery query, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class TestPlatformAdminAuthHandler(
        Microsoft.Extensions.Options.IOptionsMonitor<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions> options,
        Microsoft.Extensions.Logging.ILoggerFactory logger,
        System.Text.Encodings.Web.UrlEncoder encoder)
        : Microsoft.AspNetCore.Authentication.AuthenticationHandler<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<Microsoft.AspNetCore.Authentication.AuthenticateResult> HandleAuthenticateAsync()
        {
            var identity = new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                    new Claim(ClaimTypes.Email, "admin@test.local"),
                    new Claim(ClaimTypes.Role, IdentityRoleNames.PlatformAdmin),
                    new Claim("mfa_enrolled", "true"),
                    new Claim("amr", "mfa")
                ],
                "TestAuth");
            var ticket = new Microsoft.AspNetCore.Authentication.AuthenticationTicket(new ClaimsPrincipal(identity), "TestAuth");
            return Task.FromResult(Microsoft.AspNetCore.Authentication.AuthenticateResult.Success(ticket));
        }
    }
}
