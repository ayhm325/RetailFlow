using System.Data;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Identity;

/// <summary>
/// Provides a transaction-scoped SQL Server application lock per user to serialize
/// user deactivation/password-reset session revocation against concurrent session issuance.
/// </summary>
public static class UserSessionLockHelper
{
    private const int DefaultLockTimeoutMilliseconds = 5000;

    public static Task AcquireTransactionLockAsync(
        RetailFlowDbContext dbContext,
        IDbContextTransaction transaction,
        Guid userId,
        CancellationToken cancellationToken) =>
        AcquireInternalAsync(dbContext, transaction, userId, AppLockMode.Exclusive, cancellationToken);

    public static Task AcquireSharedTransactionLockAsync(
        RetailFlowDbContext dbContext,
        IDbContextTransaction transaction,
        Guid userId,
        CancellationToken cancellationToken) =>
        AcquireInternalAsync(dbContext, transaction, userId, AppLockMode.Shared, cancellationToken);

    private static Task AcquireInternalAsync(
        RetailFlowDbContext dbContext,
        IDbContextTransaction transaction,
        Guid userId,
        AppLockMode mode,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(transaction);

        if (userId == Guid.Empty || !dbContext.Database.IsSqlServer())
        {
            return Task.CompletedTask;
        }

        return AppLockResourceFactory.AcquireAsync(
            dbContext,
            transaction,
            AppLockResourceFactory.UserSession(userId),
            mode,
            cancellationToken,
            DefaultLockTimeoutMilliseconds);
    }
}
