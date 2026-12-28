using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RetailFlow.Application.Notifications;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Notifications;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Notifications;

internal sealed record ClaimedNotificationOutboxEvent(
    Guid Id,
    Guid StoreId,
    MerchantNotificationEventType EventType,
    int PayloadVersion,
    string AggregateType,
    Guid AggregateId,
    string PayloadJson,
    string DeduplicationKey,
    int AttemptCount,
    Guid ClaimToken);

public sealed class MerchantNotificationOutboxProcessor
{
    internal const string ClaimAppLockResource = "RetailFlow:MerchantNotificationOutbox:Claim";
    internal const string RetentionAppLockResource = "RetailFlow:MerchantNotificationOutbox:Retention";
    internal const int ClaimAppLockTimeoutMilliseconds = 1000;
    internal const int RetentionBatchSize = 500;
    internal const int RetentionMaxBatchesPerSweep = 10;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly MerchantNotificationOutboxOptions _options;
    private readonly ILogger<MerchantNotificationOutboxProcessor> _logger;

    public MerchantNotificationOutboxProcessor(
        IServiceScopeFactory scopeFactory,
        IOptions<MerchantNotificationOutboxOptions> options,
        ILogger<MerchantNotificationOutboxProcessor> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<int> ProcessDueBatchAsync(CancellationToken stoppingToken)
    {
        var claimed = await ClaimBatchAsync(_options.BatchSize, stoppingToken);
        if (claimed.Count == 0)
        {
            return 0;
        }

        foreach (var ev in claimed)
        {
            await ProcessClaimedEventAsync(ev, stoppingToken);
        }

        return claimed.Count;
    }

    internal async Task<IReadOnlyList<ClaimedNotificationOutboxEvent>> ClaimBatchAsync(
        int maxToClaim,
        CancellationToken cancellationToken)
    {
        if (maxToClaim <= 0)
        {
            return [];
        }

        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

        await using var tx = await db.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken);

        var dbTransaction = tx.GetDbTransaction();
        var connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await db.Database.OpenConnectionAsync(cancellationToken);
        }

        var lockResult = await AcquireClaimAppLockAsync(connection, dbTransaction, cancellationToken);
        if (lockResult < 0)
        {
            await tx.RollbackAsync(cancellationToken);
            _logger.LogWarning(
                "Audit: NotificationOutboxClaimLockFailed ReasonCode={ReasonCode}",
                $"AppLockResult_{lockResult}");
            return [];
        }

        var sqlNow = await ReadSqlServerUtcNowAsync(connection, dbTransaction, cancellationToken);
        var leaseExpiresAtUtc = sqlNow.AddSeconds(_options.LeaseSeconds);

        await using (var dlqCmd = connection.CreateCommand())
        {
            dlqCmd.Transaction = dbTransaction;
            dlqCmd.CommandType = CommandType.Text;
            dlqCmd.CommandText = """
                UPDATE dbo.MerchantNotificationOutboxMessages
                SET Status = @DeadLetteredStatus,
                    DeadLetteredAtUtc = @SqlNow,
                    TerminalAtUtc = @SqlNow,
                    ClaimToken = NULL,
                    LeaseExpiresAtUtc = NULL,
                    LastFailureCode = COALESCE(LastFailureCode, N'LeaseExpiredMaxAttemptsReached')
                WHERE ((Status = @ProcessingStatus AND LeaseExpiresAtUtc <= @SqlNow)
                    OR (Status = @PendingStatus AND NextAttemptAtUtc <= @SqlNow))
                  AND AttemptCount >= @MaxAttempts;
                """;
            dlqCmd.Parameters.Add(new SqlParameter("@DeadLetteredStatus", SqlDbType.TinyInt) { Value = (byte)MerchantNotificationOutboxStatus.DeadLettered });
            dlqCmd.Parameters.Add(new SqlParameter("@ProcessingStatus", SqlDbType.TinyInt) { Value = (byte)MerchantNotificationOutboxStatus.Processing });
            dlqCmd.Parameters.Add(new SqlParameter("@PendingStatus", SqlDbType.TinyInt) { Value = (byte)MerchantNotificationOutboxStatus.Pending });
            dlqCmd.Parameters.Add(new SqlParameter("@SqlNow", SqlDbType.DateTimeOffset) { Value = sqlNow });
            dlqCmd.Parameters.Add(new SqlParameter("@MaxAttempts", SqlDbType.Int) { Value = _options.MaxAttempts });
            await dlqCmd.ExecuteNonQueryAsync(cancellationToken);
        }

