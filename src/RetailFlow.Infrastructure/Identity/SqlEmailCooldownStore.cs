using System.Data;
using System.Diagnostics;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Identity;

public enum EmailCooldownReservationOutcome
{
    Reserved = 1,
    RejectedByAccountCooldown = 2,
    RejectedByRecipientCooldown = 3,
    InfrastructureFailure = 4
}

public interface IEmailCooldownStore
{
    Task<EmailCooldownReservationOutcome> TryReserveAsync(
        Guid userId,
        string normalizedEmail,
        EmailCooldownPurpose purpose,
        CancellationToken cancellationToken);

    Task<EmailCooldownReservationOutcome> TryReserveAndEnqueueOutboxAsync(
        Guid userId,
        string normalizedEmail,
        Guid? storeId,
        EmailCooldownPurpose purpose,
        byte[] securityStampHash,
        CancellationToken cancellationToken);
}

internal sealed class SqlEmailCooldownStore : IEmailCooldownStore
{
    internal const int ApplicationLockTimeoutMilliseconds = 1000;

    private readonly RetailFlowDbContext _dbContext;
    private readonly EmailCooldownFingerprintService _fingerprintService;
    private readonly EmailCooldownOptions _options;
    private readonly ILogger<SqlEmailCooldownStore> _logger;

    public SqlEmailCooldownStore(
        RetailFlowDbContext dbContext,
        EmailCooldownFingerprintService fingerprintService,
        IOptions<EmailCooldownOptions> options,
        ILogger<SqlEmailCooldownStore> logger)
    {
        _dbContext = dbContext;
        _fingerprintService = fingerprintService;
        _options = options.Value;
        _logger = logger;
    }

    public Task<EmailCooldownReservationOutcome> TryReserveAsync(
        Guid userId,
        string normalizedEmail,
        EmailCooldownPurpose purpose,
        CancellationToken cancellationToken) =>
        TryReserveCoreAsync(
            userId,
            normalizedEmail,
            storeId: null,
            purpose,
            securityStampHash: null,
            enqueueOutbox: false,
            cancellationToken);

    public Task<EmailCooldownReservationOutcome> TryReserveAndEnqueueOutboxAsync(
        Guid userId,
        string normalizedEmail,
        Guid? storeId,
        EmailCooldownPurpose purpose,
        byte[] securityStampHash,
        CancellationToken cancellationToken)
    {
        if (securityStampHash is null || securityStampHash.Length != 32 || storeId == Guid.Empty)
        {
            return Task.FromResult(EmailCooldownReservationOutcome.InfrastructureFailure);
        }

        return TryReserveCoreAsync(
            userId,
            normalizedEmail,
            storeId,
            purpose,
            securityStampHash,
            enqueueOutbox: true,
            cancellationToken);
    }

    private async Task<EmailCooldownReservationOutcome> TryReserveCoreAsync(
        Guid userId,
        string normalizedEmail,
        Guid? storeId,
        EmailCooldownPurpose purpose,
        byte[]? securityStampHash,
        bool enqueueOutbox,
        CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty || string.IsNullOrWhiteSpace(normalizedEmail))
        {
            return EmailCooldownReservationOutcome.InfrastructureFailure;
        }

        var policy = purpose switch
        {
            EmailCooldownPurpose.PasswordReset => _options.PasswordReset,
            EmailCooldownPurpose.EmailConfirmation => _options.EmailConfirmation,
            _ => throw new ArgumentOutOfRangeException(nameof(purpose), purpose, "Unsupported email cooldown purpose.")
        };

        var accountHash = _fingerprintService.ComputeAccountKeyHash(userId);
        var recipientHash = _fingerprintService.ComputeRecipientKeyHash(normalizedEmail);

        var accountLockResource = EmailCooldownFingerprintService.BuildAppLockResourceName(
            purpose, EmailCooldownScope.Account, accountHash);
        var recipientLockResource = EmailCooldownFingerprintService.BuildAppLockResourceName(
            purpose, EmailCooldownScope.Recipient, recipientHash);

