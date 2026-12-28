namespace RetailFlow.Domain.Identity;

/// <summary>
/// Account-level membership granting a user access to a <c>MerchantAccount</c>.
/// Ownership keys (<see cref="MerchantAccountId"/>, <see cref="UserId"/>) are immutable.
/// </summary>
public sealed class MerchantAccountMembership
{
    public const int MaxStatusReasonLength = 500;

    private MerchantAccountMembership()
    {
    }

    public Guid Id { get; private set; }

    public Guid MerchantAccountId { get; private set; }

    public Guid UserId { get; private set; }

    public MerchantAccountMembershipRole Role { get; private set; }

    public MembershipStatus Status { get; private set; }

    public string? StatusReason { get; private set; }

    public DateTimeOffset? StatusChangedAtUtc { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public static MerchantAccountMembership Create(
        Guid id,
        Guid merchantAccountId,
        Guid userId,
        MerchantAccountMembershipRole role,
        DateTimeOffset createdAtUtc)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Membership id cannot be empty.", nameof(id));
        }

        if (merchantAccountId == Guid.Empty)
        {
            throw new ArgumentException("MerchantAccountId cannot be empty.", nameof(merchantAccountId));
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("UserId cannot be empty.", nameof(userId));
        }

        if (!Enum.IsDefined(role))
        {
            throw new ArgumentException("Invalid merchant account membership role.", nameof(role));
        }

        return new MerchantAccountMembership
        {
            Id = id,
            MerchantAccountId = merchantAccountId,
            UserId = userId,
            Role = role,
            Status = MembershipStatus.Active,
            CreatedAtUtc = createdAtUtc.ToUniversalTime()
        };
    }

    /// <summary>
    /// Changes the membership role. Idempotent when the role is unchanged.
    /// Revoked memberships cannot have their role changed without reactivation.
    /// </summary>
    public bool ChangeRole(
        MerchantAccountMembershipRole newRole,
        DateTimeOffset changedAtUtc,
        string? reason = null)
    {
        if (!Enum.IsDefined(newRole))
        {
            throw new ArgumentException("Invalid merchant account membership role.", nameof(newRole));
        }

        if (Status == MembershipStatus.Revoked)
        {
            throw new InvalidOperationException(
                "Cannot change role of a revoked merchant account membership.");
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
    /// Suspends an active membership. Idempotent if already suspended.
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
                "Cannot suspend a revoked merchant account membership.");
        }

        Status = MembershipStatus.Suspended;
        StatusReason = normalizedReason;
        StatusChangedAtUtc = changedAtUtc.ToUniversalTime();
        return true;
    }

    /// <summary>
    /// Revokes an active or suspended membership. Idempotent if already revoked.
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
    /// Reactivates a suspended or revoked membership. Idempotent if already active.
    /// </summary>
    public bool Reactivate(DateTimeOffset changedAtUtc, string? reason = null)
    {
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
