using System.Data;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Identity;

/// <summary>
/// Provides a transaction-scoped SQL Server application lock per store to serialize
/// equal-owner deactivation/reactivation (last-active-owner invariant), invitation issuance,
/// and store suspension/reactivation. Always acquire StoreLifecycle BEFORE UserSession lock.
/// </summary>
public static class StoreLifecycleLockHelper
{
    private const int DefaultLockTimeoutMilliseconds = 5000;

    public static async Task AcquireTransactionLockAsync(
        RetailFlowDbContext dbContext,
        IDbContextTransaction transaction,
        Guid storeId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(transaction);

        if (storeId == Guid.Empty || !dbContext.Database.IsSqlServer())
        {
            return;
        }

        var connection = dbContext.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await dbContext.Database.OpenConnectionAsync(cancellationToken);
        }

        await using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction.GetDbTransaction();
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.CommandText = "sys.sp_getapplock";

        var resourceParam = cmd.CreateParameter();
        resourceParam.ParameterName = "@Resource";
        resourceParam.DbType = DbType.String;
        resourceParam.Size = 255;
        resourceParam.Value = $"RetailFlow:StoreLifecycle:{storeId:N}";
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
        timeoutParam.Value = DefaultLockTimeoutMilliseconds;
        cmd.Parameters.Add(timeoutParam);

        var returnParam = cmd.CreateParameter();
        returnParam.ParameterName = "@ReturnCode";
        returnParam.DbType = DbType.Int32;
        returnParam.Direction = ParameterDirection.ReturnValue;
        cmd.Parameters.Add(returnParam);

        await cmd.ExecuteNonQueryAsync(cancellationToken);
        var returnCode = returnParam.Value is int code ? code : -999;
        if (returnCode < 0)
        {
            throw new InvalidOperationException(
                $"Failed to acquire store lifecycle transaction lock for StoreId={storeId} (ReturnCode={returnCode}).");
        }
    }
}