        var orderedLocks = string.CompareOrdinal(accountLockResource, recipientLockResource) <= 0
            ? new[] { accountLockResource, recipientLockResource }
            : new[] { recipientLockResource, accountLockResource };

        var traceId = Activity.Current?.Id ?? string.Empty;

        try
        {
            await using var tx = await _dbContext.Database.BeginTransactionAsync(
                IsolationLevel.ReadCommitted,
                cancellationToken);

            var dbTransaction = tx.GetDbTransaction();
            var connection = _dbContext.Database.GetDbConnection();
            if (connection.State != ConnectionState.Open)
            {
                await _dbContext.Database.OpenConnectionAsync(cancellationToken);
            }

            foreach (var resource in orderedLocks)
            {
                var lockResult = await AcquireTransactionAppLockAsync(
                    connection,
                    dbTransaction,
                    resource,
                    ApplicationLockTimeoutMilliseconds,
                    cancellationToken);

                if (lockResult < 0)
                {
                    await tx.RollbackAsync(cancellationToken);
                    _logger.LogWarning(
                        "Audit: EmailCooldownLockFailed Purpose={Purpose} UserId={UserId} ReasonCode={ReasonCode} TraceId={TraceId}",
                        purpose,
                        userId,
                        $"AppLockResult_{lockResult}",
                        traceId);
                    return EmailCooldownReservationOutcome.InfrastructureFailure;
                }
            }

            var now = await ReadSqlServerUtcNowAsync(connection, dbTransaction, cancellationToken);

            var accountReserved = await ReserveBucketAsync(
                connection,
                dbTransaction,
                EmailCooldownScope.Account,
                purpose,
                accountHash,
                now,
                TimeSpan.FromSeconds(policy.PerAccountSeconds),
                cancellationToken);

            if (!accountReserved)
            {
                await tx.RollbackAsync(cancellationToken);
                _logger.LogInformation(
                    "Audit: EmailCooldownRejected Purpose={Purpose} Scope={Scope} UserId={UserId} ReasonCode=AccountCooldownActive TraceId={TraceId}",
                    purpose,
                    EmailCooldownScope.Account,
                    userId,
                    traceId);
                return EmailCooldownReservationOutcome.RejectedByAccountCooldown;
            }

            var recipientReserved = await ReserveBucketAsync(
                connection,
                dbTransaction,
                EmailCooldownScope.Recipient,
                purpose,
                recipientHash,
                now,
                TimeSpan.FromSeconds(policy.PerRecipientSeconds),
                cancellationToken);

            if (!recipientReserved)
            {
                await tx.RollbackAsync(cancellationToken);
                _logger.LogInformation(
                    "Audit: EmailCooldownRejected Purpose={Purpose} Scope={Scope} UserId={UserId} ReasonCode=RecipientCooldownActive TraceId={TraceId}",
                    purpose,
                    EmailCooldownScope.Recipient,
                    userId,
                    traceId);
                return EmailCooldownReservationOutcome.RejectedByRecipientCooldown;
            }

            if (enqueueOutbox)
            {
                await InsertOutboxMessageAsync(
                    connection,
                    dbTransaction,
                    Guid.NewGuid(),
                    userId,
                    storeId,
                    purpose,
                    securityStampHash!,
                    now,
                    cancellationToken);
            }

            await tx.CommitAsync(cancellationToken);
            _logger.LogInformation(
                "Audit: EmailCooldownReserved Purpose={Purpose} UserId={UserId} TraceId={TraceId}",
                purpose,
                userId,
                traceId);
            return EmailCooldownReservationOutcome.Reserved;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (IsSqlDuplicateKeyException(ex))
        {
            var sqlErrorNumber = ExtractSqlErrorNumber(ex);
            _logger.LogWarning(
                "Audit: EmailCooldownPersistenceFailed Purpose={Purpose} UserId={UserId} ReasonCode=DuplicateKeyRace SqlErrorNumber={SqlErrorNumber} ExceptionType={ExceptionType} TraceId={TraceId}",
                purpose,
                userId,
                sqlErrorNumber,
                ex.GetType().Name,
                traceId);
            return EmailCooldownReservationOutcome.InfrastructureFailure;
        }
        catch (Exception ex)
        {
            var sqlErrorNumber = ExtractSqlErrorNumber(ex);
            _logger.LogError(
                "Audit: EmailCooldownPersistenceFailed Purpose={Purpose} UserId={UserId} ReasonCode=UnexpectedDatabaseError SqlErrorNumber={SqlErrorNumber} ExceptionType={ExceptionType} TraceId={TraceId}",
                purpose,
                userId,
                sqlErrorNumber,
                ex.GetType().Name,
                traceId);
            return EmailCooldownReservationOutcome.InfrastructureFailure;
        }
    }

