using System.Data.Common;
using System.Runtime.CompilerServices;

namespace RetailFlow.Infrastructure.Identity;

/// <summary>
/// Canonical lock hierarchy levels for RetailFlow SQL Server transaction app locks.
/// Any transaction MUST acquire locks strictly in non-decreasing level order:
/// L0 -&gt; L1 -&gt; L2 -&gt; L2b -&gt; L3 -&gt; L4 -&gt; L5 -&gt; L6.
/// </summary>
public enum AppLockLevel
{
    L0_IdentityEmail = 0,
    L1_MerchantAccountLifecycle = 1,
    L2_MerchantAccountOwnerSet = 2,
    L2b_MerchantAccountUser = 3,
    L3_MerchantAccountMembership = 4,
    L4_StoreLifecycle = 5,
    L5_StoreMembership = 6,
    L6_UserSession = 7
}

/// <summary>
/// Tracks actual app lock acquisition order per live <see cref="DbTransaction"/> instance
/// using a <see cref="ConditionalWeakTable{TKey, TValue}"/> so entries are bound strictly
/// to the real transaction/connection lifetime and cannot be spoofed with an arbitrary GUID.
/// Rejects out-of-order acquisition (e.g. L0 after L2) BEFORE dispatching <c>sys.sp_getapplock</c>.
/// </summary>
internal static class TransactionLockCoordinator
{
    private sealed class LockOrderState
    {
        public readonly object Gate = new();
        public AppLockLevel HighestLevelAcquired = (AppLockLevel)(-1);
        public readonly HashSet<string> LockedResources = new(StringComparer.Ordinal);
        public readonly HashSet<string> LockedIdentityEmailResources = new(StringComparer.Ordinal);
        public DbConnection? Connection;
    }

    private static readonly ConditionalWeakTable<DbTransaction, LockOrderState> States = new();

    public static AppLockLevel? ClassifyResource(string resource)
    {
        if (resource.StartsWith("RetailFlow:IdentityEmail:", StringComparison.Ordinal))
            return AppLockLevel.L0_IdentityEmail;
        if (resource.StartsWith("RetailFlow:MerchantAccountLifecycle:", StringComparison.Ordinal))
            return AppLockLevel.L1_MerchantAccountLifecycle;
        if (resource.StartsWith("RetailFlow:MerchantAccountOwnerSet:", StringComparison.Ordinal))
            return AppLockLevel.L2_MerchantAccountOwnerSet;
        if (resource.StartsWith("RetailFlow:MerchantAccountUser:", StringComparison.Ordinal))
            return AppLockLevel.L2b_MerchantAccountUser;
        if (resource.StartsWith("RetailFlow:MerchantAccountMembership:", StringComparison.Ordinal))
            return AppLockLevel.L3_MerchantAccountMembership;
        if (resource.StartsWith("RetailFlow:StoreLifecycle:", StringComparison.Ordinal))
            return AppLockLevel.L4_StoreLifecycle;
        if (resource.StartsWith("RetailFlow:StoreMembership:", StringComparison.Ordinal))
            return AppLockLevel.L5_StoreMembership;
        if (resource.StartsWith("RetailFlow:UserSession:", StringComparison.Ordinal))
            return AppLockLevel.L6_UserSession;

        return null;
    }

    /// <summary>
    /// Validates that acquiring <paramref name="resource"/> on <paramref name="dbTransaction"/>
    /// does not violate the canonical L0 -&gt; L1 -&gt; L2 -&gt; L2b -&gt; L3 -&gt; L4 -&gt; L5 -&gt; L6 hierarchy.
    /// Throws <see cref="InvalidOperationException"/> immediately if a lower-numbered level (e.g. L0)
    /// is requested after a higher-numbered level (e.g. L2) was already acquired on the same transaction.
    /// </summary>
    public static void ValidateBeforeAcquire(DbTransaction dbTransaction, string resource)
    {
        ArgumentNullException.ThrowIfNull(dbTransaction);
        ArgumentException.ThrowIfNullOrWhiteSpace(resource);

        var level = ClassifyResource(resource);
        if (!level.HasValue)
        {
            return;
        }

        var state = States.GetValue(dbTransaction, static _ => new LockOrderState());
        lock (state.Gate)
        {
            if (state.Connection is not null &&
                dbTransaction.Connection is not null &&
                !ReferenceEquals(state.Connection, dbTransaction.Connection))
            {
                throw new InvalidOperationException(
                    "AppLock transaction mismatch: DbTransaction is associated with a different DbConnection.");
            }

            // Re-acquiring an already held resource on the same transaction is idempotent.
            if (state.LockedResources.Contains(resource))
            {
                return;
            }

            if (level.Value < state.HighestLevelAcquired)
            {
                throw new InvalidOperationException(
                    $"AppLock hierarchy violation: cannot acquire '{level.Value}' ({resource}) after '{state.HighestLevelAcquired}' has already been acquired on this transaction.");
            }
        }
    }

    /// <summary>
    /// Records a successfully acquired app lock resource on <paramref name="dbTransaction"/>.
    /// </summary>
    public static void RecordAcquired(DbTransaction dbTransaction, string resource)
    {
        ArgumentNullException.ThrowIfNull(dbTransaction);
        ArgumentException.ThrowIfNullOrWhiteSpace(resource);

        var level = ClassifyResource(resource);
        if (!level.HasValue)
        {
            return;
        }

        var state = States.GetValue(dbTransaction, static _ => new LockOrderState());
        lock (state.Gate)
        {
            state.Connection ??= dbTransaction.Connection;
            state.LockedResources.Add(resource);
            if (level.Value == AppLockLevel.L0_IdentityEmail)
            {
                state.LockedIdentityEmailResources.Add(resource);
            }

            if (level.Value > state.HighestLevelAcquired)
            {
                state.HighestLevelAcquired = level.Value;
            }
        }
    }

    /// <summary>
    /// Returns <c>true</c> if the exact L0 <see cref="AppLockResourceFactory.IdentityEmail"/>
    /// lock was acquired via the coordinator on this <paramref name="dbTransaction"/>.
    /// </summary>
    public static bool HasIdentityEmailLock(DbTransaction dbTransaction, string normalizedEmail)
    {
        ArgumentNullException.ThrowIfNull(dbTransaction);
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedEmail);

        if (!States.TryGetValue(dbTransaction, out var state))
        {
            return false;
        }

        var resource = AppLockResourceFactory.IdentityEmail(normalizedEmail);
        lock (state.Gate)
        {
            return state.LockedIdentityEmailResources.Contains(resource);
        }
    }

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> if the L0 IdentityEmail lock
    /// for <paramref name="normalizedEmail"/> was not acquired via the coordinator on this transaction.
    /// </summary>
    public static void EnsureIdentityEmailLocked(DbTransaction dbTransaction, string normalizedEmail)
    {
        if (!HasIdentityEmailLock(dbTransaction, normalizedEmail))
        {
            throw new InvalidOperationException(
                "Missing required L0 IdentityEmail lock on the active transaction. Acquire L0 via AppLockResourceFactory strictly before L1..L6 locks.");
        }
    }
}
