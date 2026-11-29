using System.Data;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Identity;

public enum EmailOutboxRetentionSweepOutcome
{
    NoEligibleRows = 0,
    Completed = 1,
    LockContention = 2
}

public sealed record EmailOutboxRetentionSweepResult(
    int BatchAttempts,
    int BatchesWithDeletions,
    int TotalDeleted,
    int CompletedDeleted,
    int CancelledDeleted,
    int DeadLetteredDeleted,
    EmailOutboxRetentionSweepOutcome Outcome)
{
    public bool LockContention => Outcome == EmailOutboxRetentionSweepOutcome.LockContention;
}

/// <summary>
/// Bounded, multi-instance-safe retention cleanup for terminal <see cref="EmailOutboxMessage"/> rows.
/// Enforces the Project Owner approved 30-day (Completed/Cancelled) and 90-day (DeadLettered) retention policy.
/// </summary>
public sealed class EmailOutboxRetentionProcessor
{
    public const int CompletedRetentionDays = 30;
    public const int CancelledRetentionDays = 30;
    public const int DeadLetteredRetentionDays = 90;
    public const int BatchSize = 500;
    public const int MaxBatchesPerSweep = 10;
    public const int MaxRowsPerSweep = BatchSize * MaxBatchesPerSweep;
    public const string RetentionAppLockResource = "RetailFlow:EmailOutbox:Retention";
    private const int RetentionAppLockTimeoutMilliseconds = 1000;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<EmailOutboxRetentionProcessor> _logger;

    public EmailOutboxRetentionProcessor(
        IServiceScopeFactory scopeFactory,
        ILogger<EmailOutboxRetentionProcessor> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task<EmailOutboxRetentionSweepResult> RunSweepAsync(CancellationToken cancellationToken)
    {
        var batchAttempts = 0;
        var batchesWithDeletions = 0;
        var completedDeleted = 0;
        var cancelledDeleted = 0;
        var deadLetteredDeleted = 0;
        var lockContention = false;

        for (var batch = 0; batch < MaxBatchesPerSweep; batch++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            batchAttempts++;
            var batchResult = await DeleteNextBatchAsync(cancellationToken);
            if (batchResult.LockContention)
            {
                lockContention = true;
                break;
            }

            if (batchResult.TotalDeleted == 0)
            {
                break;
            }

            batchesWithDeletions++;
            completedDeleted += batchResult.CompletedDeleted;
            cancelledDeleted += batchResult.CancelledDeleted;
            deadLetteredDeleted += batchResult.DeadLetteredDeleted;

            if (batchResult.TotalDeleted < BatchSize)
            {
                break;
            }
        }

        var totalDeleted = completedDeleted + cancelledDeleted + deadLetteredDeleted;
        var outcome = lockContention
            ? EmailOutboxRetentionSweepOutcome.LockContention
            : totalDeleted > 0
                ? EmailOutboxRetentionSweepOutcome.Completed
                : EmailOutboxRetentionSweepOutcome.NoEligibleRows;

        _logger.LogInformation(
            "Audit: EmailOutboxRetentionSweepCompleted Outcome={Outcome} BatchAttempts={BatchAttempts} BatchesWithDeletions={BatchesWithDeletions} TotalDeleted={TotalDeleted} CompletedDeleted={CompletedDeleted} CancelledDeleted={CancelledDeleted} DeadLetteredDeleted={DeadLetteredDeleted}",
            outcome,
            batchAttempts,
            batchesWithDeletions,
            totalDeleted,
            completedDeleted,
            cancelledDeleted,
            deadLetteredDeleted);

        return new EmailOutboxRetentionSweepResult(
            batchAttempts,
            batchesWithDeletions,
            totalDeleted,
            completedDeleted,
            cancelledDeleted,
            deadLetteredDeleted,
            outcome);
    }

    private async Task<(int TotalDeleted, int CompletedDeleted, int CancelledDeleted, int DeadLetteredDeleted, bool LockContention)> DeleteNextBatchAsync(
        CancellationToken cancellationToken)
    {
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

        var lockResult = await AcquireRetentionAppLockAsync(connection, dbTransaction, cancellationToken);
        if (lockResult < 0)
        {
            await tx.RollbackAsync(cancellationToken);
            _logger.LogWarning(
                "Audit: EmailOutboxRetentionLockFailed ReasonCode={ReasonCode}",
                $"AppLockResult_{lockResult}");
            return (0, 0, 0, 0, true);
        }

        var completedDeleted = 0;
        var cancelledDeleted = 0;
        var deadLetteredDeleted = 0;

        await using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = dbTransaction;
            cmd.CommandType = CommandType.Text;
            cmd.CommandText = """
                DECLARE @SqlNow datetimeoffset(3) = CAST(TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00') AS datetimeoffset(3));
                DECLARE @CompletedCutoff datetimeoffset(3) = DATEADD(DAY, -@CompletedRetentionDays, @SqlNow);
                DECLARE @CancelledCutoff datetimeoffset(3) = DATEADD(DAY, -@CancelledRetentionDays, @SqlNow);
                DECLARE @DeadLetteredCutoff datetimeoffset(3) = DATEADD(DAY, -@DeadLetteredRetentionDays, @SqlNow);

                WITH Eligible AS (
                    SELECT TOP (@BatchSize) Id
                    FROM dbo.EmailOutboxMessages
                    WHERE TerminalAtUtc IS NOT NULL
                      AND (
                            (Status = @CompletedStatus AND TerminalAtUtc <= @CompletedCutoff)
                         OR (Status = @CancelledStatus AND TerminalAtUtc <= @CancelledCutoff)
                         OR (Status = @DeadLetteredStatus AND TerminalAtUtc <= @DeadLetteredCutoff)
                      )
                    ORDER BY TerminalAtUtc ASC, Id ASC
                )
                DELETE m
                OUTPUT deleted.Status
                FROM dbo.EmailOutboxMessages AS m
                INNER JOIN Eligible AS e ON m.Id = e.Id;
                """;
            cmd.Parameters.Add(new SqlParameter("@BatchSize", SqlDbType.Int) { Value = BatchSize });
            cmd.Parameters.Add(new SqlParameter("@CompletedRetentionDays", SqlDbType.Int) { Value = CompletedRetentionDays });
            cmd.Parameters.Add(new SqlParameter("@CancelledRetentionDays", SqlDbType.Int) { Value = CancelledRetentionDays });
            cmd.Parameters.Add(new SqlParameter("@DeadLetteredRetentionDays", SqlDbType.Int) { Value = DeadLetteredRetentionDays });
            cmd.Parameters.Add(new SqlParameter("@CompletedStatus", SqlDbType.TinyInt) { Value = (byte)EmailOutboxStatus.Completed });
            cmd.Parameters.Add(new SqlParameter("@CancelledStatus", SqlDbType.TinyInt) { Value = (byte)EmailOutboxStatus.Cancelled });
            cmd.Parameters.Add(new SqlParameter("@DeadLetteredStatus", SqlDbType.TinyInt) { Value = (byte)EmailOutboxStatus.DeadLettered });

            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var status = (EmailOutboxStatus)reader.GetByte(0);
                switch (status)
                {
                    case EmailOutboxStatus.Completed:
                        completedDeleted++;
                        break;
                    case EmailOutboxStatus.Cancelled:
                        cancelledDeleted++;
                        break;
                    case EmailOutboxStatus.DeadLettered:
                        deadLetteredDeleted++;
                        break;
                }
            }
        }