    private async Task<bool> ReserveBucketAsync(
        System.Data.Common.DbConnection connection,
        System.Data.Common.DbTransaction transaction,
        EmailCooldownScope scope,
        EmailCooldownPurpose purpose,
        byte[] keyHash,
        DateTimeOffset now,
        TimeSpan cooldown,
        CancellationToken cancellationToken)
    {
        var nextAllowedAtUtc = now.Add(cooldown);

        var updated = await _dbContext.EmailCooldownReservations
            .Where(r => r.Scope == scope &&
                        r.Purpose == purpose &&
                        r.KeyHash == keyHash &&
                        r.NextAllowedAtUtc <= now)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(r => r.NextAllowedAtUtc, nextAllowedAtUtc),
                cancellationToken);

        if (updated == 1)
        {
            return true;
        }

        var exists = await _dbContext.EmailCooldownReservations
            .AsNoTracking()
            .AnyAsync(r => r.Scope == scope &&
                           r.Purpose == purpose &&
                           r.KeyHash == keyHash,
                cancellationToken);

        if (exists)
        {
            return false;
        }

        await using var insertCmd = connection.CreateCommand();
        insertCmd.Transaction = transaction;
        insertCmd.CommandType = CommandType.Text;
        insertCmd.CommandText = """
            INSERT INTO dbo.EmailCooldownReservations (Scope, Purpose, KeyHash, NextAllowedAtUtc)
            VALUES (@Scope, @Purpose, @KeyHash, @NextAllowedAtUtc);
            """;

        insertCmd.Parameters.Add(new SqlParameter("@Scope", SqlDbType.TinyInt) { Value = (byte)scope });
        insertCmd.Parameters.Add(new SqlParameter("@Purpose", SqlDbType.TinyInt) { Value = (byte)purpose });
        insertCmd.Parameters.Add(new SqlParameter("@KeyHash", SqlDbType.Binary, 32) { Value = keyHash });
        insertCmd.Parameters.Add(new SqlParameter("@NextAllowedAtUtc", SqlDbType.DateTimeOffset) { Value = nextAllowedAtUtc.ToUniversalTime() });

