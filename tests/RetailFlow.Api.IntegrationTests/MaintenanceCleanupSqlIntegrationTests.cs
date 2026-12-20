using System.Data;
using System.Data.Common;
using System.Security.Cryptography;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

using RetailFlow.Api.Hosting;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// SQL Server integration tests for bounded maintenance cleanup and predicate rechecks
/// when an eligible record is renewed or consumed between candidate selection and deletion.
/// </summary>
public sealed class MaintenanceCleanupSqlIntegrationTests : IClassFixture<CatalogSqlTestFixture>
{
    private readonly CatalogSqlTestFixture _fixture;

    public MaintenanceCleanupSqlIntegrationTests(CatalogSqlTestFixture fixture) =>
        _fixture = fixture;

    [Fact]
    public async Task SessionTicketCleanup_DeletesAtMostTenBatchesAndLeavesTheBacklog()
    {
        var (store, user) = await SeedIdentityScopeAsync();
        var prefix = $"session-cleanup-{Guid.NewGuid():N}";
        var now = DateTimeOffset.UtcNow;
        var expiredAt = now.AddMinutes(-2);

        try
        {
            await AddSessionTicketsAsync(store, user, prefix, 5_001, expiredAt, expiredAt);
            await AddSessionTicketsAsync(store, user, $"{prefix}-future", 1, now.AddHours(1), now.AddHours(1));

            await using (var db = _fixture.CreateDbContext())
            {
                var deleted = await MaintenanceBackgroundService.DeleteExpiredSessionTicketsAsync(
                    db,
                    now,
                    CancellationToken.None);

                Assert.Equal(
                    MaintenanceBackgroundService.SecurityTokenCleanupBatchSize *
                    MaintenanceBackgroundService.MaxSecurityTokenCleanupBatchesPerSweep,
                    deleted);
            }

            await using var verifyDb = _fixture.CreateDbContext();
            Assert.Equal(
                1,
                await verifyDb.SessionTickets.CountAsync(x =>
                    x.Key.StartsWith($"{prefix}-expired-", StringComparison.Ordinal)));
            Assert.Equal(
                1,
                await verifyDb.SessionTickets.CountAsync(x =>
                    x.Key.StartsWith($"{prefix}-future-future-", StringComparison.Ordinal)));
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task MfaChallengeCleanup_DeletesExpiredAndOldConsumedRowsAcrossBatches()
    {
        var (store, user) = await SeedIdentityScopeAsync();
        var cutoff = DateTimeOffset.UtcNow;

        try
        {
            await AddMfaChallengesAsync(
                store,
                user,
                expiredCount: 601,
                consumedCount: 600,
                cutoff);

            await using (var db = _fixture.CreateDbContext())
            {
                var deleted = await MaintenanceBackgroundService.DeleteExpiredMfaChallengesAsync(
                    db,
                    cutoff,
                    CancellationToken.None);

                Assert.Equal(1_201, deleted);
            }

            await using var verifyDb = _fixture.CreateDbContext();
            Assert.Equal(
                0,
                await verifyDb.MfaChallenges.CountAsync(x =>
                    x.ExpiresAtUtc <= cutoff ||
                    (x.ConsumedAtUtc != null && x.ConsumedAtUtc <= cutoff)));
            Assert.Equal(
                1,
                await verifyDb.MfaChallenges.CountAsync(x =>
                    x.Purpose == MfaChallenge.PurposeVerification &&
                    x.ExpiresAtUtc > cutoff &&
                    x.ConsumedAtUtc == null));
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task SessionTicketCleanup_RechecksExpiryAfterCandidateSelection()
    {
        var (store, user) = await SeedIdentityScopeAsync();
        var prefix = $"session-renew-race-{Guid.NewGuid():N}";
        var key = $"{prefix}-expired-00000";
        var now = DateTimeOffset.UtcNow;
        var expiredAt = now.AddMinutes(-2);
        var renewedUntil = now.AddHours(2);

        try
        {
            await AddSessionTicketsAsync(store, user, prefix, 1, expiredAt, expiredAt);

            var interceptor = new RenewSessionTicketBeforeDeleteInterceptor(
                _fixture.ConnectionString,
                key,
                renewedUntil);
            var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
                .UseSqlServer(_fixture.ConnectionString)
                .AddInterceptors(interceptor)
                .Options;

            await using (var db = new RetailFlowDbContext(options))
            {
                var deleted = await MaintenanceBackgroundService.DeleteExpiredSessionTicketsAsync(
                    db,
                    now,
                    CancellationToken.None);

                Assert.Equal(0, deleted);
            }

            Assert.Equal(1, interceptor.UpdatedRows);

            await using var verifyDb = _fixture.CreateDbContext();
            var renewed = await verifyDb.SessionTickets.SingleAsync(x => x.Key == key);
            Assert.True(renewed.ExpiresAtUtc > now);
            Assert.True(renewed.AbsoluteExpiresAtUtc > now);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task MfaChallengeCleanup_RechecksConsumptionStateAfterCandidateSelection()
    {
        var (store, user) = await SeedIdentityScopeAsync();
        var challengeId = Guid.NewGuid();
        var cutoff = DateTimeOffset.UtcNow;
        var renewedUntil = cutoff.AddHours(2);

        try
        {
            await AddMfaChallengesAsync(
                store,
                user,
                expiredCount: 1,
                consumedCount: 0,
                cutoff,
                specificExpiredId: challengeId);

            var interceptor = new UnconsumeMfaChallengeBeforeDeleteInterceptor(
                _fixture.ConnectionString,
                challengeId,
                renewedUntil);
            var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
                .UseSqlServer(_fixture.ConnectionString)
                .AddInterceptors(interceptor)
                .Options;

            await using (var db = new RetailFlowDbContext(options))
            {
                var deleted = await MaintenanceBackgroundService.DeleteExpiredMfaChallengesAsync(
                    db,
                    cutoff,
                    CancellationToken.None);

                Assert.Equal(0, deleted);
            }

            Assert.Equal(1, interceptor.UpdatedRows);

            await using var verifyDb = _fixture.CreateDbContext();
            var renewed = await verifyDb.MfaChallenges.SingleAsync(x => x.Id == challengeId);
            Assert.True(renewed.ExpiresAtUtc > cutoff);
            Assert.Null(renewed.ConsumedAtUtc);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    private async Task<(Store Store, RetailFlowIdentityUser User)> SeedIdentityScopeAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = DateTimeOffset.UtcNow;
        var store = Store.Create(
            Guid.NewGuid(),
            $"Maintenance Store {suffix}",
            $"maintenance-{suffix}",
            StoreType.Physical,
            StoreStatus.Active,
            now);
        var email = $"maintenance-{suffix}@example.test";
        var normalizedEmail = email.ToUpperInvariant();
        var user = new RetailFlowIdentityUser
        {
            Id = Guid.NewGuid(),
            StoreId = store.Id,
            UserName = email,
            NormalizedUserName = normalizedEmail,
            Email = email,
            NormalizedEmail = normalizedEmail,
            EmailConfirmed = true,
            DisplayName = "Maintenance Integration Test",
            IsActive = true,
            CreatedAtUtc = now,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };

        await using var db = _fixture.CreateDbContext();
        db.Stores.Add(store);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return (store, user);
    }

    private async Task AddSessionTicketsAsync(
        Store store,
        RetailFlowIdentityUser user,
        string prefix,
        int count,
        DateTimeOffset expiresAtUtc,
        DateTimeOffset absoluteExpiresAtUtc)
    {
        const int insertBatchSize = 250;
        var createdAtUtc = DateTimeOffset.UtcNow.AddDays(-1);
        var lastSeenAtUtc = expiresAtUtc < DateTimeOffset.UtcNow
            ? expiresAtUtc
            : DateTimeOffset.UtcNow;
        var keyType = expiresAtUtc > DateTimeOffset.UtcNow ? "future" : "expired";

        await using var db = _fixture.CreateDbContext();
        for (var offset = 0; offset < count; offset += insertBatchSize)
        {
            var batchCount = Math.Min(insertBatchSize, count - offset);
            var tickets = Enumerable.Range(offset, batchCount)
                .Select(index => SessionTicket.Create(
                    $"{prefix}-{keyType}-{index:D5}",
                    user.Id,
                    store.Id,
                    [0x01],
                    expiresAtUtc,
                    lastSeenAtUtc,
                    createdAtUtc,
                    absoluteExpiresAtUtc))
                .ToArray();

            db.SessionTickets.AddRange(tickets);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
        }
    }

    private async Task AddMfaChallengesAsync(
        Store store,
        RetailFlowIdentityUser user,
        int expiredCount,
        int consumedCount,
        DateTimeOffset cutoff,
        Guid? specificExpiredId = null)
    {
        const int insertBatchSize = 250;
        var createdAtUtc = cutoff.AddDays(-1);
        var expiredRows = expiredCount == 0
            ? Array.Empty<MfaChallenge>()
            : Enumerable.Range(0, expiredCount).Select(index => new MfaChallenge
            {
                Id = specificExpiredId.HasValue && index == 0 ? specificExpiredId.Value : Guid.NewGuid(),
                TokenHash = RandomNumberGenerator.GetBytes(32),
                UserId = user.Id,
                StoreId = store.Id,
                Purpose = MfaChallenge.PurposeVerification,
                CreatedAtUtc = createdAtUtc,
                ExpiresAtUtc = cutoff.AddMinutes(-1)
            }).ToArray();
        var consumedRows = Enumerable.Range(0, consumedCount).Select(_ => new MfaChallenge
        {
            Id = Guid.NewGuid(),
            TokenHash = RandomNumberGenerator.GetBytes(32),
            UserId = user.Id,
            StoreId = store.Id,
            Purpose = MfaChallenge.PurposeVerification,
            CreatedAtUtc = createdAtUtc,
            ExpiresAtUtc = cutoff.AddDays(1),
            ConsumedAtUtc = cutoff.AddMinutes(-1)
        }).ToArray();
        var liveRow = new MfaChallenge
        {
            Id = Guid.NewGuid(),
            TokenHash = RandomNumberGenerator.GetBytes(32),
            UserId = user.Id,
            StoreId = store.Id,
            Purpose = MfaChallenge.PurposeVerification,
            CreatedAtUtc = createdAtUtc,
            ExpiresAtUtc = cutoff.AddDays(1)
        };

        await using var db = _fixture.CreateDbContext();
        var rows = expiredRows.Concat(consumedRows).Append(liveRow).ToArray();
        for (var offset = 0; offset < rows.Length; offset += insertBatchSize)
        {
            db.MfaChallenges.AddRange(rows.Skip(offset).Take(insertBatchSize));
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
        }
    }

    private sealed class RenewSessionTicketBeforeDeleteInterceptor(
        string connectionString,
        string key,
        DateTimeOffset renewedUntil) : DbCommandInterceptor
    {
        private int _intercepted;

        public int UpdatedRows { get; private set; }

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.TrimStart().StartsWith("DELETE", StringComparison.OrdinalIgnoreCase) &&
                command.CommandText.Contains("SessionTickets", StringComparison.OrdinalIgnoreCase) &&
                Interlocked.CompareExchange(ref _intercepted, 1, 0) == 0)
            {
                await using var connection = new SqlConnection(connectionString);
                await connection.OpenAsync(cancellationToken);
                await using var update = connection.CreateCommand();
                update.CommandText = """
                    UPDATE dbo.SessionTickets
                    SET ExpiresAtUtc = @expiresAtUtc,
                        AbsoluteExpiresAtUtc = @absoluteExpiresAtUtc
                    WHERE [Key] = @key;
                    """;
                update.Parameters.Add(new SqlParameter("@expiresAtUtc", SqlDbType.DateTimeOffset) { Value = renewedUntil });
                update.Parameters.Add(new SqlParameter("@absoluteExpiresAtUtc", SqlDbType.DateTimeOffset) { Value = renewedUntil });
                update.Parameters.Add(new SqlParameter("@key", SqlDbType.NVarChar, 256) { Value = key });
                UpdatedRows = await update.ExecuteNonQueryAsync(cancellationToken);
            }

            return result;
        }
    }

    private sealed class UnconsumeMfaChallengeBeforeDeleteInterceptor(
        string connectionString,
        Guid challengeId,
        DateTimeOffset renewedUntil) : DbCommandInterceptor
    {
        private int _intercepted;

        public int UpdatedRows { get; private set; }

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.TrimStart().StartsWith("DELETE", StringComparison.OrdinalIgnoreCase) &&
                command.CommandText.Contains("MfaChallenges", StringComparison.OrdinalIgnoreCase) &&
                Interlocked.CompareExchange(ref _intercepted, 1, 0) == 0)
            {
                await using var connection = new SqlConnection(connectionString);
                await connection.OpenAsync(cancellationToken);
                await using var update = connection.CreateCommand();
                update.CommandText = """
                    UPDATE dbo.MfaChallenges
                    SET ExpiresAtUtc = @expiresAtUtc,
                        ConsumedAtUtc = NULL
                    WHERE Id = @id;
                    """;
                update.Parameters.Add(new SqlParameter("@expiresAtUtc", SqlDbType.DateTimeOffset) { Value = renewedUntil });
                update.Parameters.Add(new SqlParameter("@id", SqlDbType.UniqueIdentifier) { Value = challengeId });
                UpdatedRows = await update.ExecuteNonQueryAsync(cancellationToken);
            }

            return result;
        }
    }
}
