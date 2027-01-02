using RetailFlow.Api.IntegrationTests.Helpers;
using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Net;
using System.Net.Http.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using RetailFlow.Api.Hosting;
using RetailFlow.Application.Identity;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// WP-SEC01-C: SQL-backed per-account and per-recipient email cooldown protection tests.
/// </summary>
public sealed class EmailCooldownProtectionTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public EmailCooldownProtectionTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private sealed class MutableTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset _now = initialUtc;
        public void SetUtcNow(DateTimeOffset value) => _now = value;
        public override DateTimeOffset GetUtcNow() => _now;
    }

    private sealed class CapturingEmailSender : IRetailFlowEmailSender
    {
        public bool ThrowOnSend { get; set; }
        public int InvocationCount => _invocationCount;
        private int _invocationCount;

        public ConcurrentQueue<(string To, string Link)> PasswordResets { get; } = new();
        public ConcurrentQueue<(string To, string Link)> EmailConfirmations { get; } = new();
        public ConcurrentQueue<(string To, string Subject)> SecurityNotifications { get; } = new();

        public Task SendPasswordResetAsync(string toEmail, string resetLink, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _invocationCount);
            if (ThrowOnSend)
            {
                throw new InvalidOperationException("Simulated SMTP transport failure.");
            }

            PasswordResets.Enqueue((toEmail, resetLink));
            return Task.CompletedTask;
        }

        public Task SendEmailConfirmationAsync(string toEmail, string confirmationLink, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _invocationCount);
            if (ThrowOnSend)
            {
                throw new InvalidOperationException("Simulated SMTP transport failure.");
            }

            EmailConfirmations.Enqueue((toEmail, confirmationLink));
            return Task.CompletedTask;
        }

        public Task SendSecurityNotificationAsync(string toEmail, string subject, string message, CancellationToken cancellationToken)
        {
            SecurityNotifications.Enqueue((toEmail, subject));
            return Task.CompletedTask;
        }
    }

    private WebApplicationFactory<Program> CreateFactory(
        CapturingEmailSender sender,
        TimeProvider? timeProvider = null,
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
                        ["EmailOutbox:PollIntervalMilliseconds"] = "50",
                        ["EmailOutbox:MinimumResponseMilliseconds"] = "0"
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
                    services.AddSingleton<IRetailFlowEmailSender>(sender);
                    if (timeProvider is not null)
                    {
                        services.RemoveAll<TimeProvider>();
                        services.AddSingleton(timeProvider);
                    }
                });
            });
    }

    private async Task<(Guid StoreId, string Slug, Guid UserId)> SeedStoreAndUserAsync(
        WebApplicationFactory<Program> factory,
        string prefix,
        string email,
        bool emailConfirmed = false)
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
            DisplayName = "Cooldown User",
            StoreId = store.Id,
            IsActive = true,
            EmailConfirmed = emailConfirmed,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled
        };
        Assert.True((await um.CreateAsync(user, "CooldownPassphrase!2026")).Succeeded);
        Assert.True((await um.AddToRoleAsync(user, IdentityRoleNames.Customer)).Succeeded);

        return (store.Id, store.Slug, userId);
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

    private static async Task WaitForConditionAsync(Func<bool> condition, int timeoutMs = 5000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(25);
        }

        Assert.True(condition(), $"Condition was not satisfied within {timeoutMs}ms.");
    }

    [Fact]
    public async Task RED01_SameAccountRepeatedPasswordReset_SendsOnceAndKeeps202()
    {
        var sender = new CapturingEmailSender();
        var tp = new MutableTimeProvider(DateTimeOffset.Parse("2026-11-29T12:00:00Z"));
        await using var factory = CreateFactory(sender, tp);
        var email = $"red01-{Guid.NewGuid():N}@retailflow.test";
        var (storeId, slug, userId) = await SeedStoreAndUserAsync(factory, "red01", email);

        try
        {
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            using var r1 = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/forgot-password", new ForgotPasswordCommand(email));
            using var r2 = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/forgot-password", new ForgotPasswordCommand(email));

            Assert.Equal(HttpStatusCode.Accepted, r1.StatusCode);
            Assert.Equal(HttpStatusCode.Accepted, r2.StatusCode);
            await WaitForConditionAsync(() => sender.PasswordResets.Count == 1);
            await Task.Delay(150);
            Assert.Single(sender.PasswordResets);
        }
        finally
        {
            await CleanupAsync([storeId], [userId]);
        }
    }

    [Fact]
    public async Task RED02_SameRecipientAcrossStores_SendsOnceAndKeeps202()
    {
        var sender = new CapturingEmailSender();
        var tp = new MutableTimeProvider(DateTimeOffset.Parse("2026-11-29T12:00:00Z"));
        await using var factory = CreateFactory(sender, tp);
        var sharedEmail = $"red02-{Guid.NewGuid():N}@retailflow.test";
        var (storeA, slugA, userA) = await SeedStoreAndUserAsync(factory, "red02a", sharedEmail);
        var (storeB, slugB, userB) = await SeedStoreAndUserAsync(factory, "red02b", sharedEmail.ToUpperInvariant());

        try
        {
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            using var r1 = await client.PostAsJsonAsync($"/api/stores/{slugA}/auth/forgot-password", new ForgotPasswordCommand(sharedEmail));
            using var r2 = await client.PostAsJsonAsync($"/api/stores/{slugB}/auth/forgot-password", new ForgotPasswordCommand(sharedEmail));

            Assert.Equal(HttpStatusCode.Accepted, r1.StatusCode);
            Assert.Equal(HttpStatusCode.Accepted, r2.StatusCode);
            await WaitForConditionAsync(() => sender.PasswordResets.Count == 1);
            await Task.Delay(150);
            Assert.Single(sender.PasswordResets);
        }
        finally
        {
            await CleanupAsync([storeA, storeB], [userA, userB]);
        }
    }

    [Fact]
    public async Task RED03_PurposeSeparation_PasswordResetAndEmailConfirmationHaveIndependentBuckets()
    {
        var sender = new CapturingEmailSender();
        var tp = new MutableTimeProvider(DateTimeOffset.Parse("2026-11-29T12:00:00Z"));
        await using var factory = CreateFactory(sender, tp);
        var email = $"red03-{Guid.NewGuid():N}@retailflow.test";
        var (storeId, slug, userId) = await SeedStoreAndUserAsync(factory, "red03", email, emailConfirmed: false);

        try
        {
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            using var pr1 = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/forgot-password", new ForgotPasswordCommand(email));
            using var ec1 = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/resend-confirmation", new ResendConfirmationCommand(email));
            using var pr2 = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/forgot-password", new ForgotPasswordCommand(email));
            using var ec2 = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/resend-confirmation", new ResendConfirmationCommand(email));

            Assert.Equal(HttpStatusCode.Accepted, pr1.StatusCode);
            Assert.Equal(HttpStatusCode.Accepted, ec1.StatusCode);
            Assert.Equal(HttpStatusCode.Accepted, pr2.StatusCode);
            Assert.Equal(HttpStatusCode.Accepted, ec2.StatusCode);
            await WaitForConditionAsync(() => sender.PasswordResets.Count == 1 && sender.EmailConfirmations.Count == 1);
            await Task.Delay(150);
            Assert.Single(sender.PasswordResets);
            Assert.Single(sender.EmailConfirmations);
        }
        finally
        {
            await CleanupAsync([storeId], [userId]);
        }
    }

    [Fact]
    public async Task RED04_ConcurrentPasswordResetRequests_SendExactlyOnce()
    {
        var sender = new CapturingEmailSender();
        var tp = new MutableTimeProvider(DateTimeOffset.Parse("2026-11-29T12:00:00Z"));
        await using var factory = CreateFactory(sender, tp);
        var email = $"red04-{Guid.NewGuid():N}@retailflow.test";
        var (storeId, slug, userId) = await SeedStoreAndUserAsync(factory, "red04", email);

        try
        {
            var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var tasks = Enumerable.Range(0, 10).Select(async _ =>
            {
                using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
                await barrier.Task;
                using var resp = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/forgot-password", new ForgotPasswordCommand(email));
                return resp.StatusCode;
            }).ToArray();

            barrier.SetResult();
            var statuses = await Task.WhenAll(tasks);

            Assert.All(statuses, s => Assert.Equal(HttpStatusCode.Accepted, s));
            await WaitForConditionAsync(() => sender.PasswordResets.Count == 1);
            await Task.Delay(150);
            Assert.Single(sender.PasswordResets);
        }
        finally
        {
            await CleanupAsync([storeId], [userId]);
        }
    }

    [Fact]
    public async Task RED05_SmtpFailure_KeepsReservationAndThrottlesImmediateRetry()
    {
        var sender = new CapturingEmailSender { ThrowOnSend = true };
        var tp = new MutableTimeProvider(DateTimeOffset.Parse("2026-11-29T12:00:00Z"));
        await using var factory = CreateFactory(sender, tp);
        var email = $"red05-{Guid.NewGuid():N}@retailflow.test";
        var (storeId, slug, userId) = await SeedStoreAndUserAsync(factory, "red05", email);

        try
        {
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            using var r1 = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/forgot-password", new ForgotPasswordCommand(email));
            await WaitForConditionAsync(() => sender.InvocationCount == 1);
            sender.ThrowOnSend = false;
            using var r2 = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/forgot-password", new ForgotPasswordCommand(email));

            Assert.Equal(HttpStatusCode.Accepted, r1.StatusCode);
            Assert.Equal(HttpStatusCode.Accepted, r2.StatusCode);
            await Task.Delay(150);
            Assert.Equal(1, sender.InvocationCount);
            Assert.Empty(sender.PasswordResets);
        }
        finally
        {
            await CleanupAsync([storeId], [userId]);
        }
    }

    [Fact]
    public async Task DB01_AtomicRollback_WhenRecipientActive_AccountBucketNotCommitted()
    {
        var sender = new CapturingEmailSender();
        var tp = new MutableTimeProvider(DateTimeOffset.Parse("2026-11-29T12:00:00Z"));
        await using var factory = CreateFactory(sender, tp);
        var sharedEmail = $"db01-{Guid.NewGuid():N}@retailflow.test";
        var normalizedEmail = sharedEmail.ToUpperInvariant();
        var userA = Guid.NewGuid();
        var userB = Guid.NewGuid();

        using var scope = factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IEmailCooldownStore>();
        var fp = scope.ServiceProvider.GetRequiredService<EmailCooldownFingerprintService>();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

        var userAAccountHash = fp.ComputeAccountKeyHash(userA);
        var userBAccountHash = fp.ComputeAccountKeyHash(userB);
        var recipientHash = fp.ComputeRecipientKeyHash(normalizedEmail);

        try
        {
            var first = await store.TryReserveAsync(userA, normalizedEmail, EmailCooldownPurpose.PasswordReset, CancellationToken.None);
            Assert.Equal(EmailCooldownReservationOutcome.Reserved, first);

            var second = await store.TryReserveAsync(userB, normalizedEmail, EmailCooldownPurpose.PasswordReset, CancellationToken.None);
            Assert.Equal(EmailCooldownReservationOutcome.RejectedByRecipientCooldown, second);

            var userBAccountRowExists = await db.EmailCooldownReservations.AsNoTracking().AnyAsync(
                x => x.Scope == EmailCooldownScope.Account
                     && x.Purpose == EmailCooldownPurpose.PasswordReset
                     && x.KeyHash == userBAccountHash);

            Assert.False(userBAccountRowExists);

            // Confirm userB can still reserve using a different email immediately.
            var otherEmail = $"db01-other-{Guid.NewGuid():N}@retailflow.test".ToUpperInvariant();
            var otherRecipientHash = fp.ComputeRecipientKeyHash(otherEmail);
            try
            {
                var third = await store.TryReserveAsync(userB, otherEmail, EmailCooldownPurpose.PasswordReset, CancellationToken.None);
                Assert.Equal(EmailCooldownReservationOutcome.Reserved, third);
            }
            finally
            {
                await db.EmailCooldownReservations
                    .Where(x => x.KeyHash == otherRecipientHash)
                    .ExecuteDeleteAsync();
            }
        }
        finally
        {
            await db.EmailCooldownReservations
                .Where(x => x.KeyHash == userAAccountHash || x.KeyHash == userBAccountHash || x.KeyHash == recipientHash)
                .ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task DB02_IndependentPurposes_PasswordResetDoesNotBlockEmailConfirmation()
    {
        var sender = new CapturingEmailSender();
        var tp = new MutableTimeProvider(DateTimeOffset.Parse("2026-11-29T12:00:00Z"));
        await using var factory = CreateFactory(sender, tp);
        var email = $"db02-{Guid.NewGuid():N}@retailflow.test".ToUpperInvariant();
        var userId = Guid.NewGuid();

        using var scope = factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IEmailCooldownStore>();
        var fp = scope.ServiceProvider.GetRequiredService<EmailCooldownFingerprintService>();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

        var accountHash = fp.ComputeAccountKeyHash(userId);
        var recipientHash = fp.ComputeRecipientKeyHash(email);

        try
        {
            var pr1 = await store.TryReserveAsync(userId, email, EmailCooldownPurpose.PasswordReset, CancellationToken.None);
            var ec1 = await store.TryReserveAsync(userId, email, EmailCooldownPurpose.EmailConfirmation, CancellationToken.None);
            var pr2 = await store.TryReserveAsync(userId, email, EmailCooldownPurpose.PasswordReset, CancellationToken.None);

            Assert.Equal(EmailCooldownReservationOutcome.Reserved, pr1);
            Assert.Equal(EmailCooldownReservationOutcome.Reserved, ec1);
            Assert.Equal(EmailCooldownReservationOutcome.RejectedByAccountCooldown, pr2);
        }
        finally
        {
            await db.EmailCooldownReservations
                .Where(x => x.KeyHash == accountHash || x.KeyHash == recipientHash)
                .ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task DB03_CrossStoreAndPlatform_SameNormalizedEmailSharesRecipientCooldown()
    {
        var sender = new CapturingEmailSender();
        var tp = new MutableTimeProvider(DateTimeOffset.Parse("2026-11-29T12:00:00Z"));
        await using var factory = CreateFactory(sender, tp);
        var sharedEmailLower = $"db03-{Guid.NewGuid():N}@retailflow.test";
        var sharedEmailUpper = sharedEmailLower.ToUpperInvariant();
        var (store1Id, slug1, user1Id) = await SeedStoreAndUserAsync(factory, "db03a", sharedEmailLower);
        var (store2Id, slug2, user2Id) = await SeedStoreAndUserAsync(factory, "db03b", sharedEmailUpper);
        var platformAdminId = await SeedPlatformAdminAsync(factory, $"  {sharedEmailUpper}  ");

        try
        {
            using var scope = factory.Services.CreateScope();
            var fp = scope.ServiceProvider.GetRequiredService<EmailCooldownFingerprintService>();
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            Assert.Equal(
                fp.ComputeRecipientKeyHash(sharedEmailLower),
                fp.ComputeRecipientKeyHash($"  {sharedEmailUpper}  "));

            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            using var r1 = await client.PostAsJsonAsync($"/api/stores/{slug1}/auth/forgot-password", new ForgotPasswordCommand(sharedEmailLower));
            using var rPlatform = await client.PostAsJsonAsync("/api/platform/auth/forgot-password", new ForgotPasswordCommand(sharedEmailUpper));
            using var r2 = await client.PostAsJsonAsync($"/api/stores/{slug2}/auth/forgot-password", new ForgotPasswordCommand($"  {sharedEmailLower}  "));

            Assert.Equal(HttpStatusCode.Accepted, r1.StatusCode);
            Assert.Equal(HttpStatusCode.Accepted, rPlatform.StatusCode);
            Assert.Equal(HttpStatusCode.Accepted, r2.StatusCode);
            await WaitForConditionAsync(() => sender.PasswordResets.Count == 1);
            await Task.Delay(150);
            Assert.Single(sender.PasswordResets);

            // Store A account was reserved; PlatformAdmin and Store B accounts remained untouched because Recipient rejected them.
            var user1AccountHash = fp.ComputeAccountKeyHash(user1Id);
            var platformAccountHash = fp.ComputeAccountKeyHash(platformAdminId);
            var user2AccountHash = fp.ComputeAccountKeyHash(user2Id);
            var recipientHash = fp.ComputeRecipientKeyHash(sharedEmailLower);

            Assert.True(await db.EmailCooldownReservations.AsNoTracking().AnyAsync(
                x => x.Scope == EmailCooldownScope.Account && x.Purpose == EmailCooldownPurpose.PasswordReset && x.KeyHash == user1AccountHash));
            Assert.False(await db.EmailCooldownReservations.AsNoTracking().AnyAsync(
                x => x.Scope == EmailCooldownScope.Account && x.Purpose == EmailCooldownPurpose.PasswordReset && x.KeyHash == platformAccountHash));
            Assert.False(await db.EmailCooldownReservations.AsNoTracking().AnyAsync(
                x => x.Scope == EmailCooldownScope.Account && x.Purpose == EmailCooldownPurpose.PasswordReset && x.KeyHash == user2AccountHash));
            Assert.True(await db.EmailCooldownReservations.AsNoTracking().AnyAsync(
                x => x.Scope == EmailCooldownScope.Recipient && x.Purpose == EmailCooldownPurpose.PasswordReset && x.KeyHash == recipientHash));

            await db.EmailCooldownReservations
                .Where(x => x.KeyHash == user1AccountHash || x.KeyHash == recipientHash)
                .ExecuteDeleteAsync();
        }
        finally
        {
            await CleanupAsync([store1Id, store2Id], [user1Id, platformAdminId, user2Id]);
        }
    }

    private static async Task<Guid> SeedPlatformAdminAsync(WebApplicationFactory<Program> factory, string email)
    {
        var adminId = Guid.NewGuid();
        await using var scope = factory.Services.CreateAsyncScope();
        var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
        scopeAccessor.SetCurrent(IdentityLookupScope.ForSystemProvisioning());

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
            Email = email.Trim(),
            DisplayName = "Cooldown PlatformAdmin",
            StoreId = null,
            IdentityCategory = IdentityCategory.PlatformAdmin,
            IsActive = true,
            EmailConfirmed = true,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled
        };
        Assert.True((await um.CreateAsync(admin, "CooldownAdminPass!2026")).Succeeded);
        Assert.True((await um.AddToRoleAsync(admin, IdentityRoleNames.PlatformAdmin)).Succeeded);
        return adminId;
    }

    [Fact]
    public async Task DB04_AppLockSerialization_ConcurrentScopesDoNotDeadlockOrDoubleReserve()
    {
        var sender = new CapturingEmailSender();
        var tp = new MutableTimeProvider(DateTimeOffset.Parse("2026-11-29T12:00:00Z"));
        await using var factory = CreateFactory(sender, tp);
        var email = $"db04-{Guid.NewGuid():N}@retailflow.test".ToUpperInvariant();
        var userA = Guid.NewGuid();
        var userB = Guid.NewGuid();

        using var cleanupScope = factory.Services.CreateScope();
        var fp = cleanupScope.ServiceProvider.GetRequiredService<EmailCooldownFingerprintService>();
        var db = cleanupScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        var hashA = fp.ComputeAccountKeyHash(userA);
        var hashB = fp.ComputeAccountKeyHash(userB);
        var hashR = fp.ComputeRecipientKeyHash(email);

        try
        {
            var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var scopeFactory = factory.Services.GetRequiredService<IServiceScopeFactory>();

            var tasks = Enumerable.Range(0, 8).Select(async i =>
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var store = scope.ServiceProvider.GetRequiredService<IEmailCooldownStore>();
                await barrier.Task;
                var uid = (i % 2 == 0) ? userA : userB;
                return await store.TryReserveAsync(uid, email, EmailCooldownPurpose.PasswordReset, CancellationToken.None);
            }).ToArray();

            barrier.SetResult();
            var outcomes = await Task.WhenAll(tasks);

            Assert.Equal(1, outcomes.Count(o => o == EmailCooldownReservationOutcome.Reserved));
            Assert.DoesNotContain(EmailCooldownReservationOutcome.InfrastructureFailure, outcomes);
        }
        finally
        {
            await db.EmailCooldownReservations
                .Where(x => x.KeyHash == hashA || x.KeyHash == hashB || x.KeyHash == hashR)
                .ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task DB05_AppLockTimeout_FailsClosedWithInfrastructureFailureAndNoEmail()
    {
        var sender = new CapturingEmailSender();
        var tp = new MutableTimeProvider(DateTimeOffset.Parse("2026-11-29T12:00:00Z"));
        await using var factory = CreateFactory(sender, tp);
        var email = $"db05-{Guid.NewGuid():N}@retailflow.test";
        var (storeId, slug, userId) = await SeedStoreAndUserAsync(factory, "db05", email);

        using var scope = factory.Services.CreateScope();
        var fp = scope.ServiceProvider.GetRequiredService<EmailCooldownFingerprintService>();
        var recipientHash = fp.ComputeRecipientKeyHash(email);
        var lockResource = EmailCooldownFingerprintService.BuildAppLockResourceName(
            EmailCooldownPurpose.PasswordReset,
            EmailCooldownScope.Recipient,
            recipientHash);

        try
        {
            await using var blockingConn = new SqlConnection(_fixture.ConnectionString);
            await blockingConn.OpenAsync();
            await using var blockingTx = await blockingConn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await using (var lockCmd = blockingConn.CreateCommand())
            {
                lockCmd.Transaction = (SqlTransaction)blockingTx;
                lockCmd.CommandText = "EXEC sys.sp_getapplock @Resource = @res, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @DbPrincipal = 'public', @LockTimeout = 5000;";
                lockCmd.Parameters.Add(new SqlParameter("@res", SqlDbType.NVarChar, 255) { Value = lockResource });
                await lockCmd.ExecuteNonQueryAsync();
            }

            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            using var resp = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/forgot-password", new ForgotPasswordCommand(email));

            Assert.Equal(HttpStatusCode.Accepted, resp.StatusCode);
            Assert.Empty(sender.PasswordResets);

            await blockingTx.RollbackAsync();
        }
        finally
        {
            await CleanupAsync([storeId], [userId]);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-base64!!!")]
    [InlineData("AQID")] // 3 bytes instead of 64
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")] // 32 bytes instead of 64
    public async Task OPT01_NonDevelopment_MissingOrInvalidFingerprintKey_ThrowsOptionsValidationException(string? invalidKey)
    {
        var sender = new CapturingEmailSender();
        await using var factory = new WebApplicationFactory<Program>()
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
                        ["EmailCooldown:FingerprintKeyBase64"] = invalidKey
                    };
                    TestPortalOriginsHelper.ApplyDefaultPortalOrigins(values);
                    TestDataProtectionCertHelper.ApplyTestCertificate(values);
                    TestRedisConfigurationHelper.ApplyTestRedisConfig(values);
                    config.AddInMemoryCollection(values);
                });
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<IRetailFlowEmailSender>();
                    services.AddSingleton<IRetailFlowEmailSender>(sender);
                });
            });

        Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
    }

    [Fact]
    public void OPT02_InvalidPolicyDurationsOrCleanupSettings_FailValidation()
    {
        var validKey = Convert.ToBase64String(new byte[64]);
        var validator = new EmailCooldownOptionsValidator(isDevelopment: false);

        var defaults = new EmailCooldownOptions { FingerprintKeyBase64 = validKey };
        Assert.True(validator.Validate(null, defaults).Succeeded);
        Assert.Equal(60, defaults.PasswordReset.PerAccountSeconds);
        Assert.Equal(60, defaults.PasswordReset.PerRecipientSeconds);
        Assert.Equal(60, defaults.EmailConfirmation.PerAccountSeconds);
        Assert.Equal(60, defaults.EmailConfirmation.PerRecipientSeconds);
        Assert.Equal(500, defaults.CleanupBatchSize);
        Assert.Equal(10, defaults.MaxCleanupBatchesPerSweep);

        var maxBounds = new EmailCooldownOptions
        {
            FingerprintKeyBase64 = validKey,
            CleanupBatchSize = EmailCooldownOptions.MaximumCleanupBatchSize,
            MaxCleanupBatchesPerSweep = EmailCooldownOptions.MaximumCleanupBatchesPerSweep,
            PasswordReset = new EmailCooldownPolicyOptions
            {
                PerAccountSeconds = EmailCooldownOptions.MaximumCooldownSeconds,
                PerRecipientSeconds = EmailCooldownOptions.MaximumCooldownSeconds
            },
            EmailConfirmation = new EmailCooldownPolicyOptions
            {
                PerAccountSeconds = EmailCooldownOptions.MaximumCooldownSeconds,
                PerRecipientSeconds = EmailCooldownOptions.MaximumCooldownSeconds
            }
        };
        Assert.True(validator.Validate(null, maxBounds).Succeeded);

        Assert.True(validator.Validate(null, new EmailCooldownOptions { FingerprintKeyBase64 = validKey, CleanupBatchSize = 0 }).Failed);
        Assert.True(validator.Validate(null, new EmailCooldownOptions { FingerprintKeyBase64 = validKey, CleanupBatchSize = -1 }).Failed);
        Assert.True(validator.Validate(null, new EmailCooldownOptions { FingerprintKeyBase64 = validKey, CleanupBatchSize = 501 }).Failed);

        Assert.True(validator.Validate(null, new EmailCooldownOptions { FingerprintKeyBase64 = validKey, MaxCleanupBatchesPerSweep = 0 }).Failed);
        Assert.True(validator.Validate(null, new EmailCooldownOptions { FingerprintKeyBase64 = validKey, MaxCleanupBatchesPerSweep = 11 }).Failed);

        Assert.True(validator.Validate(null, new EmailCooldownOptions
        {
            FingerprintKeyBase64 = validKey,
            PasswordReset = new EmailCooldownPolicyOptions { PerAccountSeconds = 0, PerRecipientSeconds = 60 }
        }).Failed);
        Assert.True(validator.Validate(null, new EmailCooldownOptions
        {
            FingerprintKeyBase64 = validKey,
            PasswordReset = new EmailCooldownPolicyOptions { PerAccountSeconds = 1801, PerRecipientSeconds = 60 }
        }).Failed);
        Assert.True(validator.Validate(null, new EmailCooldownOptions
        {
            FingerprintKeyBase64 = validKey,
            EmailConfirmation = new EmailCooldownPolicyOptions { PerAccountSeconds = 60, PerRecipientSeconds = 0 }
        }).Failed);
        Assert.True(validator.Validate(null, new EmailCooldownOptions
        {
            FingerprintKeyBase64 = validKey,
            EmailConfirmation = new EmailCooldownPolicyOptions { PerAccountSeconds = 60, PerRecipientSeconds = 1801 }
        }).Failed);
    }

    [Theory]
    [InlineData("EmailCooldown:PasswordReset:PerAccountSeconds", "1801")]
    [InlineData("EmailCooldown:CleanupBatchSize", "501")]
    [InlineData("EmailCooldown:MaxCleanupBatchesPerSweep", "11")]
    public async Task OPT03_NonDevelopment_OutOfRangeConfig_FailsStartupValidateOnStart(string key, string value)
    {
        var sender = new CapturingEmailSender();
        await using var factory = new WebApplicationFactory<Program>()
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
                        [key] = value
                    };
                    TestPortalOriginsHelper.ApplyDefaultPortalOrigins(values);
                    TestDataProtectionCertHelper.ApplyTestCertificate(values);
                    TestRedisConfigurationHelper.ApplyTestRedisConfig(values);
                    config.AddInMemoryCollection(values);
                });
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<IRetailFlowEmailSender>();
                    services.AddSingleton<IRetailFlowEmailSender>(sender);
                });
            });

        Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
    }

    [Fact]
    public async Task CLEANUP01_MaintenanceBackgroundService_DeletesOnlyExpiredRowsBySqlUtcNow()
    {
        var sender = new CapturingEmailSender();
        var tp = new MutableTimeProvider(DateTimeOffset.Parse("2026-11-29T12:00:00Z"));
        await using var factory = CreateFactory(sender, tp);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

        var expiredHash = Enumerable.Repeat((byte)0xA1, 32).ToArray();
        var activeHash = Enumerable.Repeat((byte)0xA2, 32).ToArray();
        var sqlNow = DateTimeOffset.UtcNow;

        try
        {
            db.EmailCooldownReservations.AddRange(
                EmailCooldownReservation.Create(
                    EmailCooldownScope.Account,
                    EmailCooldownPurpose.PasswordReset,
                    expiredHash,
                    sqlNow.AddMinutes(-2)),
                EmailCooldownReservation.Create(
                    EmailCooldownScope.Account,
                    EmailCooldownPurpose.PasswordReset,
                    activeHash,
                    sqlNow.AddMinutes(5)));
            await db.SaveChangesAsync();

            var options = new EmailCooldownOptions { CleanupBatchSize = 500, MaxCleanupBatchesPerSweep = 10 };
            var deleted = await MaintenanceBackgroundService.DeleteExpiredEmailCooldownReservationsAsync(db, options, CancellationToken.None);

            Assert.Equal(1, deleted);
            Assert.False(await db.EmailCooldownReservations.AsNoTracking().AnyAsync(x => x.KeyHash == expiredHash));
            Assert.True(await db.EmailCooldownReservations.AsNoTracking().AnyAsync(x => x.KeyHash == activeHash));
        }
        finally
        {
            await db.EmailCooldownReservations
                .Where(x => x.KeyHash == expiredHash || x.KeyHash == activeHash)
                .ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task CLEANUP02_MaintenanceBackgroundService_RespectsBatchSizeAndMaxSweepLimit()
    {
        var sender = new CapturingEmailSender();
        var tp = new MutableTimeProvider(DateTimeOffset.Parse("2026-11-29T12:00:00Z"));
        await using var factory = CreateFactory(sender, tp);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        var sqlNow = DateTimeOffset.UtcNow;

        var hashes = Enumerable.Range(0, 5).Select(i =>
        {
            var bytes = new byte[32];
            bytes[0] = 0xB0;
            bytes[31] = (byte)i;
            return bytes;
        }).ToArray();

        try
        {
            foreach (var h in hashes)
            {
                db.EmailCooldownReservations.Add(EmailCooldownReservation.Create(
                    EmailCooldownScope.Recipient,
                    EmailCooldownPurpose.EmailConfirmation,
                    h,
                    sqlNow.AddMinutes(-5)));
            }
            await db.SaveChangesAsync();

            var options = new EmailCooldownOptions { CleanupBatchSize = 2, MaxCleanupBatchesPerSweep = 2 };
            var firstSweep = await MaintenanceBackgroundService.DeleteExpiredEmailCooldownReservationsAsync(db, options, CancellationToken.None);
            Assert.Equal(4, firstSweep);

            var secondSweep = await MaintenanceBackgroundService.DeleteExpiredEmailCooldownReservationsAsync(db, options, CancellationToken.None);
            Assert.Equal(1, secondSweep);
        }
        finally
        {
            await db.EmailCooldownReservations
                .Where(x => hashes.Contains(x.KeyHash))
                .ExecuteDeleteAsync();
        }
    }

    private sealed record CapturedLogEntry(
        string Category,
        EventId EventId,
        LogLevel LogLevel,
        string FormattedMessage,
        string StateText,
        string? ExceptionText);

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public ConcurrentQueue<string> Messages { get; } = new();
        public ConcurrentQueue<CapturedLogEntry> Entries { get; } = new();
        public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, Messages, Entries);
        public void Dispose() { }

        private sealed class CapturingLogger(
            string categoryName,
            ConcurrentQueue<string> messages,
            ConcurrentQueue<CapturedLogEntry> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                var formatted = formatter(state, exception);
                messages.Enqueue(formatted);
                var stateText = state is IEnumerable<KeyValuePair<string, object?>> kvps
                    ? string.Join("; ", kvps.Select(k => $"{k.Key}={k.Value}"))
                    : state?.ToString() ?? string.Empty;
                entries.Enqueue(new CapturedLogEntry(categoryName, eventId, logLevel, formatted, stateText, exception?.ToString()));
            }
        }
    }

    [Fact]
    public async Task LOG01_StructuredAuditLogs_ContainNoRawEmailKeyOrResetToken()
    {
        var sender = new CapturingEmailSender();
        var loggerProvider = new CapturingLoggerProvider();
        var tp = new MutableTimeProvider(DateTimeOffset.Parse("2026-11-29T12:00:00Z"));
        var testKey = Convert.ToBase64String(Enumerable.Repeat((byte)0x42, 64).ToArray());

        await using var factory = CreateFactory(sender, tp, new Dictionary<string, string?>
        {
            ["EmailCooldown:FingerprintKeyBase64"] = testKey
        }).WithWebHostBuilder(b => b.ConfigureLogging(logging => logging.AddProvider(loggerProvider)));

        var email = $"log01-secret-pii-{Guid.NewGuid():N}@retailflow.test";
        var (storeId, slug, userId) = await SeedStoreAndUserAsync(factory, "log01", email);

        try
        {
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            using var r1 = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/forgot-password", new ForgotPasswordCommand(email));
            using var r2 = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/forgot-password", new ForgotPasswordCommand(email));

            Assert.Equal(HttpStatusCode.Accepted, r1.StatusCode);
            Assert.Equal(HttpStatusCode.Accepted, r2.StatusCode);
            await WaitForConditionAsync(() => sender.PasswordResets.Count == 1);
            await Task.Delay(150);
            Assert.Single(sender.PasswordResets);
            var (_, resetLink) = sender.PasswordResets.First();
            var tokenPart = resetLink.Split("token=").Last();

            var cooldownLogs = loggerProvider.Messages
                .Where(m => m.Contains("Audit: EmailCooldown", StringComparison.Ordinal))
                .ToArray();

            Assert.NotEmpty(cooldownLogs);
            Assert.Contains(cooldownLogs, m => m.Contains("EmailCooldownReserved", StringComparison.Ordinal));
            Assert.Contains(cooldownLogs, m => m.Contains("EmailCooldownRejected", StringComparison.Ordinal));

            var rawUserId = userId.ToString("D");
            var rawStoreId = storeId.ToString("D");
            foreach (var msg in loggerProvider.Messages)
            {
                Assert.DoesNotContain(email, msg, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(testKey, msg, StringComparison.Ordinal);
                Assert.DoesNotContain(tokenPart, msg, StringComparison.Ordinal);
                Assert.DoesNotContain(rawUserId, msg, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(rawStoreId, msg, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("Purpose=PasswordReset", msg, StringComparison.Ordinal);
                Assert.DoesNotContain("Purpose=EmailConfirmation", msg, StringComparison.Ordinal);
            }
        }
        finally
        {
            await CleanupAsync([storeId], [userId]);
        }
    }

    [Fact]
    public async Task POLICY01_Default60SecondPolicy_AndBoundaryReuseBeforeAndAtExpiry()
    {
        var sender = new CapturingEmailSender();
        await using var factory = CreateFactory(sender);
        var email = $"policy01-{Guid.NewGuid():N}@retailflow.test".ToUpperInvariant();
        var userId = Guid.NewGuid();

        using var scope = factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IEmailCooldownStore>();
        var fp = scope.ServiceProvider.GetRequiredService<EmailCooldownFingerprintService>();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        var accountHash = fp.ComputeAccountKeyHash(userId);
        var recipientHash = fp.ComputeRecipientKeyHash(email);

        try
        {
            var r1 = await store.TryReserveAsync(userId, email, EmailCooldownPurpose.PasswordReset, CancellationToken.None);
            Assert.Equal(EmailCooldownReservationOutcome.Reserved, r1);

            var row = await db.EmailCooldownReservations.AsNoTracking()
                .SingleAsync(x => x.Scope == EmailCooldownScope.Account
                                  && x.Purpose == EmailCooldownPurpose.PasswordReset
                                  && x.KeyHash == accountHash);
            Assert.Equal(TimeSpan.Zero, row.NextAllowedAtUtc.Offset);

            // Simulate just before expiry (NextAllowedAtUtc = SYSUTCDATETIME() + 5s) -> still rejected
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE dbo.EmailCooldownReservations
                SET NextAllowedAtUtc = DATEADD(SECOND, 5, CAST(TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00') AS datetimeoffset(3)))
                WHERE Purpose = {(byte)EmailCooldownPurpose.PasswordReset}
                  AND KeyHash IN ({accountHash}, {recipientHash});
                """);

            var rBefore = await store.TryReserveAsync(userId, email, EmailCooldownPurpose.PasswordReset, CancellationToken.None);
            Assert.Equal(EmailCooldownReservationOutcome.RejectedByAccountCooldown, rBefore);

            // Simulate exact/past expiry without physical deletion -> immediately reusable
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE dbo.EmailCooldownReservations
                SET NextAllowedAtUtc = CAST(TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00') AS datetimeoffset(3))
                WHERE Purpose = {(byte)EmailCooldownPurpose.PasswordReset}
                  AND KeyHash IN ({accountHash}, {recipientHash});
                """);

            var rAtExpiry = await store.TryReserveAsync(userId, email, EmailCooldownPurpose.PasswordReset, CancellationToken.None);
            Assert.Equal(EmailCooldownReservationOutcome.Reserved, rAtExpiry);
        }
        finally
        {
            await db.EmailCooldownReservations
                .Where(x => x.KeyHash == accountHash || x.KeyHash == recipientHash)
                .ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task CLOCK01_SqlServerUtcClock_IgnoresSkewedApplicationTimeProvider()
    {
        var sender = new CapturingEmailSender();
        var skewedTp = new MutableTimeProvider(DateTimeOffset.UtcNow.AddHours(-10));
        await using var factory = CreateFactory(sender, skewedTp);
        var email = $"clock01-{Guid.NewGuid():N}@retailflow.test";
        var (storeId, slug, userId) = await SeedStoreAndUserAsync(factory, "clock01", email);

        using var scope = factory.Services.CreateScope();
        var fp = scope.ServiceProvider.GetRequiredService<EmailCooldownFingerprintService>();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        var accountHash = fp.ComputeAccountKeyHash(userId);
        var recipientHash = fp.ComputeRecipientKeyHash(email);

        try
        {
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            using var resp = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/forgot-password", new ForgotPasswordCommand(email));
            Assert.Equal(HttpStatusCode.Accepted, resp.StatusCode);

            var rows = await db.EmailCooldownReservations.AsNoTracking()
                .Where(x => x.Purpose == EmailCooldownPurpose.PasswordReset
                            && (x.KeyHash == accountHash || x.KeyHash == recipientHash))
                .ToListAsync();
            Assert.Equal(2, rows.Count);
            Assert.Equal(rows[0].NextAllowedAtUtc, rows[1].NextAllowedAtUtc);
            Assert.Equal(TimeSpan.Zero, rows[0].NextAllowedAtUtc.Offset);

            var sqlNow = await db.Database
                .SqlQueryRaw<DateTimeOffset>("SELECT CAST(TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00') AS datetimeoffset(3)) AS [Value]")
                .SingleAsync();
            var deltaSeconds = (rows[0].NextAllowedAtUtc - sqlNow).TotalSeconds;
            Assert.InRange(deltaSeconds, 50, 62);
        }
        finally
        {
            await db.EmailCooldownReservations
                .Where(x => x.KeyHash == accountHash || x.KeyHash == recipientHash)
                .ExecuteDeleteAsync();
            await CleanupAsync([storeId], [userId]);
        }
    }

    [Fact]
    public async Task LOCK01_AppLockTimeout_FailsClosedBeforeAnyReservationWrite()
    {
        Assert.Equal(1000, SqlEmailCooldownStore.ApplicationLockTimeoutMilliseconds);

        var sender = new CapturingEmailSender();
        await using var factory = CreateFactory(sender);
        var email = $"lock01-{Guid.NewGuid():N}@retailflow.test".ToUpperInvariant();
        var userId = Guid.NewGuid();

        using var scope = factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IEmailCooldownStore>();
        var fp = scope.ServiceProvider.GetRequiredService<EmailCooldownFingerprintService>();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

        var accountHash = fp.ComputeAccountKeyHash(userId);
        var recipientHash = fp.ComputeRecipientKeyHash(email);
        var recipientLockResource = EmailCooldownFingerprintService.BuildAppLockResourceName(
            EmailCooldownPurpose.PasswordReset,
            EmailCooldownScope.Recipient,
            recipientHash);

        try
        {
            await using var blockingConn = new SqlConnection(_fixture.ConnectionString);
            await blockingConn.OpenAsync();
            await using var blockingTx = await blockingConn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await using (var lockCmd = blockingConn.CreateCommand())
            {
                lockCmd.Transaction = (SqlTransaction)blockingTx;
                lockCmd.CommandText = "EXEC sys.sp_getapplock @Resource = @res, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @DbPrincipal = 'public', @LockTimeout = 5000;";
                lockCmd.Parameters.Add(new SqlParameter("@res", SqlDbType.NVarChar, 255) { Value = recipientLockResource });
                await lockCmd.ExecuteNonQueryAsync();
            }

            var sw = System.Diagnostics.Stopwatch.StartNew();
            var outcome = await store.TryReserveAsync(userId, email, EmailCooldownPurpose.PasswordReset, CancellationToken.None);
            sw.Stop();

            Assert.Equal(EmailCooldownReservationOutcome.InfrastructureFailure, outcome);
            Assert.InRange(sw.ElapsedMilliseconds, 800, 15000);
            Assert.False(await db.EmailCooldownReservations.AsNoTracking()
                .AnyAsync(x => x.KeyHash == accountHash || x.KeyHash == recipientHash));

            await blockingTx.RollbackAsync();
        }
        finally
        {
            await db.EmailCooldownReservations
                .Where(x => x.KeyHash == accountHash || x.KeyHash == recipientHash)
                .ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task CLEANUP03_ConcurrentSweepsPreservePreexistingActiveRows()
    {
        var sender = new CapturingEmailSender();
        await using var factory = CreateFactory(sender);
        var scopeFactory = factory.Services.GetRequiredService<IServiceScopeFactory>();

        var expiredHashes = Enumerable.Range(0, 6).Select(i =>
        {
            var bytes = new byte[32];
            bytes[0] = 0xC1;
            bytes[31] = (byte)i;
            return bytes;
        }).ToArray();
        var renewedHash = Enumerable.Repeat((byte)0xC2, 32).ToArray();

        using (var seedScope = scopeFactory.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            var now = DateTimeOffset.UtcNow;
            foreach (var h in expiredHashes)
            {
                db.EmailCooldownReservations.Add(EmailCooldownReservation.Create(
                    EmailCooldownScope.Account,
                    EmailCooldownPurpose.PasswordReset,
                    h,
                    now.AddMinutes(-5)));
            }
            db.EmailCooldownReservations.Add(EmailCooldownReservation.Create(
                EmailCooldownScope.Account,
                EmailCooldownPurpose.PasswordReset,
                renewedHash,
                now.AddMinutes(5)));
            await db.SaveChangesAsync();
        }

        try
        {
            var options = new EmailCooldownOptions { CleanupBatchSize = 2, MaxCleanupBatchesPerSweep = 10 };
            var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            var workers = Enumerable.Range(0, 2).Select(async _ =>
            {
                await using var workerScope = scopeFactory.CreateAsyncScope();
                var workerDb = workerScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
                await barrier.Task;
                return await MaintenanceBackgroundService.DeleteExpiredEmailCooldownReservationsAsync(
                    workerDb, options, CancellationToken.None);
            }).ToArray();

            barrier.SetResult();
            var deletedCounts = await Task.WhenAll(workers);

            Assert.Equal(expiredHashes.Length, deletedCounts.Sum());

            using var verifyScope = scopeFactory.CreateScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            Assert.True(await verifyDb.EmailCooldownReservations.AsNoTracking().AnyAsync(x => x.KeyHash == renewedHash));
        }
        finally
        {
            using var cleanupScope = scopeFactory.CreateScope();
            var cleanupDb = cleanupScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            await cleanupDb.EmailCooldownReservations
                .Where(x => expiredHashes.Contains(x.KeyHash) || x.KeyHash == renewedHash)
                .ExecuteDeleteAsync();
        }
    }

    private sealed class DuplicateKeyInjectionInterceptor(
        string connectionString,
        EmailCooldownScope scope,
        EmailCooldownPurpose purpose,
        byte[] keyHash) : DbCommandInterceptor
    {
        private int _injected;

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("EmailCooldownReservations", StringComparison.Ordinal)
                && command.CommandText.Contains("EXISTS", StringComparison.Ordinal)
                && Interlocked.Exchange(ref _injected, 1) == 0)
            {
                await InjectDuplicateAsync(cancellationToken);
            }

            return result;
        }

        private async Task InjectDuplicateAsync(CancellationToken cancellationToken)
        {
            await using var otherConn = new SqlConnection(connectionString);
            await otherConn.OpenAsync(cancellationToken);
            await using var insertCmd = otherConn.CreateCommand();
            insertCmd.CommandText = """
                INSERT INTO dbo.EmailCooldownReservations (Scope, Purpose, KeyHash, NextAllowedAtUtc)
                VALUES (@Scope, @Purpose, @KeyHash, DATEADD(SECOND, 60, CAST(TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00') AS datetimeoffset(3))));
                """;
            insertCmd.Parameters.Add(new SqlParameter("@Scope", SqlDbType.TinyInt) { Value = (byte)scope });
            insertCmd.Parameters.Add(new SqlParameter("@Purpose", SqlDbType.TinyInt) { Value = (byte)purpose });
            insertCmd.Parameters.Add(new SqlParameter("@KeyHash", SqlDbType.Binary, 32) { Value = keyHash });
            await insertCmd.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    [Fact]
    public async Task F01_DuplicateKeyRace_DoesNotLogKeyHashOrRawSqlException()
    {
        var email = $"f01-{Guid.NewGuid():N}@retailflow.test".ToUpperInvariant();
        var userId = Guid.NewGuid();
        var testKey = Convert.ToBase64String(Enumerable.Repeat((byte)0x77, 64).ToArray());

        using var loggerProvider = new CapturingLoggerProvider();
        using var loggerFactory = LoggerFactory.Create(builder => builder.AddProvider(loggerProvider));

        var options = Options.Create(new EmailCooldownOptions { FingerprintKeyBase64 = testKey });
        var fp = new EmailCooldownFingerprintService(
            options,
            new TestHostEnvironment(Environments.Production),
            loggerFactory.CreateLogger<EmailCooldownFingerprintService>());

        var accountHash = fp.ComputeAccountKeyHash(userId);
        var recipientHash = fp.ComputeRecipientKeyHash(email);
        var accountHex = Convert.ToHexString(accountHash);
        var recipientHex = Convert.ToHexString(recipientHash);

        var interceptor = new DuplicateKeyInjectionInterceptor(
            _fixture.ConnectionString,
            EmailCooldownScope.Account,
            EmailCooldownPurpose.PasswordReset,
            accountHash);

        var dbOptions = new DbContextOptionsBuilder<RetailFlowDbContext>()
            .UseSqlServer(_fixture.ConnectionString)
            .UseLoggerFactory(loggerFactory)
            .AddInterceptors(interceptor)
            .Options;

        await using var db = new RetailFlowDbContext(dbOptions);
        var store = new SqlEmailCooldownStore(
            db,
            fp,
            options,
            loggerFactory.CreateLogger<SqlEmailCooldownStore>());

        try
        {
            var outcome = await store.TryReserveAsync(userId, email, EmailCooldownPurpose.PasswordReset, CancellationToken.None);
            Assert.Equal(EmailCooldownReservationOutcome.InfrastructureFailure, outcome);

            // Assert across EVERY captured log event (EF Core + Store) BEFORE diagnostic assertions.
            Assert.NotEmpty(loggerProvider.Entries);
            foreach (var captured in loggerProvider.Entries)
            {
                var combined = $"{captured.Category}\n{captured.EventId}\n{captured.FormattedMessage}\n{captured.StateText}\n{captured.ExceptionText}";
                Assert.DoesNotContain(accountHex, combined, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(recipientHex, combined, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("0x" + accountHex, combined, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("0x" + recipientHex, combined, StringComparison.OrdinalIgnoreCase);
            }

            Assert.DoesNotContain(loggerProvider.Entries, e => e.EventId == CoreEventId.SaveChangesFailed);

            var failureLogs = loggerProvider.Entries
                .Where(e => e.FormattedMessage.Contains("Audit: EmailCooldownPersistenceFailed", StringComparison.Ordinal))
                .ToArray();
            Assert.Single(failureLogs);
            var entry = failureLogs[0];

            Assert.Contains("DuplicateKeyRace", entry.FormattedMessage, StringComparison.Ordinal);
            Assert.Contains("SqlErrorNumber=2627", entry.StateText, StringComparison.Ordinal);
            Assert.Null(entry.ExceptionText);
        }
        finally
        {
            await using var cleanupDb = _fixture.CreateDbContext();
            await cleanupDb.EmailCooldownReservations
                .Where(x => x.KeyHash == accountHash || x.KeyHash == recipientHash)
                .ExecuteDeleteAsync();
        }
    }

    private sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "RetailFlow.Api.IntegrationTests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.NullFileProvider();
    }

    /// <summary>
    /// Direct SQL locking evidence: pairs an explicit SQL transaction holding an X-lock on one side
    /// with the production cleanup or reservation method on the other side, verified via sys.dm_exec_requests.
    /// </summary>
    [Fact]
    public async Task CLEANUP04_DirectSqlLockContention_WithProductionCleanupAndReserve_PreservesValidReservation()
    {
        var sender = new CapturingEmailSender();
        await using var factory = CreateFactory(sender);
        var scopeFactory = factory.Services.GetRequiredService<IServiceScopeFactory>();

        using var initScope = scopeFactory.CreateScope();
        var fp = initScope.ServiceProvider.GetRequiredService<EmailCooldownFingerprintService>();
        var initDb = initScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

        // Verify and record SQL Server RCSI setting on the test database.
        await using (var metaConn = new SqlConnection(_fixture.ConnectionString))
        {
            await metaConn.OpenAsync();
            await using var rcsiCmd = metaConn.CreateCommand();
            rcsiCmd.CommandText = "SELECT CAST(is_read_committed_snapshot_on AS int) FROM sys.databases WHERE name = DB_NAME();";
            var rcsi = Convert.ToInt32(await rcsiCmd.ExecuteScalarAsync());
            Assert.True(rcsi is 0 or 1);
        }

        // Ordering 1: Renewal updates expired row (holds X-lock) -> cleanup blocks on SPID -> renewal commits -> row survives.
        var user1 = Guid.NewGuid();
        var email1 = $"cleanup04-a-{Guid.NewGuid():N}@retailflow.test".ToUpperInvariant();
        var hash1 = fp.ComputeAccountKeyHash(user1);
        var recipientHash1 = fp.ComputeRecipientKeyHash(email1);

        // Ordering 2: Cleanup deletes expired row (holds X-lock) -> reservation blocks on SPID -> cleanup commits -> reservation succeeds.
        var user2 = Guid.NewGuid();
        var email2 = $"cleanup04-b-{Guid.NewGuid():N}@retailflow.test".ToUpperInvariant();
        var hash2 = fp.ComputeAccountKeyHash(user2);
        var recipientHash2 = fp.ComputeRecipientKeyHash(email2);

        try
        {
            // Clean any unrelated expired rows first so Ordering 1 DELETE targets our deterministic row.
            await initDb.EmailCooldownReservations.ExecuteDeleteAsync();

            var expiredTime = DateTimeOffset.UtcNow.AddMinutes(-5);
            initDb.EmailCooldownReservations.Add(EmailCooldownReservation.Create(
                EmailCooldownScope.Account,
                EmailCooldownPurpose.PasswordReset,
                hash1,
                expiredTime));
            await initDb.SaveChangesAsync();

            // Ordering 1
            await using (var renewConn = new SqlConnection(_fixture.ConnectionString))
            {
                await renewConn.OpenAsync();
                int renewSpid;
                await using (var spidCmd = renewConn.CreateCommand())
                {
                    spidCmd.CommandText = "SELECT @@SPID;";
                    renewSpid = Convert.ToInt32(await spidCmd.ExecuteScalarAsync());
                }

                await using var renewTx = await renewConn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                await using (var updateCmd = renewConn.CreateCommand())
                {
                    updateCmd.Transaction = (SqlTransaction)renewTx;
                    updateCmd.CommandText = """
                        UPDATE dbo.EmailCooldownReservations
                        SET NextAllowedAtUtc = DATEADD(SECOND, 60, CAST(TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00') AS datetimeoffset(3)))
                        WHERE Scope = 1 AND Purpose = 1 AND KeyHash = @KeyHash;
                        """;
                    updateCmd.Parameters.Add(new SqlParameter("@KeyHash", SqlDbType.Binary, 32) { Value = hash1 });
                    Assert.Equal(1, await updateCmd.ExecuteNonQueryAsync());
                }

                var cleanupTask = Task.Run(async () =>
                {
                    await using var cleanupScope = scopeFactory.CreateAsyncScope();
                    var cleanupDb = cleanupScope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
                    var options = new EmailCooldownOptions { CleanupBatchSize = 500, MaxCleanupBatchesPerSweep = 10 };
                    return await MaintenanceBackgroundService.DeleteExpiredEmailCooldownReservationsAsync(
                        cleanupDb, options, CancellationToken.None);
                });

                await WaitForBlockedSessionAsync(_fixture.ConnectionString, renewSpid);
                await renewTx.CommitAsync();

                var deleted1 = await cleanupTask;
                Assert.Equal(0, deleted1);
            }

            var survivedRow = await initDb.EmailCooldownReservations.AsNoTracking()
                .SingleOrDefaultAsync(x => x.Scope == EmailCooldownScope.Account
                                           && x.Purpose == EmailCooldownPurpose.PasswordReset
                                           && x.KeyHash == hash1);
            Assert.NotNull(survivedRow);
            Assert.True(survivedRow!.NextAllowedAtUtc > DateTimeOffset.UtcNow);

            // Clean up Ordering 1 row before Ordering 2.
            await initDb.EmailCooldownReservations.Where(x => x.KeyHash == hash1).ExecuteDeleteAsync();

            // Ordering 2: Seed expired row for user2, start cleanup DELETE holding X-lock, race TryReserveAsync.
            initDb.EmailCooldownReservations.Add(EmailCooldownReservation.Create(
                EmailCooldownScope.Account,
                EmailCooldownPurpose.PasswordReset,
                hash2,
                expiredTime));
            await initDb.SaveChangesAsync();

            await using (var deleteConn = new SqlConnection(_fixture.ConnectionString))
            {
                await deleteConn.OpenAsync();
                int deleteSpid;
                await using (var spidCmd = deleteConn.CreateCommand())
                {
                    spidCmd.CommandText = "SELECT @@SPID;";
                    deleteSpid = Convert.ToInt32(await spidCmd.ExecuteScalarAsync());
                }

                await using var deleteTx = await deleteConn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                await using (var delCmd = deleteConn.CreateCommand())
                {
                    delCmd.Transaction = (SqlTransaction)deleteTx;
                    delCmd.CommandText = """
                        DELETE TOP (500)
                        FROM dbo.EmailCooldownReservations
                        WHERE NextAllowedAtUtc <= CAST(TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00') AS datetimeoffset(3));
                        """;
                    Assert.Equal(1, await delCmd.ExecuteNonQueryAsync());
                }

                var reserveTask = Task.Run(async () =>
                {
                    await using var reserveScope = scopeFactory.CreateAsyncScope();
                    var reserveStore = reserveScope.ServiceProvider.GetRequiredService<IEmailCooldownStore>();
                    return await reserveStore.TryReserveAsync(
                        user2, email2, EmailCooldownPurpose.PasswordReset, CancellationToken.None);
                });

                await WaitForBlockedSessionAsync(_fixture.ConnectionString, deleteSpid);
                await deleteTx.CommitAsync();

                var outcome = await reserveTask;
                Assert.Equal(EmailCooldownReservationOutcome.Reserved, outcome);
            }

            var newActiveRow = await initDb.EmailCooldownReservations.AsNoTracking()
                .SingleOrDefaultAsync(x => x.Scope == EmailCooldownScope.Account
                                           && x.Purpose == EmailCooldownPurpose.PasswordReset
                                           && x.KeyHash == hash2);
            Assert.NotNull(newActiveRow);
            Assert.True(newActiveRow!.NextAllowedAtUtc > DateTimeOffset.UtcNow);
        }
        finally
        {
            await initDb.EmailCooldownReservations
                .Where(x => x.KeyHash == hash1 || x.KeyHash == recipientHash1 || x.KeyHash == hash2 || x.KeyHash == recipientHash2)
                .ExecuteDeleteAsync();
        }
    }

    private static async Task WaitForBlockedSessionAsync(string connectionString, int blockingSpid)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        await using var obsConn = new SqlConnection(connectionString);
        await obsConn.OpenAsync();

        while (DateTime.UtcNow < deadline)
        {
            await using var cmd = obsConn.CreateCommand();
            cmd.CommandText = """
                SELECT COUNT(*)
                FROM sys.dm_exec_requests
                WHERE blocking_session_id = @BlockingSpid
                  AND wait_type LIKE 'LCK_%';
                """;
            cmd.Parameters.Add(new SqlParameter("@BlockingSpid", SqlDbType.Int) { Value = blockingSpid });
            var count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            if (count > 0)
            {
                return;
            }

            await Task.Delay(25);
        }

        throw new TimeoutException($"Expected a SQL Server session to be lock-blocked by SPID {blockingSpid} within 10s.");
    }

    [Fact]
    public async Task MIG01_EmailCooldownMigration_UpDownAndReapply_PreservesExistingData()
    {
        const string predecessorMigration = "20261128230626_SEC06_AddSessionTicketRowVersion";
        const string targetMigration = "20261129083303_SEC01_AddEmailCooldownReservations";

        await using var tempDb = await DisposableSqlTestDatabase.CreateAsync();
        var connStr = tempDb.TargetConnectionString;
        var dbOptions = new DbContextOptionsBuilder<RetailFlowDbContext>()
            .UseSqlServer(connStr)
            .Options;

        await using (var db = new RetailFlowDbContext(dbOptions))
        {
            await db.GetService<IMigrator>().MigrateAsync(predecessorMigration);
        }

        // Seed sentinel Store row before applying SEC01 migration.
        var sentinelStoreId = Guid.NewGuid();
        var sentinelSlug = $"mig01-{sentinelStoreId:N}"[..24];
        await using (var conn = new SqlConnection(connStr))
        {
            await conn.OpenAsync();
            await using var seedCmd = conn.CreateCommand();
            seedCmd.CommandText = """
                INSERT INTO dbo.Stores (Id, Name, Slug, StoreType, Status, CreatedAtUtc)
                VALUES (@Id, 'Migration Sentinel Store', @Slug, 1, 1, SYSUTCDATETIME());
                """;
            seedCmd.Parameters.AddWithValue("@Id", sentinelStoreId);
            seedCmd.Parameters.AddWithValue("@Slug", sentinelSlug);
            await seedCmd.ExecuteNonQueryAsync();
        }

        // Apply target migration
        await using (var db = new RetailFlowDbContext(dbOptions))
        {
            await db.GetService<IMigrator>().MigrateAsync(targetMigration);
        }

        await using (var conn = new SqlConnection(connStr))
        {
            await conn.OpenAsync();
            await using var verifyCmd = conn.CreateCommand();
            verifyCmd.CommandText = """
                SELECT
                    CASE WHEN OBJECT_ID('dbo.EmailCooldownReservations', 'U') IS NOT NULL THEN 1 ELSE 0 END AS HasTable,
                    CASE WHEN OBJECT_ID('dbo.PK_EmailCooldownReservations', 'PK') IS NOT NULL THEN 1 ELSE 0 END AS HasPk,
                    CASE WHEN OBJECT_ID('dbo.CK_EmailCooldownReservations_Scope', 'C') IS NOT NULL THEN 1 ELSE 0 END AS HasScopeCk,
                    CASE WHEN OBJECT_ID('dbo.CK_EmailCooldownReservations_Purpose', 'C') IS NOT NULL THEN 1 ELSE 0 END AS HasPurposeCk,
                    CASE WHEN EXISTS (
                        SELECT 1 FROM sys.indexes
                        WHERE object_id = OBJECT_ID('dbo.EmailCooldownReservations')
                          AND name = 'IX_EmailCooldownReservations_NextAllowedAtUtc'
                    ) THEN 1 ELSE 0 END AS HasIdx;
                """;
            await using var reader = await verifyCmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(1, reader.GetInt32(0));
            Assert.Equal(1, reader.GetInt32(1));
            Assert.Equal(1, reader.GetInt32(2));
            Assert.Equal(1, reader.GetInt32(3));
            Assert.Equal(1, reader.GetInt32(4));
            await reader.CloseAsync();

            // Insert a row to prove Down() cleanly removes table and data.
            await using var insCmd = conn.CreateCommand();
            insCmd.CommandText = """
                INSERT INTO dbo.EmailCooldownReservations (Scope, Purpose, KeyHash, NextAllowedAtUtc)
                VALUES (1, 1, CONVERT(binary(32), REPLICATE(0xAA, 32)), SYSUTCDATETIME());
                """;
            await insCmd.ExecuteNonQueryAsync();
        }

        // Roll back to predecessor via IMigrator
        await using (var db = new RetailFlowDbContext(dbOptions))
        {
            await db.GetService<IMigrator>().MigrateAsync(predecessorMigration);
        }

        await using (var conn = new SqlConnection(connStr))
        {
            await conn.OpenAsync();
            await using var downCheckCmd = conn.CreateCommand();
            downCheckCmd.CommandText = """
                SELECT
                    CASE WHEN OBJECT_ID('dbo.EmailCooldownReservations', 'U') IS NULL THEN 1 ELSE 0 END,
                    CASE WHEN EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId = @Target) THEN 0 ELSE 1 END,
                    CASE WHEN OBJECT_ID('dbo.AspNetUsers', 'U') IS NOT NULL AND OBJECT_ID('dbo.Stores', 'U') IS NOT NULL THEN 1 ELSE 0 END,
                    (SELECT COUNT(*) FROM dbo.Stores WHERE Id = @SentinelId);
                """;
            downCheckCmd.Parameters.AddWithValue("@Target", targetMigration);
            downCheckCmd.Parameters.AddWithValue("@SentinelId", sentinelStoreId);
            await using var reader = await downCheckCmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(1, reader.GetInt32(0));
            Assert.Equal(1, reader.GetInt32(1));
            Assert.Equal(1, reader.GetInt32(2));
            Assert.Equal(1, reader.GetInt32(3));
        }

        // Reapply target migration and verify it succeeds again
        await using (var db = new RetailFlowDbContext(dbOptions))
        {
            await db.GetService<IMigrator>().MigrateAsync(targetMigration);
        }

        await using (var conn = new SqlConnection(connStr))
        {
            await conn.OpenAsync();
            await using var reapplyCmd = conn.CreateCommand();
            reapplyCmd.CommandText = "SELECT CASE WHEN OBJECT_ID('dbo.EmailCooldownReservations', 'U') IS NOT NULL THEN 1 ELSE 0 END;";
            Assert.Equal(1, Convert.ToInt32(await reapplyCmd.ExecuteScalarAsync()));
        }
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(-1, 10)]
    [InlineData(501, 10)]
    [InlineData(500, 0)]
    [InlineData(500, -1)]
    [InlineData(500, 11)]
    public async Task CLEANUP05_DirectCleanupMethod_RejectsOutOfRangeOptionsBeforeSqlDelete(int batchSize, int maxBatches)
    {
        var sender = new CapturingEmailSender();
        await using var factory = CreateFactory(sender);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

        var expiredHash = Enumerable.Repeat((byte)0xD1, 32).ToArray();
        try
        {
            db.EmailCooldownReservations.Add(EmailCooldownReservation.Create(
                EmailCooldownScope.Account,
                EmailCooldownPurpose.PasswordReset,
                expiredHash,
                DateTimeOffset.UtcNow.AddMinutes(-5)));
            await db.SaveChangesAsync();

            var invalidOptions = new EmailCooldownOptions
            {
                CleanupBatchSize = batchSize,
                MaxCleanupBatchesPerSweep = maxBatches
            };

            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
                MaintenanceBackgroundService.DeleteExpiredEmailCooldownReservationsAsync(
                    db, invalidOptions, CancellationToken.None));

            // Prove no SQL DELETE ran before validation failed.
            Assert.True(await db.EmailCooldownReservations.AsNoTracking().AnyAsync(x => x.KeyHash == expiredHash));

            // Exact min (1, 1) and exact max (500, 10) succeed.
            var deletedMin = await MaintenanceBackgroundService.DeleteExpiredEmailCooldownReservationsAsync(
                db, new EmailCooldownOptions { CleanupBatchSize = 1, MaxCleanupBatchesPerSweep = 1 }, CancellationToken.None);
            Assert.Equal(1, deletedMin);

            var deletedMax = await MaintenanceBackgroundService.DeleteExpiredEmailCooldownReservationsAsync(
                db, new EmailCooldownOptions { CleanupBatchSize = 500, MaxCleanupBatchesPerSweep = 10 }, CancellationToken.None);
            Assert.Equal(0, deletedMax);
        }
        finally
        {
            await db.EmailCooldownReservations.Where(x => x.KeyHash == expiredHash).ExecuteDeleteAsync();
        }
    }
}
