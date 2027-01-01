using RetailFlow.Api.IntegrationTests.Helpers;
using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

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

using Xunit;

namespace RetailFlow.Api.IntegrationTests;

public sealed class MerchantOwnershipLifecycleTests
{
    private static RetailFlow.Infrastructure.Stores.PlatformStoreService CreateAuthenticatedPlatformStoreService(
        IServiceProvider services,
        Guid adminId) =>
        new(
            services.GetRequiredService<RetailFlowDbContext>(),
            services.GetRequiredService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(),
            services.GetRequiredService<IPlatformAuditLogService>(),
            F01bTestActorHelper.ForPlatformAdmin(adminId),
            services.GetRequiredService<TimeProvider>());

    [Fact]
    public async Task D02_LastActiveOwnerProtection_SerializesConcurrentDeactivationsViaAppLock()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = CreateDevelopmentFactory(testDb.TargetConnectionString);

        Guid storeId;
        Guid owner1Id;
        Guid owner2Id;
        Guid adminId;

        await using (var setup = factory.Services.CreateAsyncScope())
        {
            var db = setup.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            await db.Database.MigrateAsync();
            adminId = await F01bTestActorHelper.EnsureActivePlatformAdminAsync(db, email: "admin@rf11.test");

            var storeService = CreateAuthenticatedPlatformStoreService(setup.ServiceProvider, adminId);
            var authService = setup.ServiceProvider.GetRequiredService<IAuthService>();
            var actor = new PlatformAuditActor(adminId, "admin@rf11.test", "corr-setup", "127.0.0.1");

            var store = await storeService.CreateStoreAsync(
                new CreateStoreCommand("RF11 Concurrency", "rf11-concurrency", StoreType.OnlineOnly, "JOD", "UTC", true, false),
                actor, CancellationToken.None);
            storeId = store.Id;
            await storeService.ApproveStoreAsync(storeId, actor, CancellationToken.None);

            owner1Id = (await TestIdentityProvisioner.CreateMerchantOwnerAsync(setup.ServiceProvider,
                storeId, new CreateMerchantUserCommand("owner1@rf11.test", "Owner 1", "ValidStrong!Password99"), actor, CancellationToken.None)).UserId;
            owner2Id = (await TestIdentityProvisioner.CreateMerchantOwnerAsync(setup.ServiceProvider,
                storeId, new CreateMerchantUserCommand("owner2@rf11.test", "Owner 2", "ValidStrong!Password99"), actor, CancellationToken.None)).UserId;
        }

        // Simultaneous deactivation as authenticated PlatformAdmin: verifies L2/L4/L6 last-active-owner serialization.
        var platformAdminId = adminId;

        var t1 = Task.Run(async () =>
        {
            await using var s = factory.Services.CreateAsyncScope();
            var auth = ActivatorUtilities.CreateInstance<AuthService>(
                s.ServiceProvider,
                TestCurrentActorAccessor.ForPlatformAdmin(platformAdminId));
            return await auth.DeactivateMerchantOwnerAsync(storeId, owner2Id, platformAdminId, "pa@rf11.test", CancellationToken.None, "remove peer");
        });

        var t2 = Task.Run(async () =>
        {
            await using var s = factory.Services.CreateAsyncScope();
            var auth = ActivatorUtilities.CreateInstance<AuthService>(
                s.ServiceProvider,
                TestCurrentActorAccessor.ForPlatformAdmin(platformAdminId));
            return await auth.DeactivateMerchantOwnerAsync(storeId, owner1Id, platformAdminId, "pa@rf11.test", CancellationToken.None, "remove peer");
        });

        var results = await Task.WhenAll(t1, t2);
        Assert.Single(results, r => r == AccountGovernanceStatus.Succeeded);
        Assert.Single(results, r => r == AccountGovernanceStatus.LastActiveOwnerBlocked);