        await tx.CommitAsync(cancellationToken);

        var totalDeleted = completedDeleted + cancelledDeleted + deadLetteredDeleted;
        return (totalDeleted, completedDeleted, cancelledDeleted, deadLetteredDeleted, false);
    }

    private static async Task<int> AcquireRetentionAppLockAsync(
        System.Data.Common.DbConnection connection,
        System.Data.Common.DbTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.CommandText = "sys.sp_getapplock";

        cmd.Parameters.Add(new SqlParameter("@Resource", SqlDbType.NVarChar, 255) { Value = RetentionAppLockResource });
        cmd.Parameters.Add(new SqlParameter("@LockMode", SqlDbType.NVarChar, 32) { Value = "Exclusive" });
        cmd.Parameters.Add(new SqlParameter("@LockOwner", SqlDbType.NVarChar, 32) { Value = "Transaction" });
        cmd.Parameters.Add(new SqlParameter("@DbPrincipal", SqlDbType.NVarChar, 128) { Value = "public" });
        cmd.Parameters.Add(new SqlParameter("@LockTimeout", SqlDbType.Int) { Value = RetentionAppLockTimeoutMilliseconds });

        var returnParam = new SqlParameter("@ReturnCode", SqlDbType.Int)
        {
            Direction = ParameterDirection.ReturnValue
        };
        cmd.Parameters.Add(returnParam);

        await cmd.ExecuteNonQueryAsync(cancellationToken);
        return returnParam.Value is int code ? code : -999;
    }
}
