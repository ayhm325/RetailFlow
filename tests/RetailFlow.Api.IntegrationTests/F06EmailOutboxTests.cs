using RetailFlow.Api.IntegrationTests.Helpers;
using System.Collections.Concurrent;
using System.Data;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using RetailFlow.Application.Identity;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Telemetry;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// F-06: Durable SQL-backed email outbox, worker-time token generation, tenant isolation, and timing floor tests.
/// </summary>
public sealed class F06EmailOutboxTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public F06EmailOutboxTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private sealed class GatedEmailSender : IRetailFlowEmailSender
    {
        public bool ThrowOnSend { get; set; }
        public TaskCompletionSource SendStarted { get; private set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ReleaseSend { get; private set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ConcurrentQueue<(string To, string Link)> PasswordResets { get; } = new();
        public ConcurrentQueue<(string To, string Link)> EmailConfirmations { get; } = new();

        public void ResetGate(bool throwOnSend = false)
        {
            ThrowOnSend = throwOnSend;
            SendStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            ReleaseSend = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        public async Task SendPasswordResetAsync(string toEmail, string resetLink, CancellationToken cancellationToken)
        {
            SendStarted.TrySetResult();
            await ReleaseSend.Task.WaitAsync(cancellationToken);
            if (ThrowOnSend)
            {
                throw new InvalidOperationException("Simulated transient SMTP failure.");
            }
            PasswordResets.Enqueue((toEmail, resetLink));
        }

        public async Task SendEmailConfirmationAsync(string toEmail, string confirmationLink, CancellationToken cancellationToken)
        {
            SendStarted.TrySetResult();
            await ReleaseSend.Task.WaitAsync(cancellationToken);
            if (ThrowOnSend)
            {
                throw new InvalidOperationException("Simulated transient SMTP failure.");
            }
            EmailConfirmations.Enqueue((toEmail, confirmationLink));
        }

        public Task SendSecurityNotificationAsync(string toEmail, string subject, string message, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private WebApplicationFactory<Program> CreateFactory(
        IRetailFlowEmailSender sender,
        Dictionary<string, string?>? extraConfig = null)
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(Environments.Development);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["AllowedHosts"] = "localhost",
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["RateLimiting:PermitLimit"] = "5000",
                        ["RateLimiting:AuthPermitLimit"] = "5000",
                        ["EmailOutbox:PollIntervalMilliseconds"] = "50"
                    };

                    if (extraConfig is not null)
                    {
                        foreach (var kvp in extraConfig)
                        {
                            values[kvp.Key] = kvp.Value;
                        }
                    }

                    config.AddInMemoryCollection(values);
                });

                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<IRetailFlowEmailSender>();
                    services.AddSingleton(sender);
                });
            });
    }

    private async Task<(Guid StoreId, string Slug, Guid UserId)> SeedStoreAndUserAsync(
        WebApplicationFactory<Program> factory,
        string prefix,
        string email,
        bool emailConfirmed = true)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var store = Store.Create(Guid.NewGuid(), $"{prefix} Store", $"{prefix}-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        var userId = Guid.NewGuid();
        await using var scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
            .SetCurrent(IdentityLookupScope.ForStore(store.Id));

        var um = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        var rm = scope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();
        if (!await rm.RoleExistsAsync(IdentityRoleNames.Customer))
        {
            await rm.CreateAsync(new RetailFlowIdentityRole
            {
                Id = RetailFlowIdentityRole.CustomerRoleId,
                Name = IdentityRoleNames.Customer,
                NormalizedName = IdentityRoleNames.Customer.ToUpperInvariant()
            });
        }

        var user = new RetailFlowIdentityUser
        {
            Id = userId,
            UserName = userId.ToString("N"),
            Email = email,
            DisplayName = "F06 User",
            StoreId = store.Id,
            IsActive = true,
            EmailConfirmed = emailConfirmed,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled
        };
        Assert.True((await um.CreateAsync(user, "F06Passphrase!2026")).Succeeded);
        Assert.True((await um.AddToRoleAsync(user, IdentityRoleNames.Customer)).Succeeded);

        return (store.Id, store.Slug, userId);
    }

    private static async Task<Guid> SeedPlatformAdminAsync(WebApplicationFactory<Program> factory, string email)
    {
        var adminId = Guid.NewGuid();
        await using var scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
            .SetCurrent(IdentityLookupScope.ForSystemProvisioning());

        var um = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        var rm = scope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();
        if (!await rm.RoleExistsAsync(IdentityRoleNames.PlatformAdmin))
        {
            await rm.CreateAsync(new RetailFlowIdentityRole
            {
                Id = RetailFlowIdentityRole.PlatformAdminRoleId,
                Name = IdentityRoleNames.PlatformAdmin,
                NormalizedName = IdentityRoleNames.PlatformAdmin.ToUpperInvariant()
            });
        }

        var admin = new RetailFlowIdentityUser
        {
            Id = adminId,
            UserName = adminId.ToString("N"),
            Email = email,
            DisplayName = "F06 PlatformAdmin",
            StoreId = null,
            IdentityCategory = IdentityCategory.PlatformAdmin,
            IsActive = true,
            EmailConfirmed = true,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled
        };
        Assert.True((await um.CreateAsync(admin, "F06AdminPass!2026")).Succeeded);
        Assert.True((await um.AddToRoleAsync(admin, IdentityRoleNames.PlatformAdmin)).Succeeded);
        return adminId;
    }

    private async Task CleanupAsync(Guid[] storeIds, Guid[] userIds)
    {
        await using var db = _fixture.CreateDbContext();
        await db.EmailOutboxMessages.Where(m => userIds.Contains(m.UserId)).ExecuteDeleteAsync();
        await db.SessionTickets.Where(t => userIds.Contains(t.UserId)).ExecuteDeleteAsync();
        await db.UserRoles.Where(r => userIds.Contains(r.UserId)).ExecuteDeleteAsync();
        await db.Users.Where(u => userIds.Contains(u.Id)).ExecuteDeleteAsync();
        await db.StoreSettings.Where(s => storeIds.Contains(s.StoreId)).ExecuteDeleteAsync();
        await db.Stores.Where(s => storeIds.Contains(s.Id)).ExecuteDeleteAsync();
    }

    [Fact]
    public async Task A1_StoreForgotPassword_Returns202WithoutWaitingForSmtp()
    {
        var sender = new GatedEmailSender();
        await using var factory = CreateFactory(sender);
        var email = $"f06-a1-{Guid.NewGuid():N}@retailflow.test";
        var (storeId, slug, userId) = await SeedStoreAndUserAsync(factory, "f06a1", email);

        try
        {
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            var httpResp = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/forgot-password", new ForgotPasswordCommand(email))
                .WaitAsync(TimeSpan.FromSeconds(2));

            Assert.Equal(HttpStatusCode.Accepted, httpResp.StatusCode);

            // Worker must eventually enter the gated sender while HTTP already returned 202.
            await sender.SendStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            sender.ReleaseSend.SetResult();
        }
        finally
        {
            sender.ReleaseSend.TrySetResult();
            await CleanupAsync([storeId], [userId]);
        }
    }

    [Fact]
    public async Task A2_PlatformForgotPassword_Returns202WithoutWaitingForSmtp()
    {
        var sender = new GatedEmailSender();
        await using var factory = CreateFactory(sender);
        var email = $"f06-a2-{Guid.NewGuid():N}@retailflow.test";
        var adminId = await SeedPlatformAdminAsync(factory, email);

        try
        {
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            var httpResp = await client.PostAsJsonAsync("/api/platform/auth/forgot-password", new ForgotPasswordCommand(email))
                .WaitAsync(TimeSpan.FromSeconds(2));

            Assert.Equal(HttpStatusCode.Accepted, httpResp.StatusCode);
            await sender.SendStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            sender.ReleaseSend.SetResult();
        }
        finally
        {
            sender.ReleaseSend.TrySetResult();
            await CleanupAsync([], [adminId]);
        }
    }

    [Fact]
    public async Task A3_StoreResendConfirmation_Returns202WithoutWaitingForSmtp()
    {
        var sender = new GatedEmailSender();
        await using var factory = CreateFactory(sender);
        var email = $"f06-a3-{Guid.NewGuid():N}@retailflow.test";
        var (storeId, slug, userId) = await SeedStoreAndUserAsync(factory, "f06a3", email, emailConfirmed: false);

        try
        {
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            var httpResp = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/resend-confirmation", new ResendConfirmationCommand(email))
                .WaitAsync(TimeSpan.FromSeconds(2));

            Assert.Equal(HttpStatusCode.Accepted, httpResp.StatusCode);
            await sender.SendStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            sender.ReleaseSend.SetResult();
        }
        finally
        {
            sender.ReleaseSend.TrySetResult();
            await CleanupAsync([storeId], [userId]);
        }
    }

    [Fact]
    public async Task A4_UnknownAndIneligibleAccounts_Return202WithoutEnqueuingOrSending()
    {
        var sender = new GatedEmailSender();
        await using var factory = CreateFactory(sender);
        var confirmedEmail = $"f06-a4-{Guid.NewGuid():N}@retailflow.test";
        var (storeId, slug, userId) = await SeedStoreAndUserAsync(factory, "f06a4", confirmedEmail, emailConfirmed: true);

        try
        {
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            using var rUnknown = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/forgot-password", new ForgotPasswordCommand($"unk-{Guid.NewGuid():N}@retailflow.test"));
            using var rConfirmed = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/resend-confirmation", new ResendConfirmationCommand(confirmedEmail));

            Assert.Equal(HttpStatusCode.Accepted, rUnknown.StatusCode);
            Assert.Equal(HttpStatusCode.Accepted, rConfirmed.StatusCode);
            await Task.Delay(150);
            Assert.False(sender.SendStarted.Task.IsCompleted);

            await using var db = _fixture.CreateDbContext();
            Assert.False(await db.EmailOutboxMessages.AnyAsync(m => m.UserId == userId));
        }
        finally
        {
            sender.ReleaseSend.TrySetResult();
            await CleanupAsync([storeId], [userId]);
        }
    }

    [Fact]
    public async Task B1_B2_AtomicCooldownAndOutbox_RollsBackBothBucketsOnOutboxInsertFailure()
    {
        await using var tempDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        var connStr = tempDb.TargetConnectionString;
        var dbOptions = new DbContextOptionsBuilder<RetailFlowDbContext>().UseSqlServer(connStr).Options;
        await using (var initDb = new RetailFlowDbContext(dbOptions))
        {
            await initDb.Database.MigrateAsync();
        }

        // Inject SQL trigger to fail INSERT INTO dbo.EmailOutboxMessages and prove atomic rollback of both cooldown buckets.
        await using (var conn = new SqlConnection(connStr))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                CREATE TRIGGER dbo.TR_TestFailOutboxInsert
                ON dbo.EmailOutboxMessages
                INSTEAD OF INSERT
                AS
                BEGIN
                    THROW 50001, 'Simulated outbox persistence failure.', 1;
                END;
                """;
            await cmd.ExecuteNonQueryAsync();
        }

        var email = $"f06-b2-{Guid.NewGuid():N}@retailflow.test".ToUpperInvariant();
        var userId = Guid.NewGuid();
        var storeId = Guid.NewGuid();
        var stampHash = SHA256.HashData(Encoding.UTF8.GetBytes("stamp-1"));
        var testKey = Convert.ToBase64String(Enumerable.Repeat((byte)0x33, 64).ToArray());

        using var loggerFactory = LoggerFactory.Create(_ => { });
        var fp = new EmailCooldownFingerprintService(
            Microsoft.Extensions.Options.Options.Create(new EmailCooldownOptions { FingerprintKeyBase64 = testKey }),
            new TestHostEnv(Environments.Production),
            loggerFactory.CreateLogger<EmailCooldownFingerprintService>());

        await using (var db = new RetailFlowDbContext(dbOptions))
        {
            var store = new SqlEmailCooldownStore(
                db,
                fp,
                Microsoft.Extensions.Options.Options.Create(new EmailCooldownOptions { FingerprintKeyBase64 = testKey }),
                loggerFactory.CreateLogger<SqlEmailCooldownStore>());

            var outcome = await store.TryReserveAndEnqueueOutboxAsync(
                userId, email, storeId, EmailCooldownPurpose.PasswordReset, stampHash, CancellationToken.None);

            Assert.Equal(EmailCooldownReservationOutcome.InfrastructureFailure, outcome);
            Assert.Empty(await db.EmailCooldownReservations.AsNoTracking().ToListAsync());
            Assert.Empty(await db.EmailOutboxMessages.AsNoTracking().ToListAsync());
        }

        // Drop trigger and confirm normal enqueue creates 1 outbox row + 2 cooldown buckets, and repeat creates 0 extra rows.
        await using (var conn = new SqlConnection(connStr))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DROP TRIGGER dbo.TR_TestFailOutboxInsert;";
            await cmd.ExecuteNonQueryAsync();
        }

        await using (var db = new RetailFlowDbContext(dbOptions))
        {
            var store = new SqlEmailCooldownStore(
                db,
                fp,
                Microsoft.Extensions.Options.Options.Create(new EmailCooldownOptions { FingerprintKeyBase64 = testKey }),
                loggerFactory.CreateLogger<SqlEmailCooldownStore>());

            var ok = await store.TryReserveAndEnqueueOutboxAsync(
                userId, email, storeId, EmailCooldownPurpose.PasswordReset, stampHash, CancellationToken.None);
            var dup = await store.TryReserveAndEnqueueOutboxAsync(
                userId, email, storeId, EmailCooldownPurpose.PasswordReset, stampHash, CancellationToken.None);

            Assert.Equal(EmailCooldownReservationOutcome.Reserved, ok);
            Assert.Equal(EmailCooldownReservationOutcome.RejectedByAccountCooldown, dup);
            Assert.Equal(2, await db.EmailCooldownReservations.AsNoTracking().CountAsync());
            Assert.Single(await db.EmailOutboxMessages.AsNoTracking().ToListAsync());
        }
    }

    [Fact]
    public async Task C1_C2_C3_TenantIsolationAndSecuritySnapshotChecks_CancelStaleOrMismatchedJobs()
    {
        var sender = new GatedEmailSender();
        sender.ReleaseSend.SetResult();
        await using var factory = CreateFactory(sender, new Dictionary<string, string?>
        {
            ["EmailOutbox:PollIntervalMilliseconds"] = "60000" // Drive processor manually for deterministic assertions
        });

        var emailA = $"f06-c1a-{Guid.NewGuid():N}@retailflow.test";
        var emailB = $"f06-c1b-{Guid.NewGuid():N}@retailflow.test";
        var emailPlat = $"f06-c1p-{Guid.NewGuid():N}@retailflow.test";
        var (storeAId, _, userAId) = await SeedStoreAndUserAsync(factory, "f06ca", emailA, emailConfirmed: false);
        var (storeBId, _, userBId) = await SeedStoreAndUserAsync(factory, "f06cb", emailB, emailConfirmed: true);
        var platAdminId = await SeedPlatformAdminAsync(factory, emailPlat);

        var processor = factory.Services.GetRequiredService<EmailOutboxProcessor>();
        var stampA = await GetSecurityStampHashAsync(factory, storeAId, userAId);
        var stampB = await GetSecurityStampHashAsync(factory, storeBId, userBId);
        var stampP = await GetSecurityStampHashAsync(factory, null, platAdminId);

        var tamperedCrossStoreId = Guid.NewGuid();
        var tamperedStorePlatformId = Guid.NewGuid();
        var tamperedPlatStoreId = Guid.NewGuid();
        var invalidEmptyStoreId = Guid.NewGuid();
        var deactivatedUserJobId = Guid.NewGuid();
        var stampChangedJobId = Guid.NewGuid();
        var alreadyConfirmedJobId = Guid.NewGuid();
        var suspendedStoreJobId = Guid.NewGuid();

        try
        {
            await using (var db = _fixture.CreateDbContext())
            {
                var now = DateTimeOffset.UtcNow;
                db.EmailOutboxMessages.AddRange(
                    EmailOutboxMessage.CreatePending(tamperedCrossStoreId, userBId, storeAId, EmailCooldownPurpose.PasswordReset, stampB, now),
                    EmailOutboxMessage.CreatePending(tamperedStorePlatformId, platAdminId, storeAId, EmailCooldownPurpose.PasswordReset, stampP, now),
                    EmailOutboxMessage.CreatePending(tamperedPlatStoreId, userAId, null, EmailCooldownPurpose.PasswordReset, stampA, now),
                    EmailOutboxMessage.CreatePending(invalidEmptyStoreId, userAId, null, EmailCooldownPurpose.PasswordReset, stampA, now));

                // Force StoreId = Guid.Empty directly for C2
                await db.SaveChangesAsync();
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE dbo.EmailOutboxMessages SET StoreId = {Guid.Empty} WHERE Id = {invalidEmptyStoreId};");
            }

            var processed1 = await processor.ProcessDueBatchAsync(CancellationToken.None);
            Assert.Equal(4, processed1);
            Assert.Empty(sender.PasswordResets);

            await using (var db = _fixture.CreateDbContext())
            {
                var statuses = await db.EmailOutboxMessages.AsNoTracking()
                    .Where(m => new[] { tamperedCrossStoreId, tamperedStorePlatformId, tamperedPlatStoreId, invalidEmptyStoreId }.Contains(m.Id))
                    .ToListAsync();
                Assert.All(statuses, m => Assert.Equal(EmailOutboxStatus.Cancelled, m.Status));
            }

            // C3: Enqueue valid jobs, then mutate SecurityStamp, Confirm Email, Deactivate, and Suspend Store before worker runs.
            await using (var db = _fixture.CreateDbContext())
            {
                var now = DateTimeOffset.UtcNow;
                db.EmailOutboxMessages.AddRange(
                    EmailOutboxMessage.CreatePending(stampChangedJobId, userAId, storeAId, EmailCooldownPurpose.PasswordReset, SHA256.HashData(Encoding.UTF8.GetBytes("stale-stamp")), now),
                    EmailOutboxMessage.CreatePending(alreadyConfirmedJobId, userBId, storeBId, EmailCooldownPurpose.EmailConfirmation, stampB, now),
                    EmailOutboxMessage.CreatePending(deactivatedUserJobId, userAId, storeAId, EmailCooldownPurpose.PasswordReset, stampA, now),
                    EmailOutboxMessage.CreatePending(suspendedStoreJobId, userBId, storeBId, EmailCooldownPurpose.PasswordReset, stampB, now));
                await db.SaveChangesAsync();

                await db.Users.Where(u => u.Id == userAId).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false));
                await db.Stores.Where(s => s.Id == storeBId).ExecuteUpdateAsync(s => s.SetProperty(st => st.Status, StoreStatus.Suspended));
            }

            await processor.ProcessDueBatchAsync(CancellationToken.None);
            Assert.Empty(sender.PasswordResets);
            Assert.Empty(sender.EmailConfirmations);

            await using (var db = _fixture.CreateDbContext())
            {
                var c3Rows = await db.EmailOutboxMessages.AsNoTracking()
                    .Where(m => new[] { stampChangedJobId, alreadyConfirmedJobId, deactivatedUserJobId, suspendedStoreJobId }.Contains(m.Id))
                    .ToListAsync();
                Assert.All(c3Rows, m => Assert.Equal(EmailOutboxStatus.Cancelled, m.Status));
            }
        }
        finally
        {
            await using (var db = _fixture.CreateDbContext())
            {
                await db.EmailOutboxMessages.Where(m =>
                    new[] { tamperedCrossStoreId, tamperedStorePlatformId, tamperedPlatStoreId, invalidEmptyStoreId,
                            deactivatedUserJobId, stampChangedJobId, alreadyConfirmedJobId, suspendedStoreJobId }.Contains(m.Id))
                    .ExecuteDeleteAsync();
            }
            await CleanupAsync([storeAId, storeBId], [userAId, userBId, platAdminId]);
        }
    }

    [Fact]
    public async Task D1_TwoIndependentWorkers_LeaseIsolation_ExpiredLeaseRecovery_AndStaleClaimRejection()
    {
        var sender = new GatedEmailSender();
        sender.ReleaseSend.SetResult();
        await using var factory1 = CreateFactory(sender, new Dictionary<string, string?> { ["EmailOutbox:PollIntervalMilliseconds"] = "60000" });
        await using var factory2 = CreateFactory(sender, new Dictionary<string, string?> { ["EmailOutbox:PollIntervalMilliseconds"] = "60000" });

        var email = $"f06-d1-{Guid.NewGuid():N}@retailflow.test";
        var (storeId, _, userId) = await SeedStoreAndUserAsync(factory1, "f06d1", email);
        var stamp = await GetSecurityStampHashAsync(factory1, storeId, userId);

        var p1 = factory1.Services.GetRequiredService<EmailOutboxProcessor>();
        var p2 = factory2.Services.GetRequiredService<EmailOutboxProcessor>();
        var job1 = Guid.NewGuid();
        var job2 = Guid.NewGuid();

        try
        {
            await using (var db = _fixture.CreateDbContext())
            {
                var now = DateTimeOffset.UtcNow.AddSeconds(-5);
                db.EmailOutboxMessages.AddRange(
                    EmailOutboxMessage.CreatePending(job1, userId, storeId, EmailCooldownPurpose.PasswordReset, stamp, now),
                    EmailOutboxMessage.CreatePending(job2, userId, storeId, EmailCooldownPurpose.PasswordReset, stamp, now.AddSeconds(1)));
                await db.SaveChangesAsync();
            }

            var claim1 = await p1.ClaimBatchAsync(1, CancellationToken.None);
            var claim2 = await p2.ClaimBatchAsync(1, CancellationToken.None);
            Assert.Single(claim1);
            Assert.Single(claim2);
            Assert.NotEqual(claim1[0].Id, claim2[0].Id);

            // While leases are valid, neither worker can claim again.
            Assert.Empty(await p2.ClaimBatchAsync(10, CancellationToken.None));

            // Expire claim1's lease in SQL; worker 2 recovers it with a new ClaimToken and AttemptCount = 2.
            await using (var db = _fixture.CreateDbContext())
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE dbo.EmailOutboxMessages
                    SET LeaseExpiresAtUtc = DATEADD(SECOND, -5, CAST(TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00') AS datetimeoffset(3)))
                    WHERE Id = {claim1[0].Id};
                    """);
            }

            var recovered = await p2.ClaimBatchAsync(1, CancellationToken.None);
            Assert.Single(recovered);
            Assert.Equal(claim1[0].Id, recovered[0].Id);
            Assert.Equal(2, recovered[0].AttemptCount);
            Assert.NotEqual(claim1[0].ClaimToken, recovered[0].ClaimToken);

            // Stale claim1 runs production ProcessClaimedMessageAsync with old ClaimToken -> fenced out; status remains Processing under recovered ClaimToken.
            await p1.ProcessClaimedMessageAsync(claim1[0], CancellationToken.None);

            await using (var db = _fixture.CreateDbContext())
            {
                var row = await db.EmailOutboxMessages.AsNoTracking().SingleAsync(m => m.Id == claim1[0].Id);
                Assert.Equal(EmailOutboxStatus.Processing, row.Status);
                Assert.Equal(recovered[0].ClaimToken, row.ClaimToken);
            }
        }
        finally
        {
            await using (var db = _fixture.CreateDbContext())
            {
                await db.EmailOutboxMessages.Where(m => m.Id == job1 || m.Id == job2).ExecuteDeleteAsync();
            }
            await CleanupAsync([storeId], [userId]);
        }
    }

    [Fact]
    public async Task E1_E2_E3_Retries_DeadLetter_AndShutdownCancellationRecovery()
    {
        var sender = new GatedEmailSender { ThrowOnSend = true };
        sender.ReleaseSend.SetResult();
        await using var factory = CreateFactory(sender, new Dictionary<string, string?>
        {
            ["EmailOutbox:PollIntervalMilliseconds"] = "60000",
            ["EmailOutbox:MaxAttempts"] = "2",
            ["EmailOutbox:RetryDelaySeconds:0"] = "1"
        });

        var email = $"f06-e1-{Guid.NewGuid():N}@retailflow.test";
        var (storeId, _, userId) = await SeedStoreAndUserAsync(factory, "f06e1", email);
        var stamp = await GetSecurityStampHashAsync(factory, storeId, userId);
        var processor = factory.Services.GetRequiredService<EmailOutboxProcessor>();
        long outboxProcessingFailures = 0;
        long outboxDeadLettered = 0;
        using var meterListener = new MeterListener
        {
            InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Meter.Name == RetailFlowInfrastructureTelemetry.MeterName &&
                    instrument.Name is "retailflow.email.outbox.processing_failures" or "retailflow.email.outbox.dead_lettered")
                {
                    listener.EnableMeasurementEvents(instrument);
                }
            }
        };
        meterListener.SetMeasurementEventCallback<long>((instrument, value, _, _) =>
        {
            if (instrument.Name == "retailflow.email.outbox.processing_failures")
            {
                Interlocked.Add(ref outboxProcessingFailures, value);
            }
            else if (instrument.Name == "retailflow.email.outbox.dead_lettered")
            {
                Interlocked.Add(ref outboxDeadLettered, value);
            }
        });
        meterListener.Start();
        var retryJob = Guid.NewGuid();
        var dlqJob = Guid.NewGuid();
        var cancelJob = Guid.NewGuid();

        try
        {
            // E1: Transient failure -> retry scheduled -> succeeds on attempt 2.
            await using (var db = _fixture.CreateDbContext())
            {
                db.EmailOutboxMessages.Add(EmailOutboxMessage.CreatePending(retryJob, userId, storeId, EmailCooldownPurpose.PasswordReset, stamp, DateTimeOffset.UtcNow.AddSeconds(-5)));
                await db.SaveChangesAsync();
            }

            await processor.ProcessDueBatchAsync(CancellationToken.None);
            await using (var db = _fixture.CreateDbContext())
            {
                var r1 = await db.EmailOutboxMessages.AsNoTracking().SingleAsync(m => m.Id == retryJob);
                Assert.Equal(EmailOutboxStatus.Pending, r1.Status);
                Assert.Equal(1, r1.AttemptCount);
                Assert.Equal("SmtpDeliveryFailed", r1.LastFailureCode);

                // Make retry due immediately and allow SMTP to succeed.
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE dbo.EmailOutboxMessages SET NextAttemptAtUtc = DATEADD(SECOND, -1, CAST(TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00') AS datetimeoffset(3))) WHERE Id = {retryJob};");
            }

            sender.ThrowOnSend = false;
            await processor.ProcessDueBatchAsync(CancellationToken.None);
            await using (var db = _fixture.CreateDbContext())
            {
                var r2 = await db.EmailOutboxMessages.AsNoTracking().SingleAsync(m => m.Id == retryJob);
                Assert.Equal(EmailOutboxStatus.Completed, r2.Status);
                Assert.Equal(2, r2.AttemptCount);
                Assert.NotNull(r2.CompletedAtUtc);
            }

            // E2: MaxAttempts (2) exhausted -> DeadLettered.
            sender.ThrowOnSend = true;
            await using (var db = _fixture.CreateDbContext())
            {
                db.EmailOutboxMessages.Add(EmailOutboxMessage.CreatePending(dlqJob, userId, storeId, EmailCooldownPurpose.PasswordReset, stamp, DateTimeOffset.UtcNow.AddSeconds(-5)));
                await db.SaveChangesAsync();
            }
            await processor.ProcessDueBatchAsync(CancellationToken.None);
            await using (var db = _fixture.CreateDbContext())
            {
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE dbo.EmailOutboxMessages SET NextAttemptAtUtc = DATEADD(SECOND, -1, CAST(TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00') AS datetimeoffset(3))) WHERE Id = {dlqJob};");
            }
            await processor.ProcessDueBatchAsync(CancellationToken.None);
            await using (var db = _fixture.CreateDbContext())
            {
                var dlq = await db.EmailOutboxMessages.AsNoTracking().SingleAsync(m => m.Id == dlqJob);
                Assert.Equal(EmailOutboxStatus.DeadLettered, dlq.Status);
                Assert.NotNull(dlq.DeadLetteredAtUtc);
                Assert.Equal(2, dlq.AttemptCount);
            }

            Assert.True(Interlocked.Read(ref outboxProcessingFailures) >= 3);
            Assert.True(Interlocked.Read(ref outboxDeadLettered) >= 1);

            // E3: Shutdown cancellation during SMTP leaves Processing lease intact for recovery.
            sender.ResetGate(throwOnSend: false);
            await using (var db = _fixture.CreateDbContext())
            {
                db.EmailOutboxMessages.Add(EmailOutboxMessage.CreatePending(cancelJob, userId, storeId, EmailCooldownPurpose.PasswordReset, stamp, DateTimeOffset.UtcNow.AddSeconds(-5)));
                await db.SaveChangesAsync();
            }
            using var cts = new CancellationTokenSource();
            var runTask = processor.ProcessDueBatchAsync(cts.Token);
            await sender.SendStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runTask);

            await using (var db = _fixture.CreateDbContext())
            {
                var c = await db.EmailOutboxMessages.AsNoTracking().SingleAsync(m => m.Id == cancelJob);
                Assert.Equal(EmailOutboxStatus.Processing, c.Status);
                Assert.NotNull(c.ClaimToken);
            }
        }
        finally
        {
            sender.ReleaseSend.TrySetResult();
            await using (var db = _fixture.CreateDbContext())
            {
                await db.EmailOutboxMessages.Where(m => m.Id == retryJob || m.Id == dlqJob || m.Id == cancelJob).ExecuteDeleteAsync();
            }
            await CleanupAsync([storeId], [userId]);
        }
    }

    [Fact]
    public async Task F1_OutboxRowAndLogs_ContainNoPlaintextEmailTokenOrResetLink()
    {
        var sender = new GatedEmailSender();
        sender.ReleaseSend.SetResult();
        var logEntries = new ConcurrentQueue<string>();
        await using var factory = CreateFactory(sender).WithWebHostBuilder(b =>
            b.ConfigureLogging(l => l.AddProvider(new SimpleQueueLoggerProvider(logEntries))));

        var email = $"f06-privacy-secret-{Guid.NewGuid():N}@retailflow.test";
        var (storeId, slug, userId) = await SeedStoreAndUserAsync(factory, "f06f1", email);

        try
        {
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            using var resp = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/forgot-password", new ForgotPasswordCommand(email));
            Assert.Equal(HttpStatusCode.Accepted, resp.StatusCode);

            await sender.SendStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (sender.PasswordResets.IsEmpty && DateTime.UtcNow < deadline)
            {
                await Task.Delay(25);
            }
            Assert.Single(sender.PasswordResets);
            var (_, resetLink) = sender.PasswordResets.First();
            var tokenPart = resetLink.Split("token=").Last();

            await using var db = _fixture.CreateDbContext();
            var row = await db.EmailOutboxMessages.AsNoTracking().SingleAsync(m => m.UserId == userId);
            Assert.Equal(32, row.SecurityStampHash.Length);

            foreach (var msg in logEntries)
            {
                Assert.DoesNotContain(email, msg, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(tokenPart, msg, StringComparison.Ordinal);
                Assert.DoesNotContain(resetLink, msg, StringComparison.Ordinal);
            }
        }
        finally
        {
            sender.ReleaseSend.TrySetResult();
            await CleanupAsync([storeId], [userId]);
        }
    }

    [Fact]
    public async Task G1_MinimumResponseFloor_AppliesToUnknownAndEligibleRequests()
    {
        var sender = new GatedEmailSender();
        await using var factory = CreateFactory(sender, new Dictionary<string, string?>
        {
            ["EmailOutbox:PollIntervalMilliseconds"] = "60000"
        });
        var email = $"f06-g1-{Guid.NewGuid():N}@retailflow.test";
        var (storeId, slug, userId) = await SeedStoreAndUserAsync(factory, "f06g1", email);

        try
        {
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

            // Warm up
            await client.PostAsJsonAsync($"/api/stores/{slug}/auth/forgot-password", new ForgotPasswordCommand($"warm-{Guid.NewGuid():N}@retailflow.test"));

            var swUnknown = Stopwatch.StartNew();
            using var rUnknown = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/forgot-password", new ForgotPasswordCommand($"unk-{Guid.NewGuid():N}@retailflow.test"));
            swUnknown.Stop();

            var swEligible = Stopwatch.StartNew();
            using var rEligible = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/forgot-password", new ForgotPasswordCommand(email));
            swEligible.Stop();

            Assert.Equal(HttpStatusCode.Accepted, rUnknown.StatusCode);
            Assert.Equal(HttpStatusCode.Accepted, rEligible.StatusCode);
            Assert.True(swUnknown.ElapsedMilliseconds >= 85, $"Expected ~100ms floor for unknown account, observed {swUnknown.ElapsedMilliseconds}ms.");
            Assert.True(swEligible.ElapsedMilliseconds >= 85, $"Expected ~100ms floor for eligible account, observed {swEligible.ElapsedMilliseconds}ms.");
        }
        finally
        {
            sender.ReleaseSend.TrySetResult();
            await CleanupAsync([storeId], [userId]);
        }
    }

    [Fact]
    public async Task H1_EmailOutboxMigration_UpDownAndReapply_PreservesExistingData()
    {
        const string predecessor = "20261129083303_SEC01_AddEmailCooldownReservations";
        const string target = "20261129102029_F06_AddEmailOutboxMessages";

        await using var tempDb = await DisposableSqlTestDatabase.CreateAsync();
        var connStr = tempDb.TargetConnectionString;
        var dbOptions = new DbContextOptionsBuilder<RetailFlowDbContext>().UseSqlServer(connStr).Options;

        await using (var db = new RetailFlowDbContext(dbOptions))
        {
            await db.GetService<IMigrator>().MigrateAsync(predecessor);
        }

        var sentinelStoreId = Guid.NewGuid();
        var sentinelSlug = $"f06h1-{sentinelStoreId:N}"[..24];
        await using (var conn = new SqlConnection(connStr))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO dbo.Stores (Id, Name, Slug, StoreType, Status, CreatedAtUtc) VALUES (@Id, 'Outbox Sentinel', @Slug, 1, 1, SYSUTCDATETIME());";
            cmd.Parameters.AddWithValue("@Id", sentinelStoreId);
            cmd.Parameters.AddWithValue("@Slug", sentinelSlug);
            await cmd.ExecuteNonQueryAsync();
        }

        await using (var db = new RetailFlowDbContext(dbOptions))
        {
            await db.GetService<IMigrator>().MigrateAsync(target);
        }

        await using (var conn = new SqlConnection(connStr))
        {
            await conn.OpenAsync();
            await using var checkCmd = conn.CreateCommand();
            checkCmd.CommandText = """
                SELECT
                    CASE WHEN OBJECT_ID('dbo.EmailOutboxMessages', 'U') IS NOT NULL THEN 1 ELSE 0 END,
                    CASE WHEN OBJECT_ID('dbo.PK_EmailOutboxMessages', 'PK') IS NOT NULL THEN 1 ELSE 0 END,
                    CASE WHEN EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.EmailOutboxMessages') AND name = 'IX_EmailOutboxMessages_Status_NextAttemptAtUtc') THEN 1 ELSE 0 END,
                    CASE WHEN EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.EmailOutboxMessages') AND name = 'IX_EmailOutboxMessages_Status_LeaseExpiresAtUtc') THEN 1 ELSE 0 END;
                """;
            await using var r = await checkCmd.ExecuteReaderAsync();
            Assert.True(await r.ReadAsync());
            Assert.Equal(1, r.GetInt32(0));
            Assert.Equal(1, r.GetInt32(1));
            Assert.Equal(1, r.GetInt32(2));
            Assert.Equal(1, r.GetInt32(3));
        }

        await using (var db = new RetailFlowDbContext(dbOptions))
        {
            await db.GetService<IMigrator>().MigrateAsync(predecessor);
        }

        await using (var conn = new SqlConnection(connStr))
        {
            await conn.OpenAsync();
            await using var downCmd = conn.CreateCommand();
            downCmd.CommandText = """
                SELECT
                    CASE WHEN OBJECT_ID('dbo.EmailOutboxMessages', 'U') IS NULL THEN 1 ELSE 0 END,
                    CASE WHEN OBJECT_ID('dbo.EmailCooldownReservations', 'U') IS NOT NULL THEN 1 ELSE 0 END,
                    (SELECT COUNT(*) FROM dbo.Stores WHERE Id = @Id);
                """;
            downCmd.Parameters.AddWithValue("@Id", sentinelStoreId);
            await using var r = await downCmd.ExecuteReaderAsync();
            Assert.True(await r.ReadAsync());
            Assert.Equal(1, r.GetInt32(0));
            Assert.Equal(1, r.GetInt32(1));
            Assert.Equal(1, r.GetInt32(2));
        }

        await using (var db = new RetailFlowDbContext(dbOptions))
        {
            await db.GetService<IMigrator>().MigrateAsync(target);
        }
    }

    private async Task<byte[]> GetSecurityStampHashAsync(WebApplicationFactory<Program> factory, Guid? storeId, Guid userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>().SetCurrent(
            storeId.HasValue ? IdentityLookupScope.ForStore(storeId.Value) : IdentityLookupScope.ForPlatform());
        var um = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        var user = await um.FindByIdAsync(userId.ToString());
        return SHA256.HashData(Encoding.UTF8.GetBytes(user!.SecurityStamp ?? string.Empty));
    }

    private sealed class TestHostEnv(string env) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = env;
        public string ApplicationName { get; set; } = "RetailFlow.Api.IntegrationTests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.NullFileProvider();
    }

    private sealed class SimpleQueueLoggerProvider(ConcurrentQueue<string> logs) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new SimpleLogger(logs);
        public void Dispose() { }
        private sealed class SimpleLogger(ConcurrentQueue<string> logs) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
                => logs.Enqueue(formatter(state, exception));
        }
    }

    [Fact]
    public async Task C4_EmailChangedAfterEnqueue_CancelsStaleDeliveryWithoutSendingToNewAddress()
    {
        var sender = new GatedEmailSender();
        sender.ReleaseSend.SetResult();
        await using var factory = CreateFactory(sender, new Dictionary<string, string?>
        {
            ["EmailOutbox:PollIntervalMilliseconds"] = "60000"
        });

        var oldEmail = $"f06-c4-old-{Guid.NewGuid():N}@retailflow.test";
        var newEmail = $"f06-c4-new-{Guid.NewGuid():N}@retailflow.test";
        var (storeId, slug, userId) = await SeedStoreAndUserAsync(factory, "f06c4", oldEmail);

        try
        {
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            using var resp = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/forgot-password", new ForgotPasswordCommand(oldEmail));
            Assert.Equal(HttpStatusCode.Accepted, resp.StatusCode);

            // Change user's email via ASP.NET Core Identity before worker processes the outbox job.
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
                    .SetCurrent(IdentityLookupScope.ForStore(storeId));
                var um = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
                var user = await um.FindByIdAsync(userId.ToString());
                Assert.NotNull(user);
                Assert.True((await um.SetEmailAsync(user!, newEmail)).Succeeded);
            }

            var processor = factory.Services.GetRequiredService<EmailOutboxProcessor>();
            await processor.ProcessDueBatchAsync(CancellationToken.None);

            Assert.Empty(sender.PasswordResets);

            await using var db = _fixture.CreateDbContext();
            var row = await db.EmailOutboxMessages.AsNoTracking().SingleAsync(m => m.UserId == userId);
            Assert.Equal(EmailOutboxStatus.Cancelled, row.Status);
            Assert.Equal("SecurityStampChanged", row.LastFailureCode);
        }
        finally
        {
            sender.ReleaseSend.TrySetResult();
            await CleanupAsync([storeId], [userId]);
        }
    }

    private sealed class Permanent550EmailSender : IRetailFlowEmailSender
    {
        public Task SendPasswordResetAsync(string toEmail, string resetLink, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("SMTP delivery failed.", new SmtpException(SmtpStatusCode.MailboxUnavailable));
        public Task SendEmailConfirmationAsync(string toEmail, string confirmationLink, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SendSecurityNotificationAsync(string toEmail, string subject, string message, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    [Fact]
    public async Task E4_PermanentSmtpStatus550_DeadLettersImmediatelyWithoutRetry()
    {
        var sender = new Permanent550EmailSender();
        await using var factory = CreateFactory(sender, new Dictionary<string, string?>
        {
            ["EmailOutbox:PollIntervalMilliseconds"] = "60000",
            ["EmailOutbox:MaxAttempts"] = "5"
        });

        var email = $"f06-e4-{Guid.NewGuid():N}@retailflow.test";
        var (storeId, _, userId) = await SeedStoreAndUserAsync(factory, "f06e4", email);
        var stamp = await GetSecurityStampHashAsync(factory, storeId, userId);
        var jobId = Guid.NewGuid();

        try
        {
            await using (var db = _fixture.CreateDbContext())
            {
                db.EmailOutboxMessages.Add(EmailOutboxMessage.CreatePending(
                    jobId, userId, storeId, EmailCooldownPurpose.PasswordReset, stamp, DateTimeOffset.UtcNow.AddSeconds(-5)));
                await db.SaveChangesAsync();
            }

            var processor = factory.Services.GetRequiredService<EmailOutboxProcessor>();
            await processor.ProcessDueBatchAsync(CancellationToken.None);

            await using (var db = _fixture.CreateDbContext())
            {
                var row = await db.EmailOutboxMessages.AsNoTracking().SingleAsync(m => m.Id == jobId);
                Assert.Equal(EmailOutboxStatus.DeadLettered, row.Status);
                Assert.Equal(1, row.AttemptCount);
                Assert.Equal("SmtpStatus_550", row.LastFailureCode);
                Assert.NotNull(row.DeadLetteredAtUtc);
            }
        }
        finally
        {
            await using (var db = _fixture.CreateDbContext())
            {
                await db.EmailOutboxMessages.Where(m => m.Id == jobId).ExecuteDeleteAsync();
            }
            await CleanupAsync([storeId], [userId]);
        }
    }

    [Fact]
    public async Task G2_MinimumResponseFloor_AppliesToInactiveActiveCooldownAndInfrastructureFailure()
    {
        var sender = new GatedEmailSender();
        await using var factory = CreateFactory(sender, new Dictionary<string, string?>
        {
            ["EmailOutbox:PollIntervalMilliseconds"] = "60000"
        });

        var activeEmail = $"f06-g2a-{Guid.NewGuid():N}@retailflow.test";
        var inactiveEmail = $"f06-g2i-{Guid.NewGuid():N}@retailflow.test";
        var (storeId, slug, userAId) = await SeedStoreAndUserAsync(factory, "f06g2", activeEmail);

        // Seed inactive user
        var userBId = Guid.NewGuid();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
                .SetCurrent(IdentityLookupScope.ForStore(storeId));
            var um = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
            var userB = new RetailFlowIdentityUser
            {
                Id = userBId,
                UserName = userBId.ToString("N"),
                Email = inactiveEmail,
                DisplayName = "Inactive G2",
                StoreId = storeId,
                IsActive = false,
                EmailConfirmed = true,
                CreatedAtUtc = DateTimeOffset.UtcNow,
                MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled
            };
            Assert.True((await um.CreateAsync(userB, "F06Passphrase!2026")).Succeeded);
        }

        try
        {
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            await client.PostAsJsonAsync($"/api/stores/{slug}/auth/forgot-password", new ForgotPasswordCommand(activeEmail));

            var swCooldown = Stopwatch.StartNew();
            using var rCooldown = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/forgot-password", new ForgotPasswordCommand(activeEmail));
            swCooldown.Stop();

            var swInactive = Stopwatch.StartNew();
            using var rInactive = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/forgot-password", new ForgotPasswordCommand(inactiveEmail));
            swInactive.Stop();

            Assert.Equal(HttpStatusCode.Accepted, rCooldown.StatusCode);
            Assert.Equal(HttpStatusCode.Accepted, rInactive.StatusCode);
            Assert.True(swCooldown.ElapsedMilliseconds >= 85, $"Cooldown floor was {swCooldown.ElapsedMilliseconds}ms");
            Assert.True(swInactive.ElapsedMilliseconds >= 85, $"Inactive floor was {swInactive.ElapsedMilliseconds}ms");

            // Real InfrastructureFailure path via failing IEmailCooldownStore
            await using var failFactory = CreateFactory(sender, new Dictionary<string, string?>
            {
                ["EmailOutbox:PollIntervalMilliseconds"] = "60000"
            }).WithWebHostBuilder(b => b.ConfigureServices(s =>
            {
                s.RemoveAll<IEmailCooldownStore>();
                s.AddScoped<IEmailCooldownStore, FailingEmailCooldownStore>();
            }));
            using var failClient = failFactory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            var swInfra = Stopwatch.StartNew();
            using var rInfra = await failClient.PostAsJsonAsync($"/api/stores/{slug}/auth/forgot-password", new ForgotPasswordCommand(activeEmail));
            swInfra.Stop();
            Assert.Equal(HttpStatusCode.Accepted, rInfra.StatusCode);
            Assert.True(swInfra.ElapsedMilliseconds >= 85, $"InfrastructureFailure floor was {swInfra.ElapsedMilliseconds}ms");
        }
        finally
        {
            sender.ReleaseSend.TrySetResult();
            await CleanupAsync([storeId], [userAId, userBId]);
        }
    }

    private sealed class FailingEmailCooldownStore : IEmailCooldownStore
    {
        public Task<EmailCooldownReservationOutcome> TryReserveAsync(Guid userId, string normalizedEmail, EmailCooldownPurpose purpose, CancellationToken cancellationToken) =>
            Task.FromResult(EmailCooldownReservationOutcome.InfrastructureFailure);
        public Task<EmailCooldownReservationOutcome> TryReserveAndEnqueueOutboxAsync(Guid userId, string normalizedEmail, Guid? storeId, EmailCooldownPurpose purpose, byte[] securityStampHash, CancellationToken cancellationToken) =>
            Task.FromResult(EmailCooldownReservationOutcome.InfrastructureFailure);
    }

    [Fact]
    public async Task D2_ParallelClaimBatch_TaskWhenAll_NeverClaimsSameJobTwice()
    {
        var sender = new GatedEmailSender();
        sender.ReleaseSend.SetResult();
        await using var factory1 = CreateFactory(sender, new Dictionary<string, string?> { ["EmailOutbox:PollIntervalMilliseconds"] = "60000" });
        await using var factory2 = CreateFactory(sender, new Dictionary<string, string?> { ["EmailOutbox:PollIntervalMilliseconds"] = "60000" });

        var email = $"f06-d2-{Guid.NewGuid():N}@retailflow.test";
        var (storeId, _, userId) = await SeedStoreAndUserAsync(factory1, "f06d2", email);
        var stamp = await GetSecurityStampHashAsync(factory1, storeId, userId);
        var p1 = factory1.Services.GetRequiredService<EmailOutboxProcessor>();
        var p2 = factory2.Services.GetRequiredService<EmailOutboxProcessor>();
        var jobId = Guid.NewGuid();

        try
        {
            await using (var db = _fixture.CreateDbContext())
            {
                db.EmailOutboxMessages.Add(EmailOutboxMessage.CreatePending(
                    jobId, userId, storeId, EmailCooldownPurpose.PasswordReset, stamp, DateTimeOffset.UtcNow.AddSeconds(-5)));
                await db.SaveChangesAsync();
            }

            var results = await Task.WhenAll(
                p1.ClaimBatchAsync(1, CancellationToken.None),
                p2.ClaimBatchAsync(1, CancellationToken.None));

            var totalClaimed = results.SelectMany(r => r).ToList();
            Assert.Single(totalClaimed);
            Assert.Equal(jobId, totalClaimed[0].Id);
        }
        finally
        {
            await using (var db = _fixture.CreateDbContext())
            {
                await db.EmailOutboxMessages.Where(m => m.Id == jobId).ExecuteDeleteAsync();
            }
            await CleanupAsync([storeId], [userId]);
        }
    }

    [Fact]
    public async Task FIX01_PreflightTransientFailures_AndExpiredLeaseMaxAttemptsCeiling()
    {
        var sender = new GatedEmailSender();
        sender.ReleaseSend.SetResult();
        await using var factory = CreateFactory(sender, new Dictionary<string, string?>
        {
            ["EmailOutbox:PollIntervalMilliseconds"] = "60000",
            ["EmailOutbox:MaxAttempts"] = "2",
            ["EmailOutbox:RetryDelaySeconds:0"] = "1"
        });

        var email = $"f06-fix01-{Guid.NewGuid():N}@retailflow.test";
        var (storeId, _, userId) = await SeedStoreAndUserAsync(factory, "fix01", email);
        var stamp = await GetSecurityStampHashAsync(factory, storeId, userId);
        var storeFailJob = Guid.NewGuid();
        var userFailJob = Guid.NewGuid();
        var exhaustedLeaseJob = Guid.NewGuid();

        try
        {
            // 1. Expired Processing row with AttemptCount == MaxAttempts (2) must be dead-lettered by ClaimBatchAsync, never reclaimed.
            await using (var db = _fixture.CreateDbContext())
            {
                db.EmailOutboxMessages.Add(EmailOutboxMessage.CreatePending(
                    exhaustedLeaseJob, userId, storeId, EmailCooldownPurpose.PasswordReset, stamp, DateTimeOffset.UtcNow.AddMinutes(-5)));
                await db.SaveChangesAsync();
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE dbo.EmailOutboxMessages
                    SET Status = {(byte)EmailOutboxStatus.Processing},
                        ClaimToken = {Guid.NewGuid()},
                        AttemptCount = 2,
                        LeaseExpiresAtUtc = DATEADD(SECOND, -10, CAST(TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00') AS datetimeoffset(3)))
                    WHERE Id = {exhaustedLeaseJob};
                    """);
            }

            var processor = factory.Services.GetRequiredService<EmailOutboxProcessor>();
            var reclaimed = await processor.ClaimBatchAsync(10, CancellationToken.None);
            Assert.Empty(reclaimed);

            await using (var db = _fixture.CreateDbContext())
            {
                var dead = await db.EmailOutboxMessages.AsNoTracking().SingleAsync(m => m.Id == exhaustedLeaseJob);
                Assert.Equal(EmailOutboxStatus.DeadLettered, dead.Status);
                Assert.NotNull(dead.DeadLetteredAtUtc);
            }

            // 2. Transient failure during Store lookup and User lookup -> retried, not unhandled, not labeled SmtpDeliveryFailed.
            var failStoreInterceptor = new FaultInjectingReaderInterceptor("FROM [Stores]");
            await using var storeFailFactory = CreateFactory(sender, new Dictionary<string, string?>
            {
                ["EmailOutbox:PollIntervalMilliseconds"] = "60000",
                ["EmailOutbox:MaxAttempts"] = "2",
                ["EmailOutbox:RetryDelaySeconds:0"] = "1"
            }).WithWebHostBuilder(b => b.ConfigureServices(s =>
            {
                s.RemoveAll<DbContextOptions<RetailFlowDbContext>>();
                s.AddDbContext<RetailFlowDbContext>(opt => opt.UseSqlServer(_fixture.ConnectionString).AddInterceptors(failStoreInterceptor));
            }));

            await using (var db = _fixture.CreateDbContext())
            {
                db.EmailOutboxMessages.Add(EmailOutboxMessage.CreatePending(
                    storeFailJob, userId, storeId, EmailCooldownPurpose.PasswordReset, stamp, DateTimeOffset.UtcNow.AddSeconds(-5)));
                await db.SaveChangesAsync();
            }

            var storeFailProcessor = storeFailFactory.Services.GetRequiredService<EmailOutboxProcessor>();
            await storeFailProcessor.ProcessDueBatchAsync(CancellationToken.None);

            await using (var db = _fixture.CreateDbContext())
            {
                var r = await db.EmailOutboxMessages.AsNoTracking().SingleAsync(m => m.Id == storeFailJob);
                Assert.Equal(EmailOutboxStatus.Pending, r.Status);
                Assert.Equal(1, r.AttemptCount);
                Assert.StartsWith("Preflight", r.LastFailureCode, StringComparison.Ordinal);

                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE dbo.EmailOutboxMessages SET NextAttemptAtUtc = DATEADD(SECOND, -1, CAST(TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00') AS datetimeoffset(3))) WHERE Id = {storeFailJob};");
            }

            await storeFailProcessor.ProcessDueBatchAsync(CancellationToken.None);
            await using (var db = _fixture.CreateDbContext())
            {
                var r = await db.EmailOutboxMessages.AsNoTracking().SingleAsync(m => m.Id == storeFailJob);
                Assert.Equal(EmailOutboxStatus.DeadLettered, r.Status);
                Assert.Equal(2, r.AttemptCount);
            }

            // 3. Transient failure during Identity User lookup -> retried, then dead-lettered at MaxAttempts.
            var failUserInterceptor = new FaultInjectingReaderInterceptor("FROM [AspNetUsers]");
            await using var userFailFactory = CreateFactory(sender, new Dictionary<string, string?>
            {
                ["EmailOutbox:PollIntervalMilliseconds"] = "60000",
                ["EmailOutbox:MaxAttempts"] = "2",
                ["EmailOutbox:RetryDelaySeconds:0"] = "1"
            }).WithWebHostBuilder(b => b.ConfigureServices(s =>
            {
                s.RemoveAll<DbContextOptions<RetailFlowDbContext>>();
                s.AddDbContext<RetailFlowDbContext>(opt => opt.UseSqlServer(_fixture.ConnectionString).AddInterceptors(failUserInterceptor));
            }));

            await using (var db = _fixture.CreateDbContext())
            {
                db.EmailOutboxMessages.Add(EmailOutboxMessage.CreatePending(
                    userFailJob, userId, storeId, EmailCooldownPurpose.PasswordReset, stamp, DateTimeOffset.UtcNow.AddSeconds(-5)));
                await db.SaveChangesAsync();
            }

            var userFailProcessor = userFailFactory.Services.GetRequiredService<EmailOutboxProcessor>();
            await userFailProcessor.ProcessDueBatchAsync(CancellationToken.None);

            await using (var db = _fixture.CreateDbContext())
            {
                var r = await db.EmailOutboxMessages.AsNoTracking().SingleAsync(m => m.Id == userFailJob);
                Assert.Equal(EmailOutboxStatus.Pending, r.Status);
                Assert.Equal(1, r.AttemptCount);
                Assert.StartsWith("Preflight", r.LastFailureCode, StringComparison.Ordinal);
            }
        }
        finally
        {
            await using (var db = _fixture.CreateDbContext())
            {
                await db.EmailOutboxMessages.Where(m => m.Id == storeFailJob || m.Id == userFailJob || m.Id == exhaustedLeaseJob).ExecuteDeleteAsync();
            }
            await CleanupAsync([storeId], [userId]);
        }
    }

    private sealed class FaultInjectingReaderInterceptor(string commandSubstring)
        : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
    {
        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
            System.Data.Common.DbCommand command,
            Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains(commandSubstring, StringComparison.Ordinal))
            {
                throw new TimeoutException($"Simulated transient DB failure on {commandSubstring}.");
            }
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    [Theory]
    [InlineData("0")]
    [InlineData("99")]
    [InlineData("5001")]
    public void FIX05_ProductionMinimumResponseFloor_RejectsBelow100OrAbove5000(string invalidMs)
    {
        var sender = new GatedEmailSender();
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(Environments.Production);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["Email:Mode"] = "Noop",
                        ["Email:RequireConfiguredInProduction"] = "false",
                        ["EmailOutbox:MinimumResponseMilliseconds"] = invalidMs
                    };
                    TestPortalOriginsHelper.ApplyDefaultPortalOrigins(values);
                    TestDataProtectionCertHelper.ApplyTestCertificate(values);
                    TestRedisConfigurationHelper.ApplyTestRedisConfig(values);
                    config.AddInMemoryCollection(values);
                });
                builder.ConfigureServices(s =>
                {
                    s.RemoveAll<IRetailFlowEmailSender>();
                    s.AddSingleton<IRetailFlowEmailSender>(sender);
                });
            });

        Assert.Throws<Microsoft.Extensions.Options.OptionsValidationException>(() => factory.CreateClient());
    }

    [Fact]
    public void FIX05_ValidatorBounds_Enforces100To5000InProduction_Allows0To5000InDevelopment()
    {
        var emailOpts = Microsoft.Extensions.Options.Options.Create(new EmailSettings { TimeoutSeconds = 15 });
        var prodValidator = new EmailOutboxOptionsValidator(emailOpts, isDevelopment: false);
        var devValidator = new EmailOutboxOptionsValidator(emailOpts, isDevelopment: true);

        Assert.True(prodValidator.Validate(null, new EmailOutboxOptions { MinimumResponseMilliseconds = 0 }).Failed);
        Assert.True(prodValidator.Validate(null, new EmailOutboxOptions { MinimumResponseMilliseconds = 99 }).Failed);
        Assert.True(prodValidator.Validate(null, new EmailOutboxOptions { MinimumResponseMilliseconds = 100 }).Succeeded);
        Assert.True(prodValidator.Validate(null, new EmailOutboxOptions { MinimumResponseMilliseconds = 5000 }).Succeeded);
        Assert.True(prodValidator.Validate(null, new EmailOutboxOptions { MinimumResponseMilliseconds = 5001 }).Failed);

        Assert.True(devValidator.Validate(null, new EmailOutboxOptions { MinimumResponseMilliseconds = 0 }).Succeeded);
        Assert.True(devValidator.Validate(null, new EmailOutboxOptions { MinimumResponseMilliseconds = 5000 }).Succeeded);
        Assert.True(devValidator.Validate(null, new EmailOutboxOptions { MinimumResponseMilliseconds = 5001 }).Failed);
    }
}
