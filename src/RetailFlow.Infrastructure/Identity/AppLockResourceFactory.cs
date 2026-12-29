using System.Data;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Identity;

public enum AppLockMode
{
    Shared = 1,
    Exclusive = 2
}

/// <summary>
/// Centralized factory for the 7-level canonical SQL Server application lock hierarchy (H25).
/// Always acquire locks strictly in level order: L1 -&gt; L2 -&gt; L2b -&gt; L3 -&gt; L4 -&gt; L5 -&gt; L6.
/// Formats GUIDs using invariant lowercase <c>N</c> format (32 hex chars).
/// </summary>
public static class AppLockResourceFactory
{
    public const int DefaultLockTimeoutMilliseconds = 5000;
    public const int MaxResourceLength = 255;

    // L1: MerchantAccount lifecycle
    public static string MerchantAccountLifecycle(Guid merchantAccountId) =>
        Format("RetailFlow:MerchantAccountLifecycle", RequireNonEmpty(merchantAccountId, nameof(merchantAccountId)));

    // L2: MerchantAccount Owner set (last-active-Owner protection)
    public static string MerchantAccountOwnerSet(Guid merchantAccountId) =>
        Format("RetailFlow:MerchantAccountOwnerSet", RequireNonEmpty(merchantAccountId, nameof(merchantAccountId)));

    // L2b: First-time MerchantAccountMembership creation / reactivation
    public static string MerchantAccountUser(Guid merchantAccountId, Guid userId)
    {
        RequireNonEmpty(merchantAccountId, nameof(merchantAccountId));
        RequireNonEmpty(userId, nameof(userId));
        var resource = $"RetailFlow:MerchantAccountUser:{merchantAccountId:N}:{userId:N}";
        EnsureMaxLength(resource);
        return resource;
    }

    // L3: Existing MerchantAccountMembership
    public static string MerchantAccountMembership(Guid merchantAccountMembershipId) =>
        Format("RetailFlow:MerchantAccountMembership", RequireNonEmpty(merchantAccountMembershipId, nameof(merchantAccountMembershipId)));

    // L4: Store lifecycle
    public static string StoreLifecycle(Guid storeId) =>
        Format("RetailFlow:StoreLifecycle", RequireNonEmpty(storeId, nameof(storeId)));

    // L5: Existing StoreMembership
    public static string StoreMembership(Guid storeMembershipId) =>
        Format("RetailFlow:StoreMembership", RequireNonEmpty(storeMembershipId, nameof(storeMembershipId)));

    // L6: User session
    public static string UserSession(Guid userId) =>
        Format("RetailFlow:UserSession", RequireNonEmpty(userId, nameof(userId)));

    public static async Task AcquireAsync(
        RetailFlowDbContext dbContext,
        IDbContextTransaction transaction,
        string resource,
        AppLockMode mode,
        CancellationToken cancellationToken,
        int timeoutMilliseconds = DefaultLockTimeoutMilliseconds)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentException.ThrowIfNullOrWhiteSpace(resource);
        EnsureMaxLength(resource);

        if (!Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "Invalid app lock mode.");
        }

        if (timeoutMilliseconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(timeoutMilliseconds), timeoutMilliseconds, "Timeout must be non-negative.");
        }

        if (!dbContext.Database.IsSqlServer())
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
        resourceParam.Size = MaxResourceLength;
        resourceParam.Value = resource;
        cmd.Parameters.Add(resourceParam);

        var lockModeParam = cmd.CreateParameter();
        lockModeParam.ParameterName = "@LockMode";
        lockModeParam.DbType = DbType.String;
        lockModeParam.Size = 32;
        lockModeParam.Value = mode == AppLockMode.Shared ? "Shared" : "Exclusive";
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
        timeoutParam.Value = timeoutMilliseconds;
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
                $"Failed to acquire transaction app lock '{resource}' in mode '{mode}' (ReturnCode={returnCode}).");
        }
    }

    private static Guid RequireNonEmpty(Guid id, string paramName)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException($"{paramName} cannot be empty.", paramName);
        }

        return id;
    }

    private static string Format(string prefix, Guid id)
    {
        var resource = $"{prefix}:{id:N}";
        EnsureMaxLength(resource);
        return resource;
    }

    private static void EnsureMaxLength(string resource)
    {
        if (resource.Length > MaxResourceLength)
        {
            throw new ArgumentException(
                $"App lock resource exceeds maximum length of {MaxResourceLength} characters.",
                nameof(resource));
        }
    }
}
