namespace RetailFlow.Domain.Identity;

/// <summary>
/// Store-level membership linked strictly through <see cref="MerchantAccountMembershipId"/>
/// (no duplicate UserId column). Ownership keys are immutable.
/// </summary>
public sealed class StoreMembership
{
    public const int MaxStatusReasonLength = 500;
    public const string ParentMembershipRevokedReason = "ParentMembershipRevoked";

    private StoreMembership()
    {
    }

    public Guid Id { get; private set; }

    public Guid MerchantAccountId { get; private set; }

    public Guid StoreId { get; private set; }

    public Guid MerchantAccountMembershipId { get; private set; }

    public StoreMembershipRole Role { get; private set; }

    public MembershipStatus Status { get; private set; }

    public string? StatusReason { get; private set; }

    public DateTimeOffset? StatusChangedAtUtc { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public static StoreMembership Create(
        Guid id,
        Guid merchantAccountId,
        Guid storeId,
        Guid merchantAccountMembershipId,
        StoreMembershipRole role,
        DateTimeOffset createdAtUtc)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("StoreMembership id cannot be empty.", nameof(id));
        }

        if (merchantAccountId == Guid.Empty)
        {
            throw new ArgumentException("MerchantAccountId cannot be empty.", nameof(merchantAccountId));
        }

        if (storeId == Guid.Empty)
        {
            throw new ArgumentException("StoreId cannot be empty.", nameof(storeId));
        }

        if (merchantAccountMembershipId == Guid.Empty)
        {
            throw new ArgumentException("MerchantAccountMembershipId cannot be empty.", nameof(merchantAccountMembershipId));
        }

        if (!Enum.IsDefined(role))
        {
            throw new ArgumentException("Invalid store membership role.", nameof(role));
        }

        return new StoreMembership
        {
            Id = id,
            MerchantAccountId = merchantAccountId,
            StoreId = storeId,
            MerchantAccountMembershipId = merchantAccountMembershipId,
            Role = role,
            Status = MembershipStatus.Active,
            CreatedAtUtc = createdAtUtc.ToUniversalTime()
        };
    }

    /// <summary>
    /// Changes the store role. Idempotent when the role is unchanged.
    /// Revoked memberships cannot change role without reactivation.
    /// </summary>
    public bool ChangeRole(
        StoreMembershipRole newRole,
        DateTimeOffset changedAtUtc,
        string? reason = null)
    {
        if (!Enum.IsDefined(newRole))
        {
            throw new ArgumentException("Invalid store membership role.", nameof(newRole));
        }

        if (Status == MembershipStatus.Revoked)
        {
            throw new InvalidOperationException(
                "Cannot change role of a revoked store membership.");
        }

        if (Role == newRole)
        {
            return false;
        }

        Role = newRole;
        StatusReason = NormalizeOptionalReason(reason);
        StatusChangedAtUtc = changedAtUtc.ToUniversalTime();
        return true;
    }

    /// <summary>
    /// Suspends an active store membership. Idempotent if already suspended.
    /// Non-downgrading: a revoked membership cannot transition to suspended.
    /// </summary>
    public bool Suspend(string reason, DateTimeOffset changedAtUtc)
    {
        var normalizedReason = RequireReason(reason);

        if (Status == MembershipStatus.Suspended)
        {
            return false;
        }

        if (Status == MembershipStatus.Revoked)
        {
            throw new InvalidOperationException(
                "Cannot suspend a revoked store membership.");
        }

        Status = MembershipStatus.Suspended;
        StatusReason = normalizedReason;
        StatusChangedAtUtc = changedAtUtc.ToUniversalTime();
        return true;
    }

    /// <summary>
    /// Revokes an active or suspended store membership. Idempotent if already revoked.
    /// </summary>
    public bool Revoke(string reason, DateTimeOffset changedAtUtc)
    {
        var normalizedReason = RequireReason(reason);

        if (Status == MembershipStatus.Revoked)
        {
            return false;
        }

        Status = MembershipStatus.Revoked;
        StatusReason = normalizedReason;
        StatusChangedAtUtc = changedAtUtc.ToUniversalTime();
        return true;
    }

    /// <summary>
    /// Cascades parent <see cref="MerchantAccountMembership"/> revocation to this store membership.
    /// Idempotent if already revoked.
    /// </summary>
    public bool RevokeByParent(DateTimeOffset changedAtUtc)
    {
        if (Status == MembershipStatus.Revoked)
        {
            return false;
        }

        Status = MembershipStatus.Revoked;
        StatusReason = ParentMembershipRevokedReason;
        StatusChangedAtUtc = changedAtUtc.ToUniversalTime();
        return true;
    }

    /// <summary>
    /// Reactivates a suspended or revoked store membership.
    /// Anti-restoration rule: cannot restore while the parent account membership is not active.
    /// </summary>
    public bool Reactivate(
        bool isParentMembershipActive,
        DateTimeOffset changedAtUtc,
        string? reason = null)
    {
        if (!isParentMembershipActive)
        {
            throw new InvalidOperationException(
                "Cannot reactivate a store membership while its parent merchant account membership is not active.");
        }

        if (Status == MembershipStatus.Active)
        {
            return false;
        }

        Status = MembershipStatus.Active;
        StatusReason = NormalizeOptionalReason(reason);
        StatusChangedAtUtc = changedAtUtc.ToUniversalTime();
        return true;
    }

    private static string RequireReason(string? reason)
    {
        var trimmed = reason?.Trim() ?? string.Empty;
        if (trimmed.Length == 0 || trimmed.Length > MaxStatusReasonLength)
        {
            throw new ArgumentException(
                $"Membership reason must be between 1 and {MaxStatusReasonLength} characters.",
                nameof(reason));
        }

        return trimmed;
    }

    private static string? NormalizeOptionalReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return null;
        }

        var trimmed = reason.Trim();
        if (trimmed.Length > MaxStatusReasonLength)
        {
            throw new ArgumentException(
                $"Membership reason cannot exceed {MaxStatusReasonLength} characters.",
                nameof(reason));
        }

        return trimmed;
    }
}
