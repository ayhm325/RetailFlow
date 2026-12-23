namespace RetailFlow.Domain.Stores;

public sealed class PlatformAuditLog
{
    public const int MaxActionLength = 80;
    public const int MaxActorEmailLength = 256;
    public const int MaxTargetStoreSlugLength = 100;
    public const int MaxSummaryLength = 500;
    public const int MaxMetadataJsonLength = 2000;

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
        string? metadataJson = null)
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

        return new PlatformAuditLog
        {
            Id = id,
            ActorUserId = actorUserId == Guid.Empty ? null : actorUserId,
            ActorEmail = trimmedEmail,
            Action = trimmedAction,
            TargetStoreId = targetStoreId == Guid.Empty ? null : targetStoreId,
            TargetStoreSlug = trimmedSlug,
            Summary = trimmedSummary,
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