        // Fresh DbContext confirms exactly 1 active MerchantOwner remains.
        await using var verifyDb = CreateDbContext(testDb.TargetConnectionString);
        var activeCount = await verifyDb.Users.AsNoTracking()
            .CountAsync(u => u.StoreId == storeId && u.IsActive);
        Assert.Equal(1, activeCount);
    }

    [Fact]
    public async Task D03_TemporaryVsSecuritySuspension_PreservesOrRevokesInvitationsAndCustomerTickets()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = CreateDevelopmentFactory(testDb.TargetConnectionString);

        var adminId = Guid.NewGuid();
        Guid tempStoreId;
        Guid secStoreId;
        Guid tempInvId;
        Guid secInvId;
        var platformTicketId = "platform-ticket-rf11";

        await using (var setup = factory.Services.CreateAsyncScope())
        {
            var db = setup.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            await db.Database.MigrateAsync();
            await F01bTestActorHelper.EnsureActivePlatformAdminAsync(db, adminId, "admin@rf11.test");

            var storeService = CreateAuthenticatedPlatformStoreService(setup.ServiceProvider, adminId);
            var actor = new PlatformAuditActor(adminId, "admin@rf11.test", "corr-susp", "127.0.0.1");

            var tempStore = await storeService.CreateStoreAsync(
                new CreateStoreCommand("Temp Store", "rf11-temp", StoreType.OnlineOnly, "JOD", "UTC", true, false),
                actor, CancellationToken.None);
            tempStoreId = tempStore.Id;
            await storeService.ApproveStoreAsync(tempStoreId, actor, CancellationToken.None);
            var tempAcctId = await db.Stores.AsNoTracking().Where(s => s.Id == tempStoreId).Select(s => s.MerchantAccountId).SingleAsync();
            var tempInv = MerchantInvitation.CreateStoreScoped(
                Guid.NewGuid(), tempAcctId, tempStoreId, MerchantAccountMembershipRole.Member, StoreMembershipRole.StoreManager,
                "temp-inv@rf11.test", adminId, SHA256.HashData(RandomNumberGenerator.GetBytes(32)), null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(2));
            db.MerchantInvitations.Add(tempInv);
            await db.SaveChangesAsync();
            tempInvId = tempInv.Id;

            var secStore = await storeService.CreateStoreAsync(
                new CreateStoreCommand("Sec Store", "rf11-sec", StoreType.OnlineOnly, "JOD", "UTC", true, false),
                actor, CancellationToken.None);
            secStoreId = secStore.Id;
            await storeService.ApproveStoreAsync(secStoreId, actor, CancellationToken.None);
            var secAcctId = await db.Stores.AsNoTracking().Where(s => s.Id == secStoreId).Select(s => s.MerchantAccountId).SingleAsync();
            var secInv = MerchantInvitation.CreateStoreScoped(
                Guid.NewGuid(), secAcctId, secStoreId, MerchantAccountMembershipRole.Member, StoreMembershipRole.StoreManager,
                "sec-inv@rf11.test", adminId, SHA256.HashData(RandomNumberGenerator.GetBytes(32)), null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(2));
            db.MerchantInvitations.Add(secInv);
            await db.SaveChangesAsync();
            secInvId = secInv.Id;

            var now = DateTimeOffset.UtcNow;
            var tempCustId = Guid.NewGuid();
            var secCustId = Guid.NewGuid();
            db.Users.AddRange(
                new RetailFlowIdentityUser { Id = tempCustId, UserName = tempCustId.ToString("N"), Email = "tc@rf11.test", NormalizedEmail = "TC@RF11.TEST", NormalizedUserName = tempCustId.ToString("N").ToUpperInvariant(), DisplayName = "TC", StoreId = tempStoreId, IsActive = true, CreatedAtUtc = now, SecurityStamp = "s1", ConcurrencyStamp = "c1" },
                new RetailFlowIdentityUser { Id = secCustId, UserName = secCustId.ToString("N"), Email = "sc@rf11.test", NormalizedEmail = "SC@RF11.TEST", NormalizedUserName = secCustId.ToString("N").ToUpperInvariant(), DisplayName = "SC", StoreId = secStoreId, IsActive = true, CreatedAtUtc = now, SecurityStamp = "s2", ConcurrencyStamp = "c2" });
            await db.SaveChangesAsync();

            db.SessionTickets.AddRange(
                SessionTicket.Create(platformTicketId, adminId, null, [1], now.AddHours(1), now, now, now.AddHours(4)),
                SessionTicket.Create("temp-cust-ticket", tempCustId, tempStoreId, [2], now.AddHours(1), now, now, now.AddHours(4)),
                SessionTicket.Create("sec-cust-ticket", secCustId, secStoreId, [3], now.AddHours(1), now, now, now.AddHours(4)));
            await db.SaveChangesAsync();
        }

        var suspActor = new PlatformAuditActor(adminId, "admin@rf11.test", "corr-susp", "127.0.0.1");

        // 1. Temporary suspension (fresh scope, matching HTTP request lifetime so background outbox writes never leave stale tracked invitations).
        await using (var tempScope = factory.Services.CreateAsyncScope())
        {
            var svc = CreateAuthenticatedPlatformStoreService(tempScope.ServiceProvider, adminId);
            Assert.True(await svc.SuspendStoreAsync(tempStoreId, suspActor, "Temporary maintenance window", StoreSuspensionKind.Temporary, CancellationToken.None));
        }

        // 2. Security suspension (fresh scope) revokes pending invitation + deletes customer ticket (preserves platform ticket).
        await using (var secScope = factory.Services.CreateAsyncScope())
        {
            var svc = CreateAuthenticatedPlatformStoreService(secScope.ServiceProvider, adminId);
            Assert.True(await svc.SuspendStoreAsync(secStoreId, suspActor, "Suspected account compromise", StoreSuspensionKind.Security, CancellationToken.None));
        }

        await using var verifyDb = CreateDbContext(testDb.TargetConnectionString);
        Assert.Equal(StoreSuspensionKind.Temporary, (await verifyDb.Stores.AsNoTracking().SingleAsync(s => s.Id == tempStoreId)).SuspensionKind);
        Assert.Equal(MerchantInvitationStatus.Pending, (await verifyDb.MerchantInvitations.AsNoTracking().SingleAsync(i => i.Id == tempInvId)).Status);
        Assert.True(await verifyDb.SessionTickets.AsNoTracking().AnyAsync(t => t.Key == "temp-cust-ticket"));

        Assert.Equal(StoreSuspensionKind.Security, (await verifyDb.Stores.AsNoTracking().SingleAsync(s => s.Id == secStoreId)).SuspensionKind);
        Assert.Equal(MerchantInvitationStatus.Revoked, (await verifyDb.MerchantInvitations.AsNoTracking().SingleAsync(i => i.Id == secInvId)).Status);
        Assert.False(await verifyDb.SessionTickets.AsNoTracking().AnyAsync(t => t.Key == "sec-cust-ticket"));
        Assert.True(await verifyDb.SessionTickets.AsNoTracking().AnyAsync(t => t.Key == platformTicketId));

        Assert.True(await verifyDb.PlatformAuditLogs.AsNoTracking().AnyAsync(a => a.Action == "StoreTemporarilySuspended" && a.TargetStoreId == tempStoreId));
        Assert.True(await verifyDb.PlatformAuditLogs.AsNoTracking().AnyAsync(a => a.Action == "StoreSecuritySuspended" && a.TargetStoreId == secStoreId));
    }

    [Fact]
    public async Task D04_FreshTotpVerification_EnforcesEnrollmentReplayAndCrossStoreIsolation()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = CreateDevelopmentFactory(testDb.TargetConnectionString);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        await db.Database.MigrateAsync();
        var adminId = await F01bTestActorHelper.EnsureActivePlatformAdminAsync(db, email: "admin@rf11.test");

        var storeService = CreateAuthenticatedPlatformStoreService(scope.ServiceProvider, adminId);
        var authService = scope.ServiceProvider.GetRequiredService<IAuthService>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
        var actor = new PlatformAuditActor(adminId, "admin@rf11.test", "corr-totp", "127.0.0.1");

        var storeA = await storeService.CreateStoreAsync(
            new CreateStoreCommand("TOTP A", "rf11-totp-a", StoreType.OnlineOnly, "JOD", "UTC", true, false), actor, CancellationToken.None);
        var storeB = await storeService.CreateStoreAsync(
            new CreateStoreCommand("TOTP B", "rf11-totp-b", StoreType.OnlineOnly, "JOD", "UTC", true, false), actor, CancellationToken.None);

        var owner = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider,
            storeA.Id, new CreateMerchantUserCommand("totp-owner@rf11.test", "TOTP Owner", "ValidStrong!Password99"), actor, CancellationToken.None);

        // 1. Not enrolled -> MfaNotEnrolled
        Assert.Equal(FreshTotpVerificationStatus.MfaNotEnrolled,
            await authService.VerifyFreshTotpForMerchantOperationAsync(storeA.Id, owner.UserId, "123456", CancellationToken.None));

        // Enroll TOTP
        scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeA.Id));
        var userEntity = (await userManager.FindByIdAsync(owner.UserId.ToString()))!;
        await userManager.ResetAuthenticatorKeyAsync(userEntity);
        var secret = (await userManager.GetAuthenticatorKeyAsync(userEntity))!;
        await userManager.SetTwoFactorEnabledAsync(userEntity, true);
        scopeAccessor.Clear();

        // 2. Wrong store -> Forbidden
        Assert.Equal(FreshTotpVerificationStatus.Forbidden,
            await authService.VerifyFreshTotpForMerchantOperationAsync(storeB.Id, owner.UserId, "123456", CancellationToken.None));

        // 3. Wrong code -> InvalidCode and increments MfaFailedAttempts
        Assert.Equal(FreshTotpVerificationStatus.InvalidCode,
            await authService.VerifyFreshTotpForMerchantOperationAsync(storeA.Id, owner.UserId, "000000", CancellationToken.None));
        await using (var verifyDb = CreateDbContext(testDb.TargetConnectionString))
        {
            Assert.True((await verifyDb.Users.AsNoTracking().SingleAsync(u => u.Id == owner.UserId)).MfaFailedAttempts >= 1);
        }

        // 4. Valid fresh code -> Succeeded, immediate reuse -> Replayed
        var validCode = ComputeCurrentTotp(secret, DateTimeOffset.UtcNow);
        Assert.Equal(FreshTotpVerificationStatus.Succeeded,
            await authService.VerifyFreshTotpForMerchantOperationAsync(storeA.Id, owner.UserId, validCode, CancellationToken.None));
        Assert.Equal(FreshTotpVerificationStatus.Replayed,
            await authService.VerifyFreshTotpForMerchantOperationAsync(storeA.Id, owner.UserId, validCode, CancellationToken.None));
    }

    [Fact]
    public async Task D05_LegacyDirectMerchantOwnerEndpoint_Returns410NoStore_EvenWhenLegacyFlagEnabled()
    {
        var environment = "Development";
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            TestPlatformAuditLogPermissionHelper.UseAuthorizedGateForTestOnly(builder);
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["AllowedHosts"] = "localhost",
                    ["RETAILFLOW_CONNECTION"] = testDb.TargetConnectionString,
                    ["ConnectionStrings:RetailFlow"] = testDb.TargetConnectionString,
                    ["Email:RequireConfiguredInProduction"] = "false",
                    ["EmailCooldown:FingerprintKeyBase64"] = Convert.ToBase64String(Enumerable.Range(1, 64).Select(i => (byte)i).ToArray()),
                    ["PlatformSecurity:RequireAdminMfa"] = environment == "Development" ? "false" : "true",
                    ["PlatformSecurity:RequireMerchantMfa"] = environment == "Development" ? "false" : "true",
                    ["PlatformSecurity:AllowLegacyDirectMerchantCreation"] = "true",
                    ["BreachedPassword:Enabled"] = "false",
                    ["RateLimiting:UseRedis"] = environment == "Development" ? "false" : "true",
                    ["RateLimiting:RedisConnectionString"] = "localhost:6379,ssl=true,user=rf_test,password=dummy-test-pass,abortConnect=false",
                    ["RateLimiting:HmacKeyBase64"] = Convert.ToBase64String(Enumerable.Range(10, 64).Select(i => (byte)i).ToArray())
                });
            });
            builder.ConfigureTestServices(services =>
            {
                services.AddAuthentication("TestAuth")
                    .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, TestAdminAuthHandler>("TestAuth", _ => { });
                services.PostConfigure<Microsoft.AspNetCore.Authentication.AuthenticationOptions>(opts =>
                {
                    opts.DefaultAuthenticateScheme = "TestAuth";
                    opts.DefaultChallengeScheme = "TestAuth";
                });
            });
        });

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });
        client.DefaultRequestHeaders.Add("X-CSRF", "1");

        using var response = await client.PostAsync(
            $"/api/platform/stores/{Guid.NewGuid()}/merchant-owner",
            new StringContent("{malformed", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.Gone, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("LEGACY_DIRECT_OWNER_CREATION_DISABLED", doc.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task RF14_StoreLifecycleLock_SerializesSuspendReactivateAndResend_PreservingValidOrdering()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = CreateDevelopmentFactory(testDb.TargetConnectionString);

        var adminId = Guid.NewGuid();
        Guid storeId;
        Guid invId;

        await using (var setup = factory.Services.CreateAsyncScope())
        {
            var db = setup.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            await db.Database.MigrateAsync();
            await F01bTestActorHelper.EnsureActivePlatformAdminAsync(db, adminId, "admin@rf14.test");

            var storeService = CreateAuthenticatedPlatformStoreService(setup.ServiceProvider, adminId);
            var actor = new PlatformAuditActor(adminId, "admin@rf14.test", "corr-rf14-setup", "127.0.0.1");

            var store = await storeService.CreateStoreAsync(
                new CreateStoreCommand("RF14 Store", "rf14-store", StoreType.OnlineOnly, "JOD", "UTC", true, false),
                actor, CancellationToken.None);
            storeId = store.Id;
            await storeService.ApproveStoreAsync(storeId, actor, CancellationToken.None);
            var rf14AcctId = await db.Stores.AsNoTracking().Where(s => s.Id == storeId).Select(s => s.MerchantAccountId).SingleAsync();
            var rf14Hash = SHA256.HashData(RandomNumberGenerator.GetBytes(32));
            var rf14Inv = MerchantInvitation.CreateStoreScoped(
                Guid.NewGuid(), rf14AcctId, storeId, MerchantAccountMembershipRole.Member, StoreMembershipRole.StoreManager,
                "rf14-inv@rf14.test", adminId, rf14Hash, null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(2));
            db.MerchantInvitations.Add(rf14Inv);
            db.EmailOutboxMessages.Add(EmailOutboxMessage.CreatePending(
                Guid.NewGuid(), rf14Inv.Id, storeId, EmailCooldownPurpose.MerchantInvitation, SHA256.HashData(rf14Hash), DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
            invId = rf14Inv.Id;

            var now = DateTimeOffset.UtcNow;
            var custId = Guid.NewGuid();
            db.Users.Add(new RetailFlowIdentityUser
            {
                Id = custId,
                UserName = custId.ToString("N"),
                Email = "cust@rf14.test",
                NormalizedEmail = "CUST@RF14.TEST",
                NormalizedUserName = custId.ToString("N").ToUpperInvariant(),
                DisplayName = "RF14 Cust",
                StoreId = storeId,
                IsActive = true,
                CreatedAtUtc = now,
                SecurityStamp = "s1",
                ConcurrencyStamp = "c1"
            });
            await db.SaveChangesAsync();

            db.SessionTickets.Add(SessionTicket.Create("rf14-cust-ticket", custId, storeId, [1], now.AddHours(1), now, now, now.AddHours(4)));
            await db.SaveChangesAsync();
        }

        var actorRef = new PlatformAuditActor(adminId, "admin@rf14.test", "corr-rf14-race", "127.0.0.1");

        // 1. Hold barrier lock, queue Temporary suspension until SQL confirms WAIT on sys.dm_tran_locks, release.
        await using (var barrier = await AcquireExternalStoreLifecycleLockAsync(testDb.TargetConnectionString, storeId))
        {
            var suspendTask = Task.Run(async () =>
            {
                await using var s = factory.Services.CreateAsyncScope();
                var svc = CreateAuthenticatedPlatformStoreService(s.ServiceProvider, adminId);
                return await svc.SuspendStoreAsync(storeId, actorRef, "Temporary hold", StoreSuspensionKind.Temporary, CancellationToken.None);
            });

            await WaitForAppLockWaiterAsync(testDb.TargetConnectionString, storeId);
            Assert.False(suspendTask.IsCompleted);
            await barrier.CommitAndCloseAsync();
            Assert.True(await suspendTask);
        }

        // Verify Temporary suspension preserved pending invitation + customer ticket.
        await using (var verifyDb = CreateDbContext(testDb.TargetConnectionString))
        {
            var s = await verifyDb.Stores.AsNoTracking().SingleAsync(x => x.Id == storeId);
            Assert.Equal(StoreStatus.Suspended, s.Status);
            Assert.Equal(StoreSuspensionKind.Temporary, s.SuspensionKind);
            Assert.Equal(MerchantInvitationStatus.Pending, (await verifyDb.MerchantInvitations.AsNoTracking().SingleAsync(i => i.Id == invId)).Status);
            Assert.True(await verifyDb.SessionTickets.AsNoTracking().AnyAsync(t => t.Key == "rf14-cust-ticket"));
        }

        // 2. Resend on temporarily suspended store must fail with conflict (no stale status bypass, no extra outbox row).
        await using (var resendScope = factory.Services.CreateAsyncScope())
        {
            var svc = CreateAuthenticatedPlatformStoreService(resendScope.ServiceProvider, adminId);
            var ex = await Assert.ThrowsAsync<StoreOperationException>(() =>
                svc.ResendMerchantInvitationAsync(storeId, invId, actorRef, CancellationToken.None));
            Assert.True(ex.IsConflict);
        }

        await using (var verifyDb = CreateDbContext(testDb.TargetConnectionString))
        {
            Assert.Equal(1, await verifyDb.EmailOutboxMessages.AsNoTracking().CountAsync(o => o.StoreId == storeId));
        }

        // 3. Concurrent reactivation requests: exactly 1 succeeds, 1 fails with invalid state transition.
        var reactivateTasks = Enumerable.Range(0, 2).Select(_ => Task.Run(async () =>
        {
            await using var s = factory.Services.CreateAsyncScope();
            var svc = CreateAuthenticatedPlatformStoreService(s.ServiceProvider, adminId);
            try
            {
                return await svc.ReactivateStoreAsync(storeId, actorRef, "Back online", CancellationToken.None);
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        })).ToArray();

        var reactivateResults = await Task.WhenAll(reactivateTasks);
        Assert.Equal(1, reactivateResults.Count(r => r));
        Assert.Equal(1, reactivateResults.Count(r => !r));

        // 4. Security suspension followed by reactivation must NOT restore revoked invitation or deleted customer ticket.
        await using (var secScope = factory.Services.CreateAsyncScope())
        {
            var svc = CreateAuthenticatedPlatformStoreService(secScope.ServiceProvider, adminId);
            Assert.True(await svc.SuspendStoreAsync(storeId, actorRef, "Security incident", StoreSuspensionKind.Security, CancellationToken.None));
            Assert.True(await svc.ReactivateStoreAsync(storeId, actorRef, "Incident remediated", CancellationToken.None));
        }

        await using (var verifyDb = CreateDbContext(testDb.TargetConnectionString))
        {
            var store = await verifyDb.Stores.AsNoTracking().SingleAsync(x => x.Id == storeId);
            Assert.Equal(StoreStatus.Active, store.Status);
            Assert.Equal(StoreSuspensionKind.None, store.SuspensionKind);
            Assert.Equal(MerchantInvitationStatus.Revoked, (await verifyDb.MerchantInvitations.AsNoTracking().SingleAsync(i => i.Id == invId)).Status);
            Assert.False(await verifyDb.SessionTickets.AsNoTracking().AnyAsync(t => t.Key == "rf14-cust-ticket"));

            var auditActions = await verifyDb.PlatformAuditLogs.AsNoTracking()
                .Where(a => a.TargetStoreId == storeId)
                .Select(a => a.Action)
                .ToListAsync();
            Assert.Equal(1, auditActions.Count(a => a == "StoreTemporarilySuspended"));
            Assert.Equal(1, auditActions.Count(a => a == "StoreSecuritySuspended"));
            Assert.Equal(2, auditActions.Count(a => a == "StoreReactivated"));
        }
    }

    [Fact]
    public async Task RF14_LockTimeout_FailsClosed_WithoutPartialStoreOrAuditState()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = CreateDevelopmentFactory(testDb.TargetConnectionString);

        var adminId = Guid.NewGuid();
        Guid storeId;
        var actor = new PlatformAuditActor(adminId, "admin@rf14-timeout.test", "corr-rf14-timeout", "127.0.0.1");

        await using (var setup = factory.Services.CreateAsyncScope())
        {
            var db = setup.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            await db.Database.MigrateAsync();
            await F01bTestActorHelper.EnsureActivePlatformAdminAsync(db, adminId, "admin@rf14-timeout.test");

            var svc = CreateAuthenticatedPlatformStoreService(setup.ServiceProvider, adminId);
            var store = await svc.CreateStoreAsync(
                new CreateStoreCommand("RF14 Timeout", "rf14-timeout", StoreType.OnlineOnly, "JOD", "UTC", true, false),
                actor, CancellationToken.None);
            storeId = store.Id;
            await svc.ApproveStoreAsync(storeId, actor, CancellationToken.None);
            await svc.SuspendStoreAsync(storeId, actor, "Temporary hold", StoreSuspensionKind.Temporary, CancellationToken.None);
        }

        int auditCountBefore;
        await using (var countDb = CreateDbContext(testDb.TargetConnectionString))
        {
            auditCountBefore = await countDb.PlatformAuditLogs.AsNoTracking().CountAsync(a => a.TargetStoreId == storeId);
        }

        // Hold exclusive application lock beyond StoreLifecycleLockHelper's 5000 ms timeout.
        await using (var barrier = await AcquireExternalStoreLifecycleLockAsync(testDb.TargetConnectionString, storeId))
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var svc = CreateAuthenticatedPlatformStoreService(scope.ServiceProvider, adminId);
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.ReactivateStoreAsync(storeId, actor, "Should fail closed", CancellationToken.None));
            Assert.Contains("Failed to acquire store lifecycle transaction lock", ex.Message, StringComparison.Ordinal);
            await barrier.CommitAndCloseAsync();
        }

        await using var verifyDb = CreateDbContext(testDb.TargetConnectionString);
        var storeAfter = await verifyDb.Stores.AsNoTracking().SingleAsync(x => x.Id == storeId);
        Assert.Equal(StoreStatus.Suspended, storeAfter.Status);
        Assert.Equal(StoreSuspensionKind.Temporary, storeAfter.SuspensionKind);
        Assert.Equal(auditCountBefore, await verifyDb.PlatformAuditLogs.AsNoTracking().CountAsync(a => a.TargetStoreId == storeId));
    }

    [Fact]
    public async Task RF15_SecuritySuspension_Vs_AcceptMerchantInvitation_PreventsStaleAcceptance()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = CreateDevelopmentFactory(testDb.TargetConnectionString);

        var adminId = Guid.NewGuid();
        Guid storeId;
        Guid invId;
        string rawToken;
        var inviteEmail = "rf15-invitee@rf15.test";

        await using (var setup = factory.Services.CreateAsyncScope())
        {
            var db = setup.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            await db.Database.MigrateAsync();
            await F01bTestActorHelper.EnsureActivePlatformAdminAsync(db, adminId, "admin@rf15.test");

            var storeService = CreateAuthenticatedPlatformStoreService(setup.ServiceProvider, adminId);
            var actor = new PlatformAuditActor(adminId, "admin@rf15.test", "corr-rf15-setup", "127.0.0.1");

            var store = await storeService.CreateStoreAsync(
                new CreateStoreCommand("RF15 Accept Race", "rf15-accept-race", StoreType.OnlineOnly, "JOD", "UTC", true, false),
                actor, CancellationToken.None);
            storeId = store.Id;
            await storeService.ApproveStoreAsync(storeId, actor, CancellationToken.None);

            // IA-09: Legacy CreateMerchantInvitationAsync is retired (IA-01). Seed a StoreScoped invitation directly.
            var storeAccountId = await db.Stores.AsNoTracking().Where(s => s.Id == storeId).Select(s => s.MerchantAccountId).SingleAsync();
            rawToken = Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
            var rawHash = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
            var dpProvider = setup.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>();
            var protector = Microsoft.AspNetCore.DataProtection.DataProtectionCommonExtensions.CreateProtector(
                dpProvider, "RetailFlow.MerchantInvitation.Outbox.v1");
            var protectedToken = Microsoft.AspNetCore.DataProtection.DataProtectionCommonExtensions.Protect(protector, rawToken);
            var seededInv = MerchantInvitation.CreateStoreScoped(
                Guid.NewGuid(),
                storeAccountId,
                storeId,
                MerchantAccountMembershipRole.Member,
                StoreMembershipRole.StoreManager,
                inviteEmail,
                adminId,
                rawHash,
                protectedToken,
                DateTimeOffset.UtcNow,
                DateTimeOffset.UtcNow.AddDays(2));
            db.MerchantInvitations.Add(seededInv);
            await db.SaveChangesAsync();
            invId = seededInv.Id;
        }

        // 1. Hold exclusive StoreLifecycle barrier lock.
        await using (var barrier = await AcquireExternalStoreLifecycleLockAsync(testDb.TargetConnectionString, storeId))
        {
            // 2. Start AcceptMerchantInvitationAsync: it reads Active/Pending BEFORE acquiring the lock, then blocks on sp_getapplock.
            var acceptTask = Task.Run(async () =>
            {
                await using var s = factory.Services.CreateAsyncScope();
                var auth = s.ServiceProvider.GetRequiredService<IAuthService>();
                return await auth.AcceptMerchantInvitationAsync(
                    storeId,
                    new AcceptMerchantInvitationCommand(rawToken, "Stale Invitee", "ValidStrong!Password99"),
                    CancellationToken.None);
            });

            // 3. Confirm AcceptMerchantInvitationAsync is observably waiting in sys.dm_tran_locks (no arbitrary sleep).
            await WaitForAppLockWaiterAsync(testDb.TargetConnectionString, storeId);
            Assert.False(acceptTask.IsCompleted);

            // 4. Inside the barrier transaction holding the StoreLifecycle lock, apply Security Suspension + Revoke Invitation.
            await barrier.ExecuteSqlAsync(
                "UPDATE [dbo].[Stores] SET [Status] = 3, [SuspensionKind] = 2, [StatusReason] = N'Security suspension race' WHERE [Id] = @storeId;",
                ("@storeId", storeId));
            await barrier.ExecuteSqlAsync(
                "UPDATE [dbo].[MerchantInvitations] SET [Status] = 4, [ProtectedDeliveryToken] = NULL WHERE [Id] = @invId;",
                ("@invId", invId));

            // 5. Commit barrier so AcceptMerchantInvitationAsync acquires the lock and must re-validate Store/Invitation.
            await barrier.CommitAndCloseAsync();

            var ex = await Assert.ThrowsAsync<IdentityOperationException>(() => acceptTask);
            Assert.True(ex.IsConflict);
        }

        // 6. Fresh DbContext confirms NO user was created, Store is Security-suspended, and Invitation remains Revoked.
        await using var verifyDb = CreateDbContext(testDb.TargetConnectionString);
        var finalStore = await verifyDb.Stores.AsNoTracking().SingleAsync(s => s.Id == storeId);
        Assert.Equal(StoreStatus.Suspended, finalStore.Status);
        Assert.Equal(StoreSuspensionKind.Security, finalStore.SuspensionKind);
        var finalInv = await verifyDb.MerchantInvitations.AsNoTracking().SingleAsync(i => i.Id == invId);
        Assert.Equal(MerchantInvitationStatus.Revoked, finalInv.Status);
        Assert.False(await verifyDb.Users.AsNoTracking().AnyAsync(u => u.StoreId == storeId && u.Email == inviteEmail));
    }

    [Fact]
    public async Task RFPostMerge02_AcceptVsResend_RejectsStaleTokenAndPreservesNewToken()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = CreateDevelopmentFactory(testDb.TargetConnectionString);

        Guid adminId;
        Guid storeId;
        Guid invId;
        string tokenA;
        string tokenB;
        byte[] hashB;
        const string inviteEmail = "rfpm02-resend-race@rf15.test";

        await using (var setup = factory.Services.CreateAsyncScope())
        {
            var db = setup.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            await db.Database.MigrateAsync();

            var authService = setup.ServiceProvider.GetRequiredService<IAuthService>();
            adminId = (await authService.EnsurePlatformAdminAsync(
                "admin@rf15.test",
                "RFPM02 Admin",
                "ValidStrong!Password99",
                CancellationToken.None))!.Value;

            var storeService = CreateAuthenticatedPlatformStoreService(setup.ServiceProvider, adminId);
            var actor = new PlatformAuditActor(adminId, "admin@rf15.test", "corr-rfpm02-setup", "127.0.0.1");

            var store = await storeService.CreateStoreAsync(
                new CreateStoreCommand("RFPM02 Resend Race", "rfpm02-resend-race", StoreType.OnlineOnly, "JOD", "UTC", true, false),
                actor, CancellationToken.None);
            storeId = store.Id;
            await storeService.ApproveStoreAsync(storeId, actor, CancellationToken.None);

            // IA-09 / F01B-09: Legacy CreateMerchantInvitationAsync is retired (IA-01).
            // Seed a designated Founding Owner and a StoreScoped (Member, StoreManager) invitation issued by that Founding Owner.
            var storeAccountId = await db.Stores.AsNoTracking().Where(s => s.Id == storeId).Select(s => s.MerchantAccountId).SingleAsync();
            var foUserId = Guid.NewGuid();
            var foEmail = $"rfpm02-fo-{Guid.NewGuid():N}@rf15.test";
            var nowFo = DateTimeOffset.UtcNow;
            db.Users.Add(new RetailFlowIdentityUser
            {
                Id = foUserId,
                UserName = foUserId.ToString("N"),
                NormalizedUserName = foUserId.ToString("N").ToUpperInvariant(),
                Email = foEmail,
                NormalizedEmail = foEmail.ToUpperInvariant(),
                DisplayName = "RFPM02 Founding Owner",
                StoreId = storeId,
                IsActive = true,
                EmailConfirmed = true,
                CreatedAtUtc = nowFo,
                SecurityStamp = Guid.NewGuid().ToString("N"),
                ConcurrencyStamp = Guid.NewGuid().ToString("N")
            });
            var foMam = MerchantAccountMembership.CreateInitialFoundingOwner(Guid.NewGuid(), storeAccountId, foUserId, nowFo);
            db.MerchantAccountMemberships.Add(foMam);
            await db.SaveChangesAsync();
            var trackedAccount = await db.MerchantAccounts.SingleAsync(a => a.Id == storeAccountId);
            trackedAccount.DesignateInitialFoundingOwner(foMam);
            await db.SaveChangesAsync();

            tokenA = Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
            var hashA = SHA256.HashData(Encoding.UTF8.GetBytes(tokenA));
            var dpProvider = setup.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>();
            var protector = Microsoft.AspNetCore.DataProtection.DataProtectionCommonExtensions.CreateProtector(
                dpProvider, "RetailFlow.MerchantInvitation.Outbox.v1");
            var protectedTokenA = Microsoft.AspNetCore.DataProtection.DataProtectionCommonExtensions.Protect(protector, tokenA);
            var seededInv = MerchantInvitation.CreateStoreScoped(
                Guid.NewGuid(),
                storeAccountId,
                storeId,
                MerchantAccountMembershipRole.Member,
                StoreMembershipRole.StoreManager,
                inviteEmail,
                foUserId,
                hashA,
                protectedTokenA,
                nowFo,
                nowFo.AddDays(2));
            db.MerchantInvitations.Add(seededInv);
            await db.SaveChangesAsync();
            invId = seededInv.Id;
        }

        // 1. Hold exclusive StoreLifecycle barrier lock.
        await using (var barrier = await AcquireExternalStoreLifecycleLockAsync(testDb.TargetConnectionString, storeId))
        {
            // 2. Start AcceptMerchantInvitationAsync(tokenA): reads Pending/tokenA pre-lock, then waits on sp_getapplock.
            var acceptTask = Task.Run(async () =>
            {
                await using var s = factory.Services.CreateAsyncScope();
                var auth = s.ServiceProvider.GetRequiredService<IAuthService>();
                return await auth.AcceptMerchantInvitationAsync(
                    storeId,
                    new AcceptMerchantInvitationCommand(tokenA, "Stale Token A User", "ValidStrong!Password99"),
                    CancellationToken.None);
            });

            // 3. Deterministically observe waiter in sys.dm_tran_locks (zero Task.Delay).
            await WaitForAppLockWaiterAsync(testDb.TargetConnectionString, storeId);
            Assert.False(acceptTask.IsCompleted);

            // 4. Inside the barrier transaction holding StoreLifecycle lock, rotate TokenHash A -> B while keeping Status = Pending.
            tokenB = Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
            hashB = SHA256.HashData(Encoding.UTF8.GetBytes(tokenB));
            await barrier.ExecuteSqlAsync(
                "UPDATE [dbo].[MerchantInvitations] SET [TokenHash] = @hashB WHERE [Id] = @invId AND [Status] = 1;",
                ("@hashB", hashB),
                ("@invId", invId));

            // 5. Commit barrier so AcceptMerchantInvitationAsync acquires the lock, reloads invitation, and MUST re-verify TokenHash.
            await barrier.CommitAndCloseAsync();

            await Assert.ThrowsAsync<IdentityOperationException>(() => acceptTask);
        }

        // 6. Fresh DbContext confirms NO user was created and invitation remains Pending with TokenHash B.
        await using (var verifyDb = CreateDbContext(testDb.TargetConnectionString))
        {
            var invAfter = await verifyDb.MerchantInvitations.AsNoTracking().SingleAsync(i => i.Id == invId);
            Assert.Equal(MerchantInvitationStatus.Pending, invAfter.Status);
            Assert.True(invAfter.TokenHash.SequenceEqual(hashB));
            Assert.False(await verifyDb.Users.AsNoTracking().AnyAsync(u => u.StoreId == storeId && u.Email == inviteEmail));
        }

        // 7. New tokenB MUST still be accepted cleanly.
        await using (var acceptB = factory.Services.CreateAsyncScope())
        {
            var auth = acceptB.ServiceProvider.GetRequiredService<IAuthService>();
            var accepted = await auth.AcceptMerchantInvitationAsync(
                storeId,
                new AcceptMerchantInvitationCommand(tokenB, "Valid Token B User", "ValidStrong!Password99"),
                CancellationToken.None);
            Assert.Equal(AppRole.MerchantOwner, accepted.Role);

            // P0 Regression Check: Accepting a StoreScoped (Member, StoreManager) invitation via AuthService
            // MUST assign MerchantAccountMembershipRole.Member (NEVER Owner!) and StoreMembershipRole.StoreManager.
            await using var roleDb = CreateDbContext(testDb.TargetConnectionString);
            var acceptedMam = await roleDb.MerchantAccountMemberships
                .AsNoTracking()
                .SingleAsync(m => m.UserId == accepted.UserId);
            Assert.Equal(MerchantAccountMembershipRole.Member, acceptedMam.Role);
            var acceptedSm = await roleDb.StoreMemberships
                .AsNoTracking()
                .SingleAsync(sm => sm.StoreId == storeId && sm.MerchantAccountMembershipId == acceptedMam.Id);
            Assert.Equal(StoreMembershipRole.StoreManager, acceptedSm.Role);
        }
    }

    [Fact]
    public async Task RFPostMerge02_SecuritySuspension_Vs_CustomerSessionIssuance_BlocksStaleTicket()
    {
        await using var testDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var factory = CreateDevelopmentFactory(testDb.TargetConnectionString);

        var adminId = Guid.NewGuid();
        Guid storeId;
        Guid customerId;
        ClaimsPrincipal customerPrincipal;

        await using (var setup = factory.Services.CreateAsyncScope())
        {
            var db = setup.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            await db.Database.MigrateAsync();
            await F01bTestActorHelper.EnsureActivePlatformAdminAsync(db, adminId, "admin@rf15.test");

            var storeService = CreateAuthenticatedPlatformStoreService(setup.ServiceProvider, adminId);
            var authService = setup.ServiceProvider.GetRequiredService<IAuthService>();
            var actor = new PlatformAuditActor(adminId, "admin@rf15.test", "corr-rfpm02-sec01", "127.0.0.1");

            var store = await storeService.CreateStoreAsync(
                new CreateStoreCommand("RFPM02 Session Race", "rfpm02-session-race", StoreType.OnlineOnly, "JOD", "UTC", true, false),
                actor, CancellationToken.None);
            storeId = store.Id;
            await storeService.ApproveStoreAsync(storeId, actor, CancellationToken.None);

            var customer = await authService.RegisterCustomerAsync(
                storeId,
                new RegisterCustomerCommand("rfpm02-cust@rf15.test", "Customer Race", "ValidStrong!Password99"),
                CancellationToken.None);
            customerId = customer!.UserId;

            setup.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
                .SetCurrent(IdentityLookupScope.ForStore(storeId));
            var um = setup.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
            var user = await um.FindByIdAsync(customerId.ToString());
            var claims = new List<Claim>
            {
                new(um.Options.ClaimsIdentity.UserIdClaimType, user!.Id.ToString()),
                new(ClaimTypes.Email, user.Email!),
                new(ClaimTypes.Name, user.DisplayName),
                new(ClaimTypes.Role, nameof(AppRole.Customer)),
                new(um.Options.ClaimsIdentity.SecurityStampClaimType, user.SecurityStamp!),
                new("store_id", storeId.ToString()),
                new("mfa_enrolled", "false")
            };
            customerPrincipal = new ClaimsPrincipal(
                new ClaimsIdentity(claims, Microsoft.AspNetCore.Identity.IdentityConstants.ApplicationScheme));
        }

        // 1. Hold exclusive StoreLifecycle barrier lock.
        await using (var barrier = await AcquireExternalStoreLifecycleLockAsync(testDb.TargetConnectionString, storeId))
        {
            // 2. Start in-flight SqlSessionTicketStore.StoreAsync for Customer: validates user while Active, then waits on StoreLifecycle lock.
            var storeTicketTask = Task.Run(async () =>
            {
                await using var s = factory.Services.CreateAsyncScope();
                s.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
                    .SetCurrent(IdentityLookupScope.ForStore(storeId));
                var httpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext { RequestServices = s.ServiceProvider };
                var ticketStore = Microsoft.Extensions.DependencyInjection.ActivatorUtilities
                    .CreateInstance<RetailFlow.Api.Auth.SqlSessionTicketStore>(s.ServiceProvider);
                var ticket = new Microsoft.AspNetCore.Authentication.AuthenticationTicket(
                    customerPrincipal,
                    new Microsoft.AspNetCore.Authentication.AuthenticationProperties { IsPersistent = true },
                    Microsoft.AspNetCore.Identity.IdentityConstants.ApplicationScheme);
                return await ticketStore.StoreAsync(ticket, httpContext, CancellationToken.None);
            });

            // 3. Deterministically observe waiter in sys.dm_tran_locks (zero Task.Delay).
            await WaitForAppLockWaiterAsync(testDb.TargetConnectionString, storeId);
            Assert.False(storeTicketTask.IsCompleted);

            // 4. Inside barrier transaction, perform Security Suspension + delete store-scoped tickets.
            await barrier.ExecuteSqlAsync(
                "UPDATE [dbo].[Stores] SET [Status] = 3, [SuspensionKind] = 2, [StatusReason] = N'Security suspension race' WHERE [Id] = @storeId;",
                ("@storeId", storeId));
            await barrier.ExecuteSqlAsync(
                "DELETE FROM [dbo].[SessionTickets] WHERE [StoreId] = @storeId;",
                ("@storeId", storeId));

            // 5. Commit barrier; StoreAsync acquires lock, sees Suspended, and MUST fail closed.
            await barrier.CommitAndCloseAsync();

            await Assert.ThrowsAsync<InvalidOperationException>(() => storeTicketTask);
        }

        // 6. Reactivate store and confirm ZERO session tickets survived.
        await using (var reactScope = factory.Services.CreateAsyncScope())
        {
            var storeService = CreateAuthenticatedPlatformStoreService(reactScope.ServiceProvider, adminId);
            var actor = new PlatformAuditActor(adminId, "admin@rf15.test", "corr-rfpm02-react", "127.0.0.1");
            Assert.True(await storeService.ReactivateStoreAsync(storeId, actor, "Incident resolved", CancellationToken.None));
        }

        await using var verifyDb = CreateDbContext(testDb.TargetConnectionString);
        Assert.Equal(0, await verifyDb.SessionTickets.AsNoTracking().CountAsync(t => t.StoreId == storeId));
    }

    private static async Task<ExternalAppLockBarrier> AcquireExternalStoreLifecycleLockAsync(string connectionString, Guid storeId)
    {
        var conn = new Microsoft.Data.SqlClient.SqlConnection(connectionString);
        await conn.OpenAsync();
        var tx = (Microsoft.Data.SqlClient.SqlTransaction)await conn.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandType = System.Data.CommandType.StoredProcedure;
        cmd.CommandText = "sys.sp_getapplock";
        cmd.Parameters.AddWithValue("@Resource", $"RetailFlow:StoreLifecycle:{storeId:N}");
        cmd.Parameters.AddWithValue("@LockMode", "Exclusive");
        cmd.Parameters.AddWithValue("@LockOwner", "Transaction");
        cmd.Parameters.AddWithValue("@DbPrincipal", "public");
        cmd.Parameters.AddWithValue("@LockTimeout", 5000);
        var rc = cmd.Parameters.Add("@ReturnCode", System.Data.SqlDbType.Int);
        rc.Direction = System.Data.ParameterDirection.ReturnValue;
        await cmd.ExecuteNonQueryAsync();
        if (rc.Value is not int code || code < 0)
        {
            await tx.DisposeAsync();
            await conn.DisposeAsync();
            throw new InvalidOperationException($"Failed to acquire external barrier lock (ReturnCode={rc.Value}).");
        }

        return new ExternalAppLockBarrier(conn, tx);
    }

    private static async Task WaitForAppLockWaiterAsync(string connectionString, Guid storeId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(4);
        var prefix = $"RetailFlow:StoreLifecycle:{storeId:N}"[..32];
        await using var conn = new Microsoft.Data.SqlClient.SqlConnection(connectionString);
        await conn.OpenAsync();
        while (DateTime.UtcNow < deadline)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT COUNT(1)
                FROM sys.dm_tran_locks
                WHERE resource_database_id = DB_ID()
                  AND resource_type = N'APPLICATION'
                  AND request_status = N'WAIT';
                """;
            var count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            if (count > 0)
            {
                return;
            }
            await Task.Yield();
        }
        throw new TimeoutException($"Timed out waiting for SQL Server app lock waiter on {prefix}...");
    }

    private sealed class ExternalAppLockBarrier(
        Microsoft.Data.SqlClient.SqlConnection connection,
        Microsoft.Data.SqlClient.SqlTransaction transaction) : IAsyncDisposable
    {
        private bool _completed;

        public async Task ExecuteSqlAsync(string sql, params (string Name, object Value)[] parameters)
        {
            await using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = sql;
            foreach (var (name, value) in parameters)
            {
                cmd.Parameters.AddWithValue(name, value);
            }
            await cmd.ExecuteNonQueryAsync();
        }

        public async Task CommitAndCloseAsync()
        {
            if (_completed) return;
            _completed = true;
            await transaction.CommitAsync();
            await transaction.DisposeAsync();
            await connection.DisposeAsync();
        }

        public async ValueTask DisposeAsync()
        {
            if (_completed) return;
            _completed = true;
            await transaction.RollbackAsync();
            await transaction.DisposeAsync();
            await connection.DisposeAsync();
        }
    }

    private static string ComputeCurrentTotp(string base32Secret, DateTimeOffset now)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var cleaned = base32Secret.Trim().ToUpperInvariant().Replace(" ", string.Empty);
        var bytes = new List<byte>();
        int buffer = 0, bits = 0;
        foreach (var ch in cleaned)
        {
            var val = alphabet.IndexOf(ch);
            if (val < 0) continue;
            buffer = (buffer << 5) | val;
            bits += 5;
            if (bits >= 8)
            {
                bytes.Add((byte)((buffer >> (bits - 8)) & 0xFF));
                bits -= 8;
            }
        }
        var key = bytes.ToArray();
        var step = now.ToUnixTimeSeconds() / 30;
        var counter = BitConverter.GetBytes(step);
        if (BitConverter.IsLittleEndian) Array.Reverse(counter);
        using var hmac = new HMACSHA1(key);
        var hash = hmac.ComputeHash(counter);
        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24)
            | ((hash[offset + 1] & 0xFF) << 16)
            | ((hash[offset + 2] & 0xFF) << 8)
            | (hash[offset + 3] & 0xFF);
        return (binary % 1_000_000).ToString("D6");
    }

    private static RetailFlowDbContext CreateDbContext(string connectionString) =>
        new(new DbContextOptionsBuilder<RetailFlowDbContext>().UseSqlServer(connectionString).Options);

    private static WebApplicationFactory<Program> CreateDevelopmentFactory(string connectionString) =>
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
                    ["BreachedPassword:Enabled"] = "false",
                    ["RateLimiting:UseRedis"] = "false"
                });
            });
        });

    private sealed class TestAdminAuthHandler(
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
            return Task.FromResult(Microsoft.AspNetCore.Authentication.AuthenticateResult.Success(
                new Microsoft.AspNetCore.Authentication.AuthenticationTicket(new ClaimsPrincipal(identity), "TestAuth")));
        }
    }
}
