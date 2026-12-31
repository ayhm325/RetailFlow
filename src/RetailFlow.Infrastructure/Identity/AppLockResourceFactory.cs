using System.Data;
using System.Security.Cryptography;
using System.Text;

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
/// Exception thrown when <c>sys.sp_getapplock</c> returns a negative result code
/// (e.g. -1 timeout, -2 canceled, -3 deadlock victim, -999 parameter/other error).
/// Inherits from <see cref="InvalidOperationException"/> for backwards compatibility.
/// </summary>
public sealed class AppLockAcquisitionException : InvalidOperationException
{
    public AppLockAcquisitionException(string resource, AppLockMode mode, int returnCode)
        : base($"Failed to acquire transaction app lock '{resource}' in mode '{mode}' (ReturnCode={returnCode}).")
    {
        Resource = resource;
        Mode = mode;
        ReturnCode = returnCode;
    }

    public string Resource { get; }

    public AppLockMode Mode { get; }

    public int ReturnCode { get; }

    public bool IsTimeout => ReturnCode == -1;

    public bool IsDeadlockVictim => ReturnCode == -3;
}

/// <summary>
/// Centralized factory for the canonical SQL Server application lock hierarchy (H25 + ADR-024 L0).
/// Always acquire locks strictly inside an active transaction in level order:
/// L0 (IdentityEmail, sorted) -&gt; L1 -&gt; L2 -&gt; L2b -&gt; L3 -&gt; L4 -&gt; L5 -&gt; L6.
/// Formats GUIDs using invariant lowercase <c>N</c> format (32 hex chars).
/// </summary>
public static class AppLockResourceFactory
{
    public const int DefaultLockTimeoutMilliseconds = 5000;
    public const int MaxResourceLength = 255;

    // L0: Global human identity lock (SHA-256 of trimmed uppercase email; MUST be acquired strictly before L1..L6)
    public static string IdentityEmail(string normalizedEmail)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedEmail);
        var canonical = normalizedEmail.Trim().ToUpperInvariant();
        var hashHex = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
        var resource = $"RetailFlow:IdentityEmail:{hashHex}";
        EnsureMaxLength(resource);
        return resource;
    }

    /// <summary>
    /// Acquires Exclusive L0 locks for one or more normalized emails in deterministic ordinal order
    /// to prevent AB-BA deadlocks (e.g. concurrent A-&gt;B and B-&gt;A email updates).
    /// MUST be called strictly inside an active database transaction and before L1..L6.
    /// </summary>
    public static async Task AcquireOrderedIdentityEmailsAsync(
        RetailFlowDbContext dbContext,
        IDbContextTransaction transaction,
        IEnumerable<string> normalizedEmails,
        AppLockMode mode,
        CancellationToken cancellationToken,
        int timeoutMilliseconds = DefaultLockTimeoutMilliseconds)
    {
        ArgumentNullException.ThrowIfNull(normalizedEmails);

        var orderedResources = normalizedEmails
            .Where(e => !string.IsNullOrWhiteSpace(e))
            .Select(IdentityEmail)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(r => r, StringComparer.Ordinal)
            .ToList();

        foreach (var resource in orderedResources)
        {
            await AcquireAsync(dbContext, transaction, resource, mode, cancellationToken, timeoutMilliseconds);
        }
    }

    /// <summary>
    /// Verifies via <c>APPLOCK_MODE</c> that the current transaction already holds the specified app lock.
    /// Returns <c>true</c> on non-SQL Server providers.
    /// </summary>
    public static async Task<bool> IsTransactionLockHeldAsync(
        RetailFlowDbContext dbContext,
        IDbContextTransaction transaction,
        string resource,
        bool requireExclusive,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentException.ThrowIfNullOrWhiteSpace(resource);

        if (!dbContext.Database.IsSqlServer())
        {
            return true;
        }

        var connection = dbContext.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await dbContext.Database.OpenConnectionAsync(cancellationToken);
        }

        await using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction.GetDbTransaction();
        cmd.CommandType = CommandType.Text;
        cmd.CommandText = "SELECT APPLOCK_MODE('public', @Resource, 'Transaction');";

        var resourceParam = cmd.CreateParameter();
        resourceParam.ParameterName = "@Resource";
        resourceParam.DbType = DbType.String;
        resourceParam.Size = MaxResourceLength;
        resourceParam.Value = resource;
        cmd.Parameters.Add(resourceParam);

        var modeObj = await cmd.ExecuteScalarAsync(cancellationToken);
        var mode = modeObj as string;
        if (string.IsNullOrWhiteSpace(mode) || string.Equals(mode, "NoLock", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return !requireExclusive || string.Equals(mode, "Exclusive", StringComparison.OrdinalIgnoreCase);
    }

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

        var dbTransaction = transaction.GetDbTransaction();
        TransactionLockCoordinator.ValidateBeforeAcquire(dbTransaction, resource);

        var connection = dbContext.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await dbContext.Database.OpenConnectionAsync(cancellationToken);
        }

        await using var cmd = connection.CreateCommand();
        cmd.Transaction = dbTransaction;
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
            throw new AppLockAcquisitionException(resource, mode, returnCode);
        }

        TransactionLockCoordinator.RecordAcquired(dbTransaction, resource);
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
