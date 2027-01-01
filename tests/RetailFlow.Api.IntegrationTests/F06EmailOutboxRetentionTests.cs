using RetailFlow.Api.IntegrationTests.Helpers;
using System.Collections.Concurrent;
using System.Data;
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

using RetailFlow.Api.Hosting;
using RetailFlow.Application.Identity;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// F06-OPS-01: Approved SQL Email Outbox retention policy, TerminalAtUtc transitions,
/// bounded cleanup, multi-instance locking, migration, and 24-hour background service tests.
/// </summary>
public sealed class F06EmailOutboxRetentionTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public F06EmailOutboxRetentionTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private sealed class ConfigurableEmailSender : IRetailFlowEmailSender
    {
        public Func<string, string, CancellationToken, Task>? OnSendPasswordReset { get; set; }

        public Task SendPasswordResetAsync(string toEmail, string resetLink, CancellationToken cancellationToken) =>
            OnSendPasswordReset is not null
                ? OnSendPasswordReset(toEmail, resetLink, cancellationToken)
                : Task.CompletedTask;

        public Task SendEmailConfirmationAsync(string toEmail, string confirmationLink, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task SendSecurityNotificationAsync(string toEmail, string subject, string message, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private WebApplicationFactory<Program> CreateFactory(
        IRetailFlowEmailSender sender,
        Dictionary<string, string?>? extraConfig = null,
        TimeProvider? timeProvider = null)
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(Environments.Development);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["Email:Mode"] = "Noop",
                        ["EmailOutbox:PollIntervalMilliseconds"] = "60000"
                    };
                    if (extraConfig is not null)
                    {
                        foreach (var kv in extraConfig)
                        {
                            values[kv.Key] = kv.Value;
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
        string email)
    {
        var storeId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var slug = $"{prefix}-{storeId:N}"[..24];
        var store = Store.Create(storeId, $"Ret Store {prefix}", slug, StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        await using var scope = factory.Services.CreateAsyncScope();

        scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
            .SetCurrent(IdentityLookupScope.ForStore(storeId));

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        var user = new RetailFlowIdentityUser
        {
            Id = userId,
            UserName = userId.ToString("N"),
            Email = email,
            DisplayName = $"Ret User {prefix}",
            StoreId = storeId,
            IsActive = true,
            EmailConfirmed = true,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled
        };
        var createResult = await userManager.CreateAsync(user, "F06RetentionPass!2026");
        Assert.True(createResult.Succeeded);

        return (storeId, slug, userId);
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

    private async Task CleanupAsync(Guid[] storeIds, Guid[] userIds)
    {
        await using var db = _fixture.CreateDbContext();
        if (userIds.Length > 0)
        {
            await db.EmailOutboxMessages.Where(m => userIds.Contains(m.UserId)).ExecuteDeleteAsync();
            await db.Users.IgnoreQueryFilters().Where(u => userIds.Contains(u.Id)).ExecuteDeleteAsync();
        }
        if (storeIds.Length > 0)
        {
            await db.StoreSettings.Where(ss => storeIds.Contains(ss.StoreId)).ExecuteDeleteAsync();
            await db.Stores.Where(s => storeIds.Contains(s.Id)).ExecuteDeleteAsync();
        }
    }

    private async Task<(byte Status, DateTimeOffset? CompletedAtUtc, DateTimeOffset? DeadLetteredAtUtc, DateTimeOffset? TerminalAtUtc)> ReadOutboxTimestampsAsync(Guid id)
    {
        await using var conn = new SqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Status, CompletedAtUtc, DeadLetteredAtUtc, TerminalAtUtc
            FROM dbo.EmailOutboxMessages
            WHERE Id = @Id;
            """;
        cmd.Parameters.AddWithValue("@Id", id);
        await using var r = await cmd.ExecuteReaderAsync();
        Assert.True(await r.ReadAsync(), $"Expected outbox row {id} to exist.");
        return (
            r.GetByte(0),
            r.IsDBNull(1) ? null : r.GetDateTimeOffset(1),
            r.IsDBNull(2) ? null : r.GetDateTimeOffset(2),
            r.IsDBNull(3) ? null : r.GetDateTimeOffset(3));
    }

    private async Task InsertRawOutboxRowAsync(
        Guid id,
        Guid userId,
        EmailOutboxStatus status,
        DateTimeOffset createdAtUtc,
        DateTimeOffset? completedAtUtc = null,
        DateTimeOffset? deadLetteredAtUtc = null,
        DateTimeOffset? terminalAtUtc = null)
    {
        await using var conn = new SqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO dbo.EmailOutboxMessages
                (Id, UserId, StoreId, Purpose, SecurityStampHash, Status, CreatedAtUtc, NextAttemptAtUtc, AttemptCount,
                 ClaimToken, LeaseExpiresAtUtc, CompletedAtUtc, DeadLetteredAtUtc, TerminalAtUtc, LastFailureCode)
            VALUES
                (@Id, @UserId, NULL, 1, 0x0101010101010101010101010101010101010101010101010101010101010101,
                 @Status, @CreatedAtUtc, @CreatedAtUtc, 1, NULL, NULL, @CompletedAtUtc, @DeadLetteredAtUtc, @TerminalAtUtc, NULL);
            """;
        cmd.Parameters.AddWithValue("@Id", id);
        cmd.Parameters.AddWithValue("@UserId", userId);
        cmd.Parameters.AddWithValue("@Status", (byte)status);
        cmd.Parameters.AddWithValue("@CreatedAtUtc", createdAtUtc);
        cmd.Parameters.Add(new SqlParameter("@CompletedAtUtc", SqlDbType.DateTimeOffset) { Value = (object?)completedAtUtc ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@DeadLetteredAtUtc", SqlDbType.DateTimeOffset) { Value = (object?)deadLetteredAtUtc ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@TerminalAtUtc", SqlDbType.DateTimeOffset) { Value = (object?)terminalAtUtc ?? DBNull.Value });
        await cmd.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task RET01_TerminalTimestampTransitions_SetAndClearTerminalAtUtcConsistently()
    {
        var sender = new ConfigurableEmailSender();
        await using var factory = CreateFactory(sender, new Dictionary<string, string?>
        {
            ["EmailOutbox:MaxAttempts"] = "2",
            ["EmailOutbox:RetryDelaySeconds:0"] = "60"
        });

        var email = $"ret01-{Guid.NewGuid():N}@retailflow.test";
        var (storeId, _, userId) = await SeedStoreAndUserAsync(factory, "ret01", email);
        var stamp = await GetSecurityStampHashAsync(factory, storeId, userId);

        var completedJob = Guid.NewGuid();
        var cancelledJob = Guid.NewGuid();
        var dlqJob = Guid.NewGuid();
        var retryJob = Guid.NewGuid();
        var expiredLeaseMaxAttemptsJob = Guid.NewGuid();
        var processingJob = Guid.NewGuid();

        try
        {
            var processor = factory.Services.GetRequiredService<EmailOutboxProcessor>();

            // 1. Pending -> Completed
            await using (var db = _fixture.CreateDbContext())
            {
                db.EmailOutboxMessages.Add(EmailOutboxMessage.CreatePending(
                    completedJob, userId, storeId, EmailCooldownPurpose.PasswordReset, stamp, DateTimeOffset.UtcNow.AddSeconds(-5)));
                await db.SaveChangesAsync();
            }
            var pendingState = await ReadOutboxTimestampsAsync(completedJob);
            Assert.Equal((byte)EmailOutboxStatus.Pending, pendingState.Status);
            Assert.Null(pendingState.TerminalAtUtc);

            await processor.ProcessDueBatchAsync(CancellationToken.None);
            var completedState = await ReadOutboxTimestampsAsync(completedJob);
            Assert.Equal((byte)EmailOutboxStatus.Completed, completedState.Status);
            Assert.NotNull(completedState.CompletedAtUtc);
            Assert.NotNull(completedState.TerminalAtUtc);
            Assert.Equal(completedState.CompletedAtUtc, completedState.TerminalAtUtc);

            // 2. Processing -> Cancelled (stale SecurityStampHash)
            await using (var db = _fixture.CreateDbContext())
            {
                db.EmailOutboxMessages.Add(EmailOutboxMessage.CreatePending(
                    cancelledJob, userId, storeId, EmailCooldownPurpose.PasswordReset, new byte[32], DateTimeOffset.UtcNow.AddSeconds(-5)));
                await db.SaveChangesAsync();
            }
            await processor.ProcessDueBatchAsync(CancellationToken.None);
            var cancelledState = await ReadOutboxTimestampsAsync(cancelledJob);
            Assert.Equal((byte)EmailOutboxStatus.Cancelled, cancelledState.Status);
            Assert.NotNull(cancelledState.TerminalAtUtc);

            // 3. Processing -> DeadLettered (permanent SMTP 550)
            sender.OnSendPasswordReset = (_, _, _) =>
                throw new InvalidOperationException("SMTP failed", new SmtpException(SmtpStatusCode.MailboxUnavailable));
            await using (var db = _fixture.CreateDbContext())
            {
                db.EmailOutboxMessages.Add(EmailOutboxMessage.CreatePending(
                    dlqJob, userId, storeId, EmailCooldownPurpose.PasswordReset, stamp, DateTimeOffset.UtcNow.AddSeconds(-5)));
                await db.SaveChangesAsync();
            }
            await processor.ProcessDueBatchAsync(CancellationToken.None);
            var dlqState = await ReadOutboxTimestampsAsync(dlqJob);
            Assert.Equal((byte)EmailOutboxStatus.DeadLettered, dlqState.Status);
            Assert.NotNull(dlqState.DeadLetteredAtUtc);
            Assert.NotNull(dlqState.TerminalAtUtc);
            Assert.Equal(dlqState.DeadLetteredAtUtc, dlqState.TerminalAtUtc);

            // 4. Processing -> Pending (transient retry keeps TerminalAtUtc NULL)
            sender.OnSendPasswordReset = (_, _, _) => throw new TimeoutException("Transient timeout");
            await using (var db = _fixture.CreateDbContext())
            {
                db.EmailOutboxMessages.Add(EmailOutboxMessage.CreatePending(
                    retryJob, userId, storeId, EmailCooldownPurpose.PasswordReset, stamp, DateTimeOffset.UtcNow.AddSeconds(-5)));
                await db.SaveChangesAsync();
            }
            await processor.ProcessDueBatchAsync(CancellationToken.None);
            var retryState = await ReadOutboxTimestampsAsync(retryJob);
            Assert.Equal((byte)EmailOutboxStatus.Pending, retryState.Status);
            Assert.Null(retryState.TerminalAtUtc);

            // 5. Processing row (claimed, not yet completed) has NULL TerminalAtUtc
            await using (var db = _fixture.CreateDbContext())
            {
                db.EmailOutboxMessages.Add(EmailOutboxMessage.CreatePending(
                    processingJob, userId, storeId, EmailCooldownPurpose.PasswordReset, stamp, DateTimeOffset.UtcNow.AddSeconds(-5)));
                await db.SaveChangesAsync();
            }
            var claimed = await processor.ClaimBatchAsync(1, CancellationToken.None);
            Assert.Single(claimed);
            var processingState = await ReadOutboxTimestampsAsync(processingJob);
            Assert.Equal((byte)EmailOutboxStatus.Processing, processingState.Status);
            Assert.Null(processingState.TerminalAtUtc);

            // 6. Expired Processing lease at MaxAttempts -> DeadLettered in ClaimBatchAsync sweep sets TerminalAtUtc
            await using (var db = _fixture.CreateDbContext())
            {
                db.EmailOutboxMessages.Add(EmailOutboxMessage.CreatePending(
                    expiredLeaseMaxAttemptsJob, userId, storeId, EmailCooldownPurpose.PasswordReset, stamp, DateTimeOffset.UtcNow.AddSeconds(-5)));
                await db.SaveChangesAsync();
            }
            await using (var conn = new SqlConnection(_fixture.ConnectionString))
            {
                await conn.OpenAsync();
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    UPDATE dbo.EmailOutboxMessages
                    SET Status = 2, AttemptCount = 2, ClaimToken = NEWID(), LeaseExpiresAtUtc = DATEADD(SECOND, -10, SYSUTCDATETIME())
                    WHERE Id = @Id;
                    """;
                cmd.Parameters.AddWithValue("@Id", expiredLeaseMaxAttemptsJob);
                await cmd.ExecuteNonQueryAsync();
            }
            await processor.ClaimBatchAsync(5, CancellationToken.None);
            var expiredSweepState = await ReadOutboxTimestampsAsync(expiredLeaseMaxAttemptsJob);
            Assert.Equal((byte)EmailOutboxStatus.DeadLettered, expiredSweepState.Status);
            Assert.NotNull(expiredSweepState.DeadLetteredAtUtc);
            Assert.NotNull(expiredSweepState.TerminalAtUtc);
            Assert.Equal(expiredSweepState.DeadLetteredAtUtc, expiredSweepState.TerminalAtUtc);
        }
        finally
        {
            await CleanupAsync([storeId], [userId]);
        }
    }

    [Fact]
    public async Task RET02_ExactRetentionBoundaries_Respects30And90DayCutoffs()
    {
        await using var factory = CreateFactory(new ConfigurableEmailSender());
        var retention = factory.Services.GetRequiredService<EmailOutboxRetentionProcessor>();
        var userId = Guid.NewGuid();

        DateTimeOffset sqlNow;
        await using (var conn = new SqlConnection(_fixture.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT CAST(TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00') AS datetimeoffset(3));";
            sqlNow = (DateTimeOffset)(await cmd.ExecuteScalarAsync())!;
        }

        var completed29d = Guid.NewGuid();
        var completed30d = Guid.NewGuid();
        var cancelled29d = Guid.NewGuid();
        var cancelled30d = Guid.NewGuid();
        var dlq89d = Guid.NewGuid();
        var dlq90d = Guid.NewGuid();

        var ids = new[] { completed29d, completed30d, cancelled29d, cancelled30d, dlq89d, dlq90d };

        try
        {
            // Retained boundary: 29 days old (+1 minute buffer so SQL clock progression during test stays < 30 days)
            await InsertRawOutboxRowAsync(completed29d, userId, EmailOutboxStatus.Completed, sqlNow.AddDays(-35),
                completedAtUtc: sqlNow.AddDays(-29).AddMinutes(1), terminalAtUtc: sqlNow.AddDays(-29).AddMinutes(1));
            await InsertRawOutboxRowAsync(completed30d, userId, EmailOutboxStatus.Completed, sqlNow.AddDays(-35),
                completedAtUtc: sqlNow.AddDays(-30), terminalAtUtc: sqlNow.AddDays(-30));

            await InsertRawOutboxRowAsync(cancelled29d, userId, EmailOutboxStatus.Cancelled, sqlNow.AddDays(-35),
                terminalAtUtc: sqlNow.AddDays(-29).AddMinutes(1));
            await InsertRawOutboxRowAsync(cancelled30d, userId, EmailOutboxStatus.Cancelled, sqlNow.AddDays(-35),
                terminalAtUtc: sqlNow.AddDays(-30));

            await InsertRawOutboxRowAsync(dlq89d, userId, EmailOutboxStatus.DeadLettered, sqlNow.AddDays(-95),
                deadLetteredAtUtc: sqlNow.AddDays(-89).AddMinutes(1), terminalAtUtc: sqlNow.AddDays(-89).AddMinutes(1));
            await InsertRawOutboxRowAsync(dlq90d, userId, EmailOutboxStatus.DeadLettered, sqlNow.AddDays(-95),
                deadLetteredAtUtc: sqlNow.AddDays(-90), terminalAtUtc: sqlNow.AddDays(-90));

            var result = await retention.RunSweepAsync(CancellationToken.None);

            Assert.Equal(3, result.TotalDeleted);
            Assert.Equal(1, result.CompletedDeleted);
            Assert.Equal(1, result.CancelledDeleted);
            Assert.Equal(1, result.DeadLetteredDeleted);

            await using var db = _fixture.CreateDbContext();
            var remaining = await db.EmailOutboxMessages.AsNoTracking()
                .Where(m => ids.Contains(m.Id))
                .Select(m => m.Id)
                .ToListAsync();

            Assert.Contains(completed29d, remaining);
            Assert.DoesNotContain(completed30d, remaining);
            Assert.Contains(cancelled29d, remaining);
            Assert.DoesNotContain(cancelled30d, remaining);
            Assert.Contains(dlq89d, remaining);
            Assert.DoesNotContain(dlq90d, remaining);
        }
        finally
        {
            await using var db = _fixture.CreateDbContext();
            await db.EmailOutboxMessages.Where(m => ids.Contains(m.Id)).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task RET03_StatusIsolation_NeverDeletesPendingOrProcessingRegardlessOfAge()
    {
        await using var factory = CreateFactory(new ConfigurableEmailSender());
        var retention = factory.Services.GetRequiredService<EmailOutboxRetentionProcessor>();
        var userId = Guid.NewGuid();
        var veryOld = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);

        var pendingId = Guid.NewGuid();
        var processingId = Guid.NewGuid();
        var completedExpiredId = Guid.NewGuid();
        var cancelledExpiredId = Guid.NewGuid();
        var dlqExpiredId = Guid.NewGuid();
        var ids = new[] { pendingId, processingId, completedExpiredId, cancelledExpiredId, dlqExpiredId };

        try
        {
            await InsertRawOutboxRowAsync(pendingId, userId, EmailOutboxStatus.Pending, veryOld, terminalAtUtc: null);
            await InsertRawOutboxRowAsync(processingId, userId, EmailOutboxStatus.Processing, veryOld, terminalAtUtc: null);
            await InsertRawOutboxRowAsync(completedExpiredId, userId, EmailOutboxStatus.Completed, veryOld,
                completedAtUtc: veryOld, terminalAtUtc: veryOld);
            await InsertRawOutboxRowAsync(cancelledExpiredId, userId, EmailOutboxStatus.Cancelled, veryOld,
                terminalAtUtc: veryOld);
            await InsertRawOutboxRowAsync(dlqExpiredId, userId, EmailOutboxStatus.DeadLettered, veryOld,
                deadLetteredAtUtc: veryOld, terminalAtUtc: veryOld);

            var result = await retention.RunSweepAsync(CancellationToken.None);
            Assert.Equal(3, result.TotalDeleted);

            await using var db = _fixture.CreateDbContext();
            var remaining = await db.EmailOutboxMessages.AsNoTracking()
                .Where(m => ids.Contains(m.Id))
                .Select(m => m.Id)
                .ToListAsync();

            Assert.Equal(2, remaining.Count);
            Assert.Contains(pendingId, remaining);
            Assert.Contains(processingId, remaining);
        }
        finally
        {
            await using var db = _fixture.CreateDbContext();
            await db.EmailOutboxMessages.Where(m => ids.Contains(m.Id)).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task RET04_BoundedDeletion_Enforces500PerBatch5000PerSweepAndOldestFirst()
    {
        await using var factory = CreateFactory(new ConfigurableEmailSender());
        var retention = factory.Services.GetRequiredService<EmailOutboxRetentionProcessor>();
        var userId = Guid.NewGuid();
        const int totalSeeded = 5_200;
        var baseTime = DateTimeOffset.UtcNow.AddDays(-60);

        try
        {
            // Bulk seed 5,200 expired Completed rows with monotonically increasing TerminalAtUtc
            await using (var conn = new SqlConnection(_fixture.ConnectionString))
            {
                await conn.OpenAsync();
                var table = new DataTable();
                table.Columns.Add("Id", typeof(Guid));
                table.Columns.Add("UserId", typeof(Guid));
                table.Columns.Add("StoreId", typeof(Guid));
                table.Columns.Add("Purpose", typeof(byte));
                table.Columns.Add("SecurityStampHash", typeof(byte[]));
                table.Columns.Add("Status", typeof(byte));
                table.Columns.Add("CreatedAtUtc", typeof(DateTimeOffset));
                table.Columns.Add("NextAttemptAtUtc", typeof(DateTimeOffset));
                table.Columns.Add("AttemptCount", typeof(int));
                table.Columns.Add("CompletedAtUtc", typeof(DateTimeOffset));
                table.Columns.Add("TerminalAtUtc", typeof(DateTimeOffset));

                var hash = new byte[32];
                for (var i = 0; i < totalSeeded; i++)
                {
                    var ts = baseTime.AddSeconds(i);
                    table.Rows.Add(
                        Guid.NewGuid(),
                        userId,
                        DBNull.Value,
                        (byte)EmailCooldownPurpose.PasswordReset,
                        hash,
                        (byte)EmailOutboxStatus.Completed,
                        ts,
                        ts,
                        1,
                        ts,
                        ts);
                }

                using var bulk = new SqlBulkCopy(conn);
                bulk.DestinationTableName = "dbo.EmailOutboxMessages";
                foreach (DataColumn col in table.Columns)
                {
                    bulk.ColumnMappings.Add(col.ColumnName, col.ColumnName);
                }
                await bulk.WriteToServerAsync(table);
            }

            // Sweep 1: capped at 10 batches * 500 = 5,000 rows, oldest first
            var sweep1 = await retention.RunSweepAsync(CancellationToken.None);
            Assert.Equal(EmailOutboxRetentionSweepOutcome.Completed, sweep1.Outcome);
            Assert.Equal(EmailOutboxRetentionProcessor.MaxBatchesPerSweep, sweep1.BatchAttempts);
            Assert.Equal(EmailOutboxRetentionProcessor.MaxBatchesPerSweep, sweep1.BatchesWithDeletions);
            Assert.Equal(EmailOutboxRetentionProcessor.MaxRowsPerSweep, sweep1.TotalDeleted);
            Assert.Equal(EmailOutboxRetentionProcessor.MaxRowsPerSweep, sweep1.CompletedDeleted);

            await using (var db = _fixture.CreateDbContext())
            {
                var remaining = await db.EmailOutboxMessages.AsNoTracking()
                    .Where(m => m.UserId == userId)
                    .OrderBy(m => m.CompletedAtUtc)
                    .ToListAsync();
                Assert.Equal(200, remaining.Count);
                // Oldest remaining must be index 5000 (>= baseTime + 5000 seconds)
                Assert.True(remaining[0].CompletedAtUtc >= baseTime.AddSeconds(5000).AddMilliseconds(-5));
            }

            // Sweep 2: deletes remaining 200 in 1 batch
            var sweep2 = await retention.RunSweepAsync(CancellationToken.None);
            Assert.Equal(EmailOutboxRetentionSweepOutcome.Completed, sweep2.Outcome);
            Assert.Equal(1, sweep2.BatchAttempts);
            Assert.Equal(1, sweep2.BatchesWithDeletions);
            Assert.Equal(200, sweep2.TotalDeleted);

            await using (var db = _fixture.CreateDbContext())
            {
                Assert.Equal(0, await db.EmailOutboxMessages.CountAsync(m => m.UserId == userId));
            }
        }
        finally
        {
            await using var db = _fixture.CreateDbContext();
            await db.EmailOutboxMessages.Where(m => m.UserId == userId).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task RET05_MultiInstanceSafety_ConcurrentSweepsDoNotDoubleCountOrCorrupt()
    {
        await using var factoryA = CreateFactory(new ConfigurableEmailSender());
        await using var factoryB = CreateFactory(new ConfigurableEmailSender());
        var procA = factoryA.Services.GetRequiredService<EmailOutboxRetentionProcessor>();
        var procB = factoryB.Services.GetRequiredService<EmailOutboxRetentionProcessor>();
        var userId = Guid.NewGuid();
        const int totalSeeded = 1_500;
        var baseTime = DateTimeOffset.UtcNow.AddDays(-60);

        try
        {
            await using (var conn = new SqlConnection(_fixture.ConnectionString))
            {
                await conn.OpenAsync();
                var table = new DataTable();
                table.Columns.Add("Id", typeof(Guid));
                table.Columns.Add("UserId", typeof(Guid));
                table.Columns.Add("Purpose", typeof(byte));
                table.Columns.Add("SecurityStampHash", typeof(byte[]));
                table.Columns.Add("Status", typeof(byte));
                table.Columns.Add("CreatedAtUtc", typeof(DateTimeOffset));
                table.Columns.Add("NextAttemptAtUtc", typeof(DateTimeOffset));
                table.Columns.Add("AttemptCount", typeof(int));
                table.Columns.Add("CompletedAtUtc", typeof(DateTimeOffset));
                table.Columns.Add("TerminalAtUtc", typeof(DateTimeOffset));

                var hash = new byte[32];
                for (var i = 0; i < totalSeeded; i++)
                {
                    var ts = baseTime.AddSeconds(i);
                    table.Rows.Add(
                        Guid.NewGuid(),
                        userId,
                        (byte)EmailCooldownPurpose.PasswordReset,
                        hash,
                        (byte)EmailOutboxStatus.Completed,
                        ts,
                        ts,
                        1,
                        ts,
                        ts);
                }

                using var bulk = new SqlBulkCopy(conn);
                bulk.DestinationTableName = "dbo.EmailOutboxMessages";
                foreach (DataColumn col in table.Columns)
                {
                    bulk.ColumnMappings.Add(col.ColumnName, col.ColumnName);
                }
                await bulk.WriteToServerAsync(table);
            }

            var results = await Task.WhenAll(
                procA.RunSweepAsync(CancellationToken.None),
                procB.RunSweepAsync(CancellationToken.None));

            Assert.Equal(totalSeeded, results[0].TotalDeleted + results[1].TotalDeleted);
            await using (var db = _fixture.CreateDbContext())
            {
                Assert.Equal(0, await db.EmailOutboxMessages.CountAsync(m => m.UserId == userId));
            }

            // Explicit lock contention test: hold sp_getapplock on an external transaction
            var contestedRow = Guid.NewGuid();
            await InsertRawOutboxRowAsync(contestedRow, userId, EmailOutboxStatus.Completed, baseTime,
                completedAtUtc: baseTime, terminalAtUtc: baseTime);

            await using (var lockConn = new SqlConnection(_fixture.ConnectionString))
            {
                await lockConn.OpenAsync();
                await using var lockTx = await lockConn.BeginTransactionAsync();
                await using var lockCmd = lockConn.CreateCommand();
                lockCmd.Transaction = (SqlTransaction)lockTx;
                lockCmd.CommandType = CommandType.StoredProcedure;
                lockCmd.CommandText = "sys.sp_getapplock";
                lockCmd.Parameters.AddWithValue("@Resource", EmailOutboxRetentionProcessor.RetentionAppLockResource);
                lockCmd.Parameters.AddWithValue("@LockMode", "Exclusive");
                lockCmd.Parameters.AddWithValue("@LockOwner", "Transaction");
                lockCmd.Parameters.AddWithValue("@DbPrincipal", "public");
                lockCmd.Parameters.AddWithValue("@LockTimeout", 1000);
                await lockCmd.ExecuteNonQueryAsync();

                var contendedResult = await procA.RunSweepAsync(CancellationToken.None);
                Assert.True(contendedResult.LockContention);
                Assert.Equal(0, contendedResult.TotalDeleted);

                await lockTx.RollbackAsync();
            }

            // Contended row remains intact until lock is released, then is cleaned up
            var afterUnlock = await procA.RunSweepAsync(CancellationToken.None);
            Assert.False(afterUnlock.LockContention);
            Assert.Equal(1, afterUnlock.TotalDeleted);
        }
        finally
        {
            await using var db = _fixture.CreateDbContext();
            await db.EmailOutboxMessages.Where(m => m.UserId == userId).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task RET06_RetentionMigration_UpDownAndReapply_BackfillsAndPreservesActiveRows()
    {
        const string predecessor = "20261129102029_F06_AddEmailOutboxMessages";
        const string target = "20261129113438_F06_AddEmailOutboxRetention";

        await using var tempDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        var connStr = tempDb.TargetConnectionString;
        var dbOptions = new DbContextOptionsBuilder<RetailFlowDbContext>().UseSqlServer(connStr).Options;

        await using (var db = new RetailFlowDbContext(dbOptions))
        {
            await db.GetService<IMigrator>().MigrateAsync(predecessor);
        }

        var completedId = Guid.NewGuid();
        var dlqId = Guid.NewGuid();
        var cancelledId = Guid.NewGuid();
        var pendingId = Guid.NewGuid();
        var processingId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        var completedAt = new DateTimeOffset(2026, 10, 1, 12, 0, 0, TimeSpan.Zero);
        var dlqAt = new DateTimeOffset(2026, 9, 15, 8, 30, 0, TimeSpan.Zero);
        var createdAt = new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero);

        await using (var conn = new SqlConnection(connStr))
        {
            await conn.OpenAsync();
            await using var seedCmd = conn.CreateCommand();
            seedCmd.CommandText = """
                INSERT INTO dbo.EmailOutboxMessages
                    (Id, UserId, StoreId, Purpose, SecurityStampHash, Status, CreatedAtUtc, NextAttemptAtUtc, AttemptCount, CompletedAtUtc, DeadLetteredAtUtc)
                VALUES
                    (@CompletedId, @UserId, NULL, 1, 0x0101010101010101010101010101010101010101010101010101010101010101, 3, @CreatedAt, @CreatedAt, 1, @CompletedAt, NULL),
                    (@DlqId, @UserId, NULL, 1, 0x0101010101010101010101010101010101010101010101010101010101010101, 5, @CreatedAt, @CreatedAt, 5, NULL, @DlqAt),
                    (@CancelledId, @UserId, NULL, 1, 0x0101010101010101010101010101010101010101010101010101010101010101, 4, @CreatedAt, @CreatedAt, 1, NULL, NULL),
                    (@PendingId, @UserId, NULL, 1, 0x0101010101010101010101010101010101010101010101010101010101010101, 1, @CreatedAt, @CreatedAt, 0, NULL, NULL),
                    (@ProcessingId, @UserId, NULL, 1, 0x0101010101010101010101010101010101010101010101010101010101010101, 2, @CreatedAt, @CreatedAt, 1, NULL, NULL);
                """;
            seedCmd.Parameters.AddWithValue("@CompletedId", completedId);
            seedCmd.Parameters.AddWithValue("@DlqId", dlqId);
            seedCmd.Parameters.AddWithValue("@CancelledId", cancelledId);
            seedCmd.Parameters.AddWithValue("@PendingId", pendingId);
            seedCmd.Parameters.AddWithValue("@ProcessingId", processingId);
            seedCmd.Parameters.AddWithValue("@UserId", userId);
            seedCmd.Parameters.AddWithValue("@CreatedAt", createdAt);
            seedCmd.Parameters.AddWithValue("@CompletedAt", completedAt);
            seedCmd.Parameters.AddWithValue("@DlqAt", dlqAt);
            await seedCmd.ExecuteNonQueryAsync();
        }

        // Up to latest (retention migration)
        await using (var db = new RetailFlowDbContext(dbOptions))
        {
            await db.GetService<IMigrator>().MigrateAsync(target);
        }

        await using (var conn = new SqlConnection(connStr))
        {
            await conn.OpenAsync();
            await using var schemaCmd = conn.CreateCommand();
            schemaCmd.CommandText = """
                SELECT
                    CASE WHEN COL_LENGTH('dbo.EmailOutboxMessages', 'TerminalAtUtc') IS NOT NULL THEN 1 ELSE 0 END,
                    CASE WHEN OBJECT_ID('dbo.CK_EmailOutboxMessages_TerminalAtUtc', 'C') IS NOT NULL THEN 1 ELSE 0 END,
                    CASE WHEN EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.EmailOutboxMessages') AND name = 'IX_EmailOutboxMessages_Status_TerminalAtUtc_Id') THEN 1 ELSE 0 END;
                """;
            await using (var r = await schemaCmd.ExecuteReaderAsync())
            {
                Assert.True(await r.ReadAsync());
                Assert.Equal(1, r.GetInt32(0));
                Assert.Equal(1, r.GetInt32(1));
                Assert.Equal(1, r.GetInt32(2));
            }

            await using var dataCmd = conn.CreateCommand();
            dataCmd.CommandText = "SELECT Id, TerminalAtUtc FROM dbo.EmailOutboxMessages WHERE UserId = @UserId;";
            dataCmd.Parameters.AddWithValue("@UserId", userId);
            var map = new Dictionary<Guid, DateTimeOffset?>();
            await using (var r = await dataCmd.ExecuteReaderAsync())
            {
                while (await r.ReadAsync())
                {
                    map[r.GetGuid(0)] = r.IsDBNull(1) ? null : r.GetDateTimeOffset(1);
                }
            }

            Assert.Equal(completedAt, map[completedId]);
            Assert.Equal(dlqAt, map[dlqId]);
            Assert.NotNull(map[cancelledId]);
            Assert.True(map[cancelledId]!.Value > createdAt);
            Assert.Null(map[pendingId]);
            Assert.Null(map[processingId]);
        }

        // Down to predecessor: removes only retention schema additions, preserves table & rows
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
                    CASE WHEN COL_LENGTH('dbo.EmailOutboxMessages', 'TerminalAtUtc') IS NULL THEN 1 ELSE 0 END,
                    CASE WHEN OBJECT_ID('dbo.CK_EmailOutboxMessages_TerminalAtUtc', 'C') IS NULL THEN 1 ELSE 0 END,
                    CASE WHEN NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.EmailOutboxMessages') AND name = 'IX_EmailOutboxMessages_Status_TerminalAtUtc_Id') THEN 1 ELSE 0 END,
                    (SELECT COUNT(*) FROM dbo.EmailOutboxMessages WHERE UserId = @UserId);
                """;
            downCmd.Parameters.AddWithValue("@UserId", userId);
            await using var r = await downCmd.ExecuteReaderAsync();
            Assert.True(await r.ReadAsync());
            Assert.Equal(1, r.GetInt32(0));
            Assert.Equal(1, r.GetInt32(1));
            Assert.Equal(1, r.GetInt32(2));
            Assert.Equal(5, r.GetInt32(3));
        }

        // Reapply
        await using (var db = new RetailFlowDbContext(dbOptions))
        {
            await db.GetService<IMigrator>().MigrateAsync(target);
        }
    }

    private sealed class ManualTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset _utcNow = initialUtc;
        private readonly List<(TimerCallback Callback, object? State, DateTimeOffset DueAt, TimeSpan Period)> _timers = [];
        private readonly Lock _gate = new();

        public override DateTimeOffset GetUtcNow()
        {
            lock (_gate) { return _utcNow; }
        }

        public void Advance(TimeSpan delta)
        {
            List<(TimerCallback Callback, object? State)> toFire = [];
            lock (_gate)
            {
                _utcNow = _utcNow.Add(delta);
                for (var i = 0; i < _timers.Count; i++)
                {
                    var t = _timers[i];
                    if (t.DueAt <= _utcNow)
                    {
                        toFire.Add((t.Callback, t.State));
                        if (t.Period > TimeSpan.Zero && t.Period != Timeout.InfiniteTimeSpan)
                        {
                            _timers[i] = (t.Callback, t.State, _utcNow.Add(t.Period), t.Period);
                        }
                    }
                }
            }
            foreach (var item in toFire)
            {
                item.Callback(item.State);
            }
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            lock (_gate)
            {
                var dueAt = dueTime == Timeout.InfiniteTimeSpan ? DateTimeOffset.MaxValue : _utcNow.Add(dueTime);
                _timers.Add((callback, state, dueAt, period));
                return new ManualTimer(this, callback, state);
            }
        }

        private sealed class ManualTimer(ManualTimeProvider owner, TimerCallback callback, object? state) : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                lock (owner._gate)
                {
                    owner._timers.RemoveAll(t => t.Callback == callback && ReferenceEquals(t.State, state));
                    var dueAt = dueTime == Timeout.InfiniteTimeSpan ? DateTimeOffset.MaxValue : owner._utcNow.Add(dueTime);
                    owner._timers.Add((callback, state, dueAt, period));
                    return true;
                }
            }
            public void Dispose()
            {
                lock (owner._gate)
                {
                    owner._timers.RemoveAll(t => t.Callback == callback && ReferenceEquals(t.State, state));
                }
            }
            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }

    [Fact]
    public async Task RET07_RetentionBackgroundService_RunsAtStartupAndEvery24HoursWithoutTerminatingOnError()
    {
        var timeProvider = new ManualTimeProvider(new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero));
        var logs = new ConcurrentQueue<string>();
        await using var factory = CreateFactory(new ConfigurableEmailSender(), timeProvider: timeProvider)
            .WithWebHostBuilder(b => b.ConfigureLogging(l => l.AddProvider(new SimpleQueueLoggerProvider(logs))));

        var userId = Guid.NewGuid();
        var row1 = Guid.NewGuid();
        var row2 = Guid.NewGuid();
        var expired = DateTimeOffset.UtcNow.AddDays(-40);

        try
        {
            // Seed row1 BEFORE starting the WebApplicationFactory host
            await InsertRawOutboxRowAsync(row1, userId, EmailOutboxStatus.Completed, expired,
                completedAtUtc: expired, terminalAtUtc: expired);

            // Trigger normal WebApplicationFactory host startup without manually calling StartAsync/StopAsync
            using var client = factory.CreateClient();

            // Startup sweep deletes row1
            await WaitUntilAsync(async () =>
            {
                await using var db = _fixture.CreateDbContext();
                return await db.EmailOutboxMessages.CountAsync(m => m.Id == row1) == 0;
            });

            // Verify exactly one startup sweep ran (no duplicate sweep loop)
            await WaitUntilAsync(() => Task.FromResult(
                logs.Count(l => l.Contains("Audit: EmailOutboxRetentionSweepCompleted", StringComparison.Ordinal)) == 1));
            await Task.Delay(100);
            Assert.Equal(1, logs.Count(l => l.Contains("Audit: EmailOutboxRetentionSweepCompleted", StringComparison.Ordinal)));

            // Seed row2 and advance 24 hours -> second sweep deletes row2
            await InsertRawOutboxRowAsync(row2, userId, EmailOutboxStatus.Cancelled, expired, terminalAtUtc: expired);
            timeProvider.Advance(TimeSpan.FromHours(24));

            await WaitUntilAsync(async () =>
            {
                await using var db = _fixture.CreateDbContext();
                return await db.EmailOutboxMessages.CountAsync(m => m.Id == row2) == 0;
            });

            await WaitUntilAsync(() => Task.FromResult(
                logs.Count(l => l.Contains("Audit: EmailOutboxRetentionSweepCompleted", StringComparison.Ordinal)) == 2));
        }
        finally
        {
            await using var db = _fixture.CreateDbContext();
            await db.EmailOutboxMessages.Where(m => m.UserId == userId).ExecuteDeleteAsync();
        }

        // Verify sweep failure is caught and logged sanitized without terminating the host, and next 24h tick recovers
        var faultTimeProvider = new ManualTimeProvider(new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero));
        var faultLogs = new ConcurrentQueue<string>();
        var failOnce = new FailNextRetentionSqlInterceptor();
        var services = new ServiceCollection();
        services.AddLogging(l => l.AddProvider(new SimpleQueueLoggerProvider(faultLogs)));
        services.AddSingleton<TimeProvider>(faultTimeProvider);
        services.AddDbContext<RetailFlowDbContext>(opt =>
            opt.UseSqlServer(_fixture.ConnectionString).AddInterceptors(failOnce));
        services.AddSingleton<EmailOutboxRetentionProcessor>();
        services.AddSingleton<EmailOutboxRetentionBackgroundService>();

        await using var sp = services.BuildServiceProvider();
        var row3 = Guid.NewGuid();
        try
        {
            await InsertRawOutboxRowAsync(row3, userId, EmailOutboxStatus.Completed, expired,
                completedAtUtc: expired, terminalAtUtc: expired);

            var faultHosted = sp.GetRequiredService<EmailOutboxRetentionBackgroundService>();
            using var faultCts = new CancellationTokenSource();
            await faultHosted.StartAsync(faultCts.Token);

            await WaitUntilAsync(
                () => Task.FromResult(
                    faultLogs.Any(l => l.Contains("Audit: EmailOutboxRetentionSweepFailed", StringComparison.Ordinal)
                                    && l.Contains("ExceptionType=", StringComparison.Ordinal)
                                    && !l.Contains("Simulated retention SQL failure", StringComparison.Ordinal))),
                () => $"Logs observed: [{string.Join(" | ", faultLogs)}]");

            // Host survived; advancing 24h runs next sweep and deletes row3
            faultTimeProvider.Advance(TimeSpan.FromHours(24));
            await WaitUntilAsync(async () =>
            {
                await using var db = _fixture.CreateDbContext();
                return await db.EmailOutboxMessages.CountAsync(m => m.Id == row3) == 0;
            });

            await faultHosted.StopAsync(CancellationToken.None);
        }
        finally
        {
            await using var db = _fixture.CreateDbContext();
            await db.EmailOutboxMessages.Where(m => m.UserId == userId).ExecuteDeleteAsync();
        }
    }

    private sealed class FailNextRetentionSqlInterceptor
        : Microsoft.EntityFrameworkCore.Diagnostics.DbConnectionInterceptor
    {
        private int _failed;

        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult> ConnectionOpeningAsync(
            System.Data.Common.DbConnection connection,
            Microsoft.EntityFrameworkCore.Diagnostics.ConnectionEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            if (Interlocked.Exchange(ref _failed, 1) == 0)
            {
                throw new TimeoutException("Simulated retention SQL failure.");
            }
            return base.ConnectionOpeningAsync(connection, eventData, result, cancellationToken);
        }
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition, Func<string>? onTimeoutMessage = null)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            if (await condition())
            {
                return;
            }
            await Task.Delay(50);
        }
        Assert.Fail(onTimeoutMessage?.Invoke() ?? "Condition was not satisfied within timeout.");
    }

    [Fact]
    public async Task RET08_RetentionSweepLogging_RecordsOutcomeForZeroDeleteDeletionsAndLockContention()
    {
        var logs = new ConcurrentQueue<string>();
        var services = new ServiceCollection();
        services.AddLogging(l => l.AddProvider(new SimpleQueueLoggerProvider(logs)));
        services.AddDbContext<RetailFlowDbContext>(opt => opt.UseSqlServer(_fixture.ConnectionString));
        services.AddSingleton<EmailOutboxRetentionProcessor>();

        await using var sp = services.BuildServiceProvider();
        var processor = sp.GetRequiredService<EmailOutboxRetentionProcessor>();
        var userId = Guid.NewGuid();
        var expired35d = DateTimeOffset.UtcNow.AddDays(-35);
        var expired95d = DateTimeOffset.UtcNow.AddDays(-95);

        try
        {
            // 1. Zero-delete sweep logs NoEligibleRows
            var emptyResult = await processor.RunSweepAsync(CancellationToken.None);
            Assert.Equal(EmailOutboxRetentionSweepOutcome.NoEligibleRows, emptyResult.Outcome);
            Assert.Equal(1, emptyResult.BatchAttempts);
            Assert.Equal(0, emptyResult.BatchesWithDeletions);
            Assert.Equal(0, emptyResult.TotalDeleted);
            Assert.Contains(logs, l =>
                l.Contains("Audit: EmailOutboxRetentionSweepCompleted", StringComparison.Ordinal) &&
                l.Contains("Outcome=NoEligibleRows", StringComparison.Ordinal) &&
                l.Contains("BatchAttempts=1", StringComparison.Ordinal) &&
                l.Contains("BatchesWithDeletions=0", StringComparison.Ordinal) &&
                l.Contains("TotalDeleted=0", StringComparison.Ordinal));

            logs.Clear();

            // 2. Sweep with deletions logs Completed and exact per-status counts
            await InsertRawOutboxRowAsync(Guid.NewGuid(), userId, EmailOutboxStatus.Completed, expired35d,
                completedAtUtc: expired35d, terminalAtUtc: expired35d);
            await InsertRawOutboxRowAsync(Guid.NewGuid(), userId, EmailOutboxStatus.Cancelled, expired35d,
                terminalAtUtc: expired35d);
            await InsertRawOutboxRowAsync(Guid.NewGuid(), userId, EmailOutboxStatus.DeadLettered, expired95d,
                deadLetteredAtUtc: expired95d, terminalAtUtc: expired95d);

            var deletedResult = await processor.RunSweepAsync(CancellationToken.None);
            Assert.Equal(EmailOutboxRetentionSweepOutcome.Completed, deletedResult.Outcome);
            Assert.Equal(1, deletedResult.BatchAttempts);
            Assert.Equal(1, deletedResult.BatchesWithDeletions);
            Assert.Equal(3, deletedResult.TotalDeleted);
            Assert.Equal(1, deletedResult.CompletedDeleted);
            Assert.Equal(1, deletedResult.CancelledDeleted);
            Assert.Equal(1, deletedResult.DeadLetteredDeleted);
            Assert.Contains(logs, l =>
                l.Contains("Audit: EmailOutboxRetentionSweepCompleted", StringComparison.Ordinal) &&
                l.Contains("Outcome=Completed", StringComparison.Ordinal) &&
                l.Contains("BatchAttempts=1", StringComparison.Ordinal) &&
                l.Contains("BatchesWithDeletions=1", StringComparison.Ordinal) &&
                l.Contains("TotalDeleted=3", StringComparison.Ordinal) &&
                l.Contains("CompletedDeleted=1", StringComparison.Ordinal) &&
                l.Contains("CancelledDeleted=1", StringComparison.Ordinal) &&
                l.Contains("DeadLetteredDeleted=1", StringComparison.Ordinal));

            logs.Clear();

            // 3. Lock contention logs LockContention
            await using (var lockConn = new SqlConnection(_fixture.ConnectionString))
            {
                await lockConn.OpenAsync();
                await using var lockTx = await lockConn.BeginTransactionAsync();
                await using var lockCmd = lockConn.CreateCommand();
                lockCmd.Transaction = (SqlTransaction)lockTx;
                lockCmd.CommandType = CommandType.StoredProcedure;
                lockCmd.CommandText = "sys.sp_getapplock";
                lockCmd.Parameters.AddWithValue("@Resource", EmailOutboxRetentionProcessor.RetentionAppLockResource);
                lockCmd.Parameters.AddWithValue("@LockMode", "Exclusive");
                lockCmd.Parameters.AddWithValue("@LockOwner", "Transaction");
                lockCmd.Parameters.AddWithValue("@DbPrincipal", "public");
                lockCmd.Parameters.AddWithValue("@LockTimeout", 1000);
                await lockCmd.ExecuteNonQueryAsync();

                var contendedResult = await processor.RunSweepAsync(CancellationToken.None);
                Assert.Equal(EmailOutboxRetentionSweepOutcome.LockContention, contendedResult.Outcome);
                Assert.True(contendedResult.LockContention);
                Assert.Equal(1, contendedResult.BatchAttempts);
                Assert.Equal(0, contendedResult.BatchesWithDeletions);
                Assert.Equal(0, contendedResult.TotalDeleted);

                await lockTx.RollbackAsync();
            }

            Assert.Contains(logs, l => l.Contains("Audit: EmailOutboxRetentionLockFailed", StringComparison.Ordinal));
            Assert.Contains(logs, l =>
                l.Contains("Audit: EmailOutboxRetentionSweepCompleted", StringComparison.Ordinal) &&
                l.Contains("Outcome=LockContention", StringComparison.Ordinal) &&
                l.Contains("BatchAttempts=1", StringComparison.Ordinal) &&
                l.Contains("BatchesWithDeletions=0", StringComparison.Ordinal) &&
                l.Contains("TotalDeleted=0", StringComparison.Ordinal));
        }
        finally
        {
            await using var db = _fixture.CreateDbContext();
            await db.EmailOutboxMessages.Where(m => m.UserId == userId).ExecuteDeleteAsync();
        }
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
}