        await insertCmd.ExecuteNonQueryAsync(cancellationToken);
        return true;
    }

    private static async Task InsertOutboxMessageAsync(
        System.Data.Common.DbConnection connection,
        System.Data.Common.DbTransaction transaction,
        Guid messageId,
        Guid userId,
        Guid? storeId,
        EmailCooldownPurpose purpose,
        byte[] securityStampHash,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandType = CommandType.Text;
        cmd.CommandText = """
            INSERT INTO dbo.EmailOutboxMessages
                (Id, UserId, StoreId, Purpose, SecurityStampHash, Status, CreatedAtUtc, NextAttemptAtUtc, AttemptCount)
            VALUES
                (@Id, @UserId, @StoreId, @Purpose, @SecurityStampHash, @Status, @CreatedAtUtc, @NextAttemptAtUtc, 0);
            """;

        cmd.Parameters.Add(new SqlParameter("@Id", SqlDbType.UniqueIdentifier) { Value = messageId });
        cmd.Parameters.Add(new SqlParameter("@UserId", SqlDbType.UniqueIdentifier) { Value = userId });
        cmd.Parameters.Add(new SqlParameter("@StoreId", SqlDbType.UniqueIdentifier) { Value = storeId.HasValue ? storeId.Value : DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@Purpose", SqlDbType.TinyInt) { Value = (byte)purpose });
        cmd.Parameters.Add(new SqlParameter("@SecurityStampHash", SqlDbType.Binary, 32) { Value = securityStampHash });
        cmd.Parameters.Add(new SqlParameter("@Status", SqlDbType.TinyInt) { Value = (byte)EmailOutboxStatus.Pending });
        cmd.Parameters.Add(new SqlParameter("@CreatedAtUtc", SqlDbType.DateTimeOffset) { Value = nowUtc });
        cmd.Parameters.Add(new SqlParameter("@NextAttemptAtUtc", SqlDbType.DateTimeOffset) { Value = nowUtc });

        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<int> AcquireTransactionAppLockAsync(
        System.Data.Common.DbConnection connection,
        System.Data.Common.DbTransaction transaction,
        string resource,
        int lockTimeoutMs,
        CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.CommandText = "sys.sp_getapplock";

        var resourceParam = cmd.CreateParameter();
        resourceParam.ParameterName = "@Resource";
        resourceParam.DbType = DbType.String;
        resourceParam.Size = 255;
        resourceParam.Value = resource;
        cmd.Parameters.Add(resourceParam);

        var lockModeParam = cmd.CreateParameter();
        lockModeParam.ParameterName = "@LockMode";
        lockModeParam.DbType = DbType.String;
        lockModeParam.Size = 32;
        lockModeParam.Value = "Exclusive";
        cmd.Parameters.Add(lockModeParam);

        var lockOwnerParam = cmd.CreateParameter();
        lockOwnerParam.ParameterName = "@LockOwner";
        lockOwnerParam.DbType = DbType.String;
        lockOwnerParam.Size = 32;
        lockOwnerParam.Value = "Transaction";
        cmd.Parameters.Add(lockOwnerParam);

        var principalParam = cmd.CreateParameter();
        principalParam.ParameterName = "@DbPrincipal";
        principalParam.DbType = DbType.String;
        principalParam.Size = 128;
        principalParam.Value = "public";
        cmd.Parameters.Add(principalParam);

        var timeoutParam = cmd.CreateParameter();
        timeoutParam.ParameterName = "@LockTimeout";
        timeoutParam.DbType = DbType.Int32;
        timeoutParam.Value = lockTimeoutMs;
        cmd.Parameters.Add(timeoutParam);

        var returnParam = cmd.CreateParameter();
        returnParam.ParameterName = "@ReturnCode";
        returnParam.DbType = DbType.Int32;
        returnParam.Direction = ParameterDirection.ReturnValue;
        cmd.Parameters.Add(returnParam);

        await cmd.ExecuteNonQueryAsync(cancellationToken);
        return returnParam.Value is int code ? code : -999;
    }

    private static async Task<DateTimeOffset> ReadSqlServerUtcNowAsync(
        System.Data.Common.DbConnection connection,
        System.Data.Common.DbTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandType = CommandType.Text;
        cmd.CommandText = "SELECT CAST(TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00') AS datetimeoffset(3));";

        var scalar = await cmd.ExecuteScalarAsync(cancellationToken);
        if (scalar is DateTimeOffset utcNow)
        {
            return utcNow;
        }

        throw new InvalidOperationException("SQL Server did not return a valid datetimeoffset(3) UTC timestamp.");
    }

    private static int? ExtractSqlErrorNumber(Exception ex)
    {
        for (Exception? current = ex; current is not null; current = current.InnerException)
        {
            if (current is SqlException sqlEx)
            {
                return sqlEx.Number;
            }
        }

        return null;
    }

    private static bool IsSqlDuplicateKeyException(Exception ex)
    {
        return ExtractSqlErrorNumber(ex) is 2601 or 2627;
    }
}
