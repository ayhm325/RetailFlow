namespace RetailFlow.Domain.Stores;

public sealed class PlatformAuditLog
{
    public const int MaxActionLength = 80;
    public const int MaxActorEmailLength = 256;
    public const int MaxTargetStoreSlugLength = 100;
    public const int MaxSummaryLength = 500;
    public const int MaxReasonLength = 500;
    public const int MaxCorrelationIdLength = 128;
    public const int MaxIpAddressLength = 64;
    public const int MaxTargetTypeLength = 32;
    public const int MaxTargetIdLength = 128;
    public const int MaxOutcomeLength = 24;
    public const int MaxMetadataJsonLength = 2000;

    public const string OutcomeSucceeded = "Succeeded";
    public const string OutcomeRejected = "Rejected";
    public const string OutcomeFailed = "Failed";

    public const string TargetTypeStore = "Store";
    public const string TargetTypeMerchantUser = "MerchantUser";
    public const string TargetTypePlatformUser = "PlatformUser";
    public const string TargetTypeInvitation = "Invitation";

    private PlatformAuditLog()
    {
        Action = string.Empty;
        Summary = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid? ActorUserId { get; private set; }
    public string? ActorEmail { get; private set; }
    public string Action { get; private set; }
    public Guid? TargetStoreId { get; private set; }
    public string? TargetStoreSlug { get; private set; }
    public string Summary { get; private set; }
    public string? Reason { get; private set; }
    public string? CorrelationId { get; private set; }
    public string? IpAddress { get; private set; }
    public string? TargetType { get; private set; }
    public string? TargetId { get; private set; }
    public string Outcome { get; private set; } = OutcomeSucceeded;
    public string? MetadataJson { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static PlatformAuditLog Create(
        Guid id,
        string action,
        string summary,
        DateTimeOffset createdAtUtc,
        Guid? actorUserId = null,
        string? actorEmail = null,
        Guid? targetStoreId = null,
        string? targetStoreSlug = null,
        string? metadataJson = null,
        string? reason = null,
        string? correlationId = null,
        string? ipAddress = null,
        string? targetType = null,
        string? targetId = null,
        string? outcome = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Audit log Id must be non-empty.", nameof(id));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        var trimmedAction = action.Trim();
        if (trimmedAction.Length > MaxActionLength)
        {
            throw new ArgumentException($"Action must not exceed {MaxActionLength} characters.", nameof(action));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(summary);
        var trimmedSummary = summary.Trim();
        if (trimmedSummary.Length > MaxSummaryLength)
        {
            throw new ArgumentException($"Summary must not exceed {MaxSummaryLength} characters.", nameof(summary));
        }

        var trimmedEmail = NormalizeOptional(actorEmail, MaxActorEmailLength, nameof(actorEmail));
        var trimmedSlug = NormalizeOptional(targetStoreSlug, MaxTargetStoreSlugLength, nameof(targetStoreSlug));
        var trimmedMetadata = NormalizeOptional(metadataJson, MaxMetadataJsonLength, nameof(metadataJson));
        var trimmedReason = NormalizeOptional(reason, MaxReasonLength, nameof(reason));
        var trimmedCorrelationId = NormalizeOptional(correlationId, MaxCorrelationIdLength, nameof(correlationId));
        var trimmedIpAddress = NormalizeOptional(ipAddress, MaxIpAddressLength, nameof(ipAddress));
        var trimmedTargetType = NormalizeOptional(targetType, MaxTargetTypeLength, nameof(targetType));
        var trimmedTargetId = NormalizeOptional(targetId, MaxTargetIdLength, nameof(targetId));
        var trimmedOutcome = NormalizeOptional(outcome, MaxOutcomeLength, nameof(outcome)) ?? OutcomeSucceeded;

        return new PlatformAuditLog
        {
            Id = id,
            ActorUserId = actorUserId == Guid.Empty ? null : actorUserId,
            ActorEmail = trimmedEmail,
            Action = trimmedAction,
            TargetStoreId = targetStoreId == Guid.Empty ? null : targetStoreId,
            TargetStoreSlug = trimmedSlug,
            Summary = trimmedSummary,
            Reason = trimmedReason,
            CorrelationId = trimmedCorrelationId,
            IpAddress = trimmedIpAddress,
            TargetType = trimmedTargetType,
            TargetId = trimmedTargetId,
            Outcome = trimmedOutcome,
            MetadataJson = trimmedMetadata,
            CreatedAtUtc = createdAtUtc.ToUniversalTime(),
        };
    }

    private static string? NormalizeOptional(string? value, int maxLength, string paramName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new ArgumentException($"{paramName} must not exceed {maxLength} characters.", paramName);
        }

        return trimmed;
    }
}
