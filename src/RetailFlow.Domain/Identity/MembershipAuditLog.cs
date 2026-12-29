namespace RetailFlow.Domain.Identity;

/// <summary>
/// Append-only audit log for merchant account and store membership mutations.
/// <c>SubjectUserId</c> is intentionally omitted and derived via the referenced membership row.
/// </summary>
public sealed class MembershipAuditLog
{
    public const int MaxActionLength = 100;
    public const int MaxReasonLength = 500;

    private MembershipAuditLog()
    {
        Action = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid MerchantAccountId { get; private set; }

    public Guid? StoreId { get; private set; }

    public Guid? MerchantAccountMembershipId { get; private set; }

    public Guid? StoreMembershipId { get; private set; }

    public Guid ActorUserId { get; private set; }

    public string Action { get; private set; }

    public short? PreviousRole { get; private set; }

    public short? NewRole { get; private set; }

    public MembershipStatus? PreviousStatus { get; private set; }

    public MembershipStatus? NewStatus { get; private set; }

    public string? Reason { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static MembershipAuditLog Create(
        Guid id,
        Guid merchantAccountId,
        Guid? storeId,
        Guid? merchantAccountMembershipId,
        Guid? storeMembershipId,
        Guid actorUserId,
        string action,
        short? previousRole,
        short? newRole,
        MembershipStatus? previousStatus,
        MembershipStatus? newStatus,
        string? reason,
        DateTimeOffset createdAtUtc)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Audit log id cannot be empty.", nameof(id));
        }

        if (merchantAccountId == Guid.Empty)
        {
            throw new ArgumentException("MerchantAccountId cannot be empty.", nameof(merchantAccountId));
        }

        if (storeId.HasValue && storeId.Value == Guid.Empty)
        {
            throw new ArgumentException("StoreId cannot be empty when specified.", nameof(storeId));
        }

        if (!merchantAccountMembershipId.HasValue && !storeMembershipId.HasValue)
        {
            throw new ArgumentException(
                "At least one of MerchantAccountMembershipId or StoreMembershipId is required.");
        }

        if (actorUserId == Guid.Empty)
        {
            throw new ArgumentException("ActorUserId is required.", nameof(actorUserId));
        }

        if (string.IsNullOrWhiteSpace(action))
        {
            throw new ArgumentException("Action is required.", nameof(action));
        }

        var trimmedAction = action.Trim();
        if (trimmedAction.Length > MaxActionLength)
        {
            throw new ArgumentException(
                $"Action cannot exceed {MaxActionLength} characters.",
                nameof(action));
        }

        string? trimmedReason = null;
        if (!string.IsNullOrWhiteSpace(reason))
        {
            trimmedReason = reason.Trim();
            if (trimmedReason.Length > MaxReasonLength)
            {
                throw new ArgumentException(
                    $"Reason cannot exceed {MaxReasonLength} characters.",
                    nameof(reason));
            }
        }

        return new MembershipAuditLog
        {
            Id = id,
            MerchantAccountId = merchantAccountId,
            StoreId = storeId,
            MerchantAccountMembershipId = merchantAccountMembershipId,
            StoreMembershipId = storeMembershipId,
            ActorUserId = actorUserId,
            Action = trimmedAction,
            PreviousRole = previousRole,
            NewRole = newRole,
            PreviousStatus = previousStatus,
            NewStatus = newStatus,
            Reason = trimmedReason,
            CreatedAtUtc = createdAtUtc.ToUniversalTime()
        };
    }
}