        var candidates = new List<(Guid Id, Guid StoreId, MerchantNotificationEventType EventType, int PayloadVersion, string AggregateType, Guid AggregateId, string PayloadJson, string DeduplicationKey, int AttemptCount)>();
        await using (var selectCmd = connection.CreateCommand())
        {
            selectCmd.Transaction = dbTransaction;
            selectCmd.CommandType = CommandType.Text;
            selectCmd.CommandText = """
                SELECT TOP (@MaxCount)
                    Id, StoreId, EventType, PayloadVersion, AggregateType, AggregateId, PayloadJson, DeduplicationKey, AttemptCount
                FROM dbo.MerchantNotificationOutboxMessages
                WHERE ((Status = @PendingStatus AND NextAttemptAtUtc <= @SqlNow)
                    OR (Status = @ProcessingStatus AND LeaseExpiresAtUtc <= @SqlNow))
                  AND AttemptCount < @MaxAttempts
                ORDER BY NextAttemptAtUtc ASC, CreatedAtUtc ASC, Id ASC;
                """;
            selectCmd.Parameters.Add(new SqlParameter("@MaxCount", SqlDbType.Int) { Value = maxToClaim });
            selectCmd.Parameters.Add(new SqlParameter("@PendingStatus", SqlDbType.TinyInt) { Value = (byte)MerchantNotificationOutboxStatus.Pending });
            selectCmd.Parameters.Add(new SqlParameter("@ProcessingStatus", SqlDbType.TinyInt) { Value = (byte)MerchantNotificationOutboxStatus.Processing });
            selectCmd.Parameters.Add(new SqlParameter("@SqlNow", SqlDbType.DateTimeOffset) { Value = sqlNow });
            selectCmd.Parameters.Add(new SqlParameter("@MaxAttempts", SqlDbType.Int) { Value = _options.MaxAttempts });

            await using var reader = await selectCmd.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                candidates.Add((
                    reader.GetGuid(0),
                    reader.GetGuid(1),
                    (MerchantNotificationEventType)reader.GetByte(2),
                    reader.GetInt32(3),
                    reader.GetString(4),
                    reader.GetGuid(5),
                    reader.GetString(6),
                    reader.GetString(7),
                    reader.GetInt32(8)));
            }
        }

        if (candidates.Count == 0)
        {
            await tx.CommitAsync(cancellationToken);
            return [];
        }

        var results = new List<ClaimedNotificationOutboxEvent>(candidates.Count);
        foreach (var c in candidates)
        {
            var claimToken = Guid.NewGuid();
            var nextAttemptCount = c.AttemptCount + 1;
            await using var claimCmd = connection.CreateCommand();
            claimCmd.Transaction = dbTransaction;
            claimCmd.CommandType = CommandType.Text;
            claimCmd.CommandText = """
                UPDATE dbo.MerchantNotificationOutboxMessages
                SET Status = @ProcessingStatus,
                    AttemptCount = @AttemptCount,
                    ClaimToken = @ClaimToken,
                    LeaseExpiresAtUtc = @LeaseExpiresAtUtc
                WHERE Id = @Id
                  AND ((Status = @PendingStatus AND NextAttemptAtUtc <= @SqlNow)
                    OR (Status = @ProcessingStatus AND LeaseExpiresAtUtc <= @SqlNow));
                """;
            claimCmd.Parameters.Add(new SqlParameter("@ProcessingStatus", SqlDbType.TinyInt) { Value = (byte)MerchantNotificationOutboxStatus.Processing });
            claimCmd.Parameters.Add(new SqlParameter("@PendingStatus", SqlDbType.TinyInt) { Value = (byte)MerchantNotificationOutboxStatus.Pending });
            claimCmd.Parameters.Add(new SqlParameter("@AttemptCount", SqlDbType.Int) { Value = nextAttemptCount });
            claimCmd.Parameters.Add(new SqlParameter("@ClaimToken", SqlDbType.UniqueIdentifier) { Value = claimToken });
            claimCmd.Parameters.Add(new SqlParameter("@LeaseExpiresAtUtc", SqlDbType.DateTimeOffset) { Value = leaseExpiresAtUtc });
            claimCmd.Parameters.Add(new SqlParameter("@Id", SqlDbType.UniqueIdentifier) { Value = c.Id });
            claimCmd.Parameters.Add(new SqlParameter("@SqlNow", SqlDbType.DateTimeOffset) { Value = sqlNow });

            var rows = await claimCmd.ExecuteNonQueryAsync(cancellationToken);
            if (rows == 1)
            {
                results.Add(new ClaimedNotificationOutboxEvent(
                    c.Id,
                    c.StoreId,
                    c.EventType,
                    c.PayloadVersion,
                    c.AggregateType,
                    c.AggregateId,
                    c.PayloadJson,
                    c.DeduplicationKey,
                    nextAttemptCount,
                    claimToken));
            }
        }

        await tx.CommitAsync(cancellationToken);
        return results;
    }

    internal async Task ProcessClaimedEventAsync(
        ClaimedNotificationOutboxEvent ev,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

        try
        {
            var (severity, resourceType, titleKey, bodyKey) = ResolveTemplate(ev.EventType);

            // Validate structured JSON before persisting inbox notifications.
            using (JsonDocument.Parse(ev.PayloadJson)) { }

            // Derive eligible store recipients server-side from active StoreMemberships and active parent Account membership.
            // Revoked or suspended members receive zero new notifications.
            var recipientIds = await (
                from sm in db.StoreMemberships.AsNoTracking()
                join mam in db.MerchantAccountMemberships.AsNoTracking() on sm.MerchantAccountMembershipId equals mam.Id
                join ma in db.MerchantAccounts.AsNoTracking() on mam.MerchantAccountId equals ma.Id
                join u in db.Users.AsNoTracking() on mam.UserId equals u.Id
                where sm.StoreId == ev.StoreId
                      && sm.Status == MembershipStatus.Active
                      && mam.Status == MembershipStatus.Active
                      && ma.Status == MerchantAccountStatus.Active
                      && u.IsActive
                select u.Id)
                .Distinct()
                .ToListAsync(cancellationToken);

            var now = DateTimeOffset.UtcNow;
            if (recipientIds.Count > 0)
            {
                // Resolve inbox deduplication for the whole event in one query, not one AnyAsync per recipient.
                var existingRecipientIds = await db.MerchantNotifications
                    .AsNoTracking()
                    .Where(n => n.StoreId == ev.StoreId
                        && recipientIds.Contains(n.RecipientUserId)
                        && n.DeduplicationKey == ev.DeduplicationKey)
                    .Select(n => n.RecipientUserId)
                    .ToHashSetAsync(cancellationToken);

                var pendingNotifications = recipientIds
                    .Where(recipientId => !existingRecipientIds.Contains(recipientId))
                    .Select(recipientId => MerchantNotification.Create(
                        Guid.NewGuid(),
                        ev.StoreId,
                        recipientId,
                        ev.Id,
                        ev.EventType,
                        severity,
                        resourceType,
                        ev.AggregateId,
                        titleKey,
                        bodyKey,
                        ev.PayloadJson,
                        ev.DeduplicationKey,
                        now))
                    .ToArray();

                if (pendingNotifications.Length > 0)
                {
                    db.MerchantNotifications.AddRange(pendingNotifications);
                    try
                    {
                        // EF Core batches the inserts into SaveChanges commands instead of one save per recipient.
                        await db.SaveChangesAsync(cancellationToken);
                    }
                    catch (DbUpdateException ex) when (IsUniqueInboxViolation(ex))
                    {
                        // A concurrent lease recovery may have inserted some recipients after the batch read.
                        // Re-read once, then use the prior per-recipient unique-key guard only for the race remainder.
                        db.ChangeTracker.Clear();
                        var pendingRecipientIds = pendingNotifications
                            .Select(notification => notification.RecipientUserId)
                            .ToArray();
                        var persistedRecipientIds = await db.MerchantNotifications
                            .AsNoTracking()
                            .Where(n => n.StoreId == ev.StoreId
                                && pendingRecipientIds.Contains(n.RecipientUserId)
                                && n.DeduplicationKey == ev.DeduplicationKey)
                            .Select(n => n.RecipientUserId)
                            .ToHashSetAsync(cancellationToken);

                        foreach (var notification in pendingNotifications
                                     .Where(n => !persistedRecipientIds.Contains(n.RecipientUserId)))
                        {
                            db.MerchantNotifications.Add(notification);
                            try
                            {
                                await db.SaveChangesAsync(cancellationToken);
                            }
                            catch (DbUpdateException retryException) when (IsUniqueInboxViolation(retryException))
                            {
                                // Another worker won the race for this recipient; keep at-least-once delivery idempotent.
                                db.Entry(notification).State = EntityState.Detached;
                            }
                        }
                    }
                }
            }

            await MarkCompletedAsync(db, ev, now, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(
                ex,
                "Audit: NotificationOutboxDispatchFailed OutboxEventId={OutboxEventId} StoreId={StoreId} Attempt={Attempt}",
                ev.Id,
                ev.StoreId,
                ev.AttemptCount);

            await MarkRetryOrDeadLetterAsync(db, ev, ex.GetType().Name, DateTimeOffset.UtcNow, cancellationToken);
        }
    }

    public async Task<int> CleanupExpiredAsync(DateTimeOffset utcNow, CancellationToken cancellationToken = default)
    {
        var cutoff = utcNow.ToUniversalTime().AddDays(-Math.Max(1, _options.RetentionDays));
        var totalDeleted = 0;

        for (var batch = 0; batch < RetentionMaxBatchesPerSweep; batch++)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            await using var tx = await db.Database.BeginTransactionAsync(
                IsolationLevel.ReadCommitted,
                cancellationToken);

            var connection = db.Database.GetDbConnection();
            if (connection.State != ConnectionState.Open)
            {
                await db.Database.OpenConnectionAsync(cancellationToken);
            }

            var lockResult = await AcquireAppLockAsync(
                connection,
                tx.GetDbTransaction(),
                RetentionAppLockResource,
                cancellationToken);
            if (lockResult < 0)
            {
                await tx.RollbackAsync(cancellationToken);
                _logger.LogWarning(
                    "Audit: NotificationOutboxRetentionLockFailed ReasonCode={ReasonCode}",
                    $"AppLockResult_{lockResult}");
                break;
            }

            var batchIds = await db.MerchantNotificationOutboxMessages
                .AsNoTracking()
                .Where(m => m.TerminalAtUtc != null
                            && m.TerminalAtUtc <= cutoff
                            && (m.Status == MerchantNotificationOutboxStatus.Completed
                                || m.Status == MerchantNotificationOutboxStatus.Cancelled
                                || m.Status == MerchantNotificationOutboxStatus.DeadLettered))
                .OrderBy(m => m.TerminalAtUtc)
                .ThenBy(m => m.Id)
                .Select(m => m.Id)
                .Take(RetentionBatchSize)
                .ToListAsync(cancellationToken);

            if (batchIds.Count == 0)
            {
                await tx.CommitAsync(cancellationToken);
                break;
            }

            var deleted = await db.MerchantNotificationOutboxMessages
                .Where(m => batchIds.Contains(m.Id)
                            && m.TerminalAtUtc != null
                            && m.TerminalAtUtc <= cutoff
                            && (m.Status == MerchantNotificationOutboxStatus.Completed
                                || m.Status == MerchantNotificationOutboxStatus.Cancelled
                                || m.Status == MerchantNotificationOutboxStatus.DeadLettered))
                .ExecuteDeleteAsync(cancellationToken);

            await tx.CommitAsync(cancellationToken);
            totalDeleted += deleted;

            if (batchIds.Count < RetentionBatchSize)
            {
                break;
            }
        }

        return totalDeleted;
    }

    private static (
        MerchantNotificationSeverity Severity,
        string ResourceType,
        string TitleKey,
        string BodyKey) ResolveTemplate(MerchantNotificationEventType eventType) => eventType switch
        {
            MerchantNotificationEventType.NewOrderPlaced => (
                MerchantNotificationSeverity.Info,
                "order",
                "notifications.newOrder.title",
                "notifications.newOrder.body"),
            MerchantNotificationEventType.OrderCancelledByCustomer => (
                MerchantNotificationSeverity.Warning,
                "order",
                "notifications.orderCancelled.title",
                "notifications.orderCancelled.body"),
            MerchantNotificationEventType.DeliveryFailed => (
                MerchantNotificationSeverity.Critical,
                "order",
                "notifications.deliveryFailed.title",
                "notifications.deliveryFailed.body"),
            MerchantNotificationEventType.CodPaymentCollected => (
                MerchantNotificationSeverity.Info,
                "order",
                "notifications.codCollected.title",
                "notifications.codCollected.body"),
            MerchantNotificationEventType.OrderReservationExpired => (
                MerchantNotificationSeverity.Warning,
                "order",
                "notifications.reservationExpired.title",
                "notifications.reservationExpired.body"),
            _ => throw new InvalidOperationException($"Unsupported event type {eventType}.")
        };

    private static async Task MarkCompletedAsync(
        RetailFlowDbContext db,
        ClaimedNotificationOutboxEvent ev,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await db.MerchantNotificationOutboxMessages
            .Where(m => m.Id == ev.Id && m.ClaimToken == ev.ClaimToken)
            .ExecuteUpdateAsync(s => s
                .SetProperty(m => m.Status, MerchantNotificationOutboxStatus.Completed)
                .SetProperty(m => m.CompletedAtUtc, now)
                .SetProperty(m => m.TerminalAtUtc, now)
                .SetProperty(m => m.ClaimToken, (Guid?)null)
                .SetProperty(m => m.LeaseExpiresAtUtc, (DateTimeOffset?)null),
                cancellationToken);
    }

    private async Task MarkRetryOrDeadLetterAsync(
        RetailFlowDbContext db,
        ClaimedNotificationOutboxEvent ev,
        string failureCode,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var truncatedCode = failureCode.Length > MerchantNotificationOutboxMessage.MaxFailureCodeLength
            ? failureCode[..MerchantNotificationOutboxMessage.MaxFailureCodeLength]
            : failureCode;

        if (ev.AttemptCount >= _options.MaxAttempts)
        {
            await db.MerchantNotificationOutboxMessages
                .Where(m => m.Id == ev.Id && m.ClaimToken == ev.ClaimToken)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(m => m.Status, MerchantNotificationOutboxStatus.DeadLettered)
                    .SetProperty(m => m.DeadLetteredAtUtc, now)
                    .SetProperty(m => m.TerminalAtUtc, now)
                    .SetProperty(m => m.ClaimToken, (Guid?)null)
                    .SetProperty(m => m.LeaseExpiresAtUtc, (DateTimeOffset?)null)
                    .SetProperty(m => m.LastFailureCode, truncatedCode),
                    cancellationToken);
            return;
        }

        var backoffSeconds = Math.Min(300, 10 * (int)Math.Pow(2, Math.Max(0, ev.AttemptCount - 1)));
        var nextAttempt = now.AddSeconds(backoffSeconds);

        await db.MerchantNotificationOutboxMessages
            .Where(m => m.Id == ev.Id && m.ClaimToken == ev.ClaimToken)
            .ExecuteUpdateAsync(s => s
                .SetProperty(m => m.Status, MerchantNotificationOutboxStatus.Pending)
                .SetProperty(m => m.NextAttemptAtUtc, nextAttempt)
                .SetProperty(m => m.ClaimToken, (Guid?)null)
                .SetProperty(m => m.LeaseExpiresAtUtc, (DateTimeOffset?)null)
                .SetProperty(m => m.LastFailureCode, truncatedCode),
                cancellationToken);
    }

    private static bool IsUniqueInboxViolation(DbUpdateException ex)
    {
        var msg = ex.InnerException?.Message ?? ex.Message;
        return msg.Contains("UX_MerchantNotifications_StoreId_Recipient_DeduplicationKey", StringComparison.OrdinalIgnoreCase)
               || (ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2601 || sqlEx.Number == 2627));
    }

    private static Task<int> AcquireClaimAppLockAsync(
        System.Data.Common.DbConnection connection,
        System.Data.Common.DbTransaction transaction,
        CancellationToken cancellationToken)
        => AcquireAppLockAsync(connection, transaction, ClaimAppLockResource, cancellationToken);

    private static async Task<int> AcquireAppLockAsync(
        System.Data.Common.DbConnection connection,
        System.Data.Common.DbTransaction transaction,
        string resourceName,
        CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.CommandText = "sys.sp_getapplock";

        cmd.Parameters.Add(new SqlParameter("@Resource", SqlDbType.NVarChar, 255) { Value = resourceName });
        cmd.Parameters.Add(new SqlParameter("@LockMode", SqlDbType.NVarChar, 32) { Value = "Exclusive" });
        cmd.Parameters.Add(new SqlParameter("@LockOwner", SqlDbType.NVarChar, 32) { Value = "Transaction" });
        cmd.Parameters.Add(new SqlParameter("@LockTimeout", SqlDbType.Int) { Value = ClaimAppLockTimeoutMilliseconds });
        cmd.Parameters.Add(new SqlParameter("@DbPrincipal", SqlDbType.NVarChar, 128) { Value = "public" });
        var resultParam = new SqlParameter("@Result", SqlDbType.Int) { Direction = ParameterDirection.ReturnValue };
        cmd.Parameters.Add(resultParam);

        await cmd.ExecuteNonQueryAsync(cancellationToken);
        return resultParam.Value is int i ? i : -999;
    }

    private static async Task<DateTimeOffset> ReadSqlServerUtcNowAsync(
        System.Data.Common.DbConnection connection,
        System.Data.Common.DbTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandType = CommandType.Text;
        cmd.CommandText = "SELECT SYSUTCDATETIME();";
        var result = await cmd.ExecuteScalarAsync(cancellationToken);
        return new DateTimeOffset(Convert.ToDateTime(result), TimeSpan.Zero);
    }
}
