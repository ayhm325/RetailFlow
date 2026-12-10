using RetailFlow.Application.Orders;

namespace RetailFlow.Application.Common;

/// <summary>
/// Represents a parsed HTTP If-Match precondition evaluated under RFC 9110 strong comparison semantics.
/// </summary>
public sealed class IfMatchPrecondition
{
    public static readonly IfMatchPrecondition Missing = new(isMissing: true, isInvalid: false, isWildcard: false, []);
    public static readonly IfMatchPrecondition Invalid = new(isMissing: false, isInvalid: true, isWildcard: false, []);
    public static readonly IfMatchPrecondition Wildcard = new(isMissing: false, isInvalid: false, isWildcard: true, []);

    private IfMatchPrecondition(
        bool isMissing,
        bool isInvalid,
        bool isWildcard,
        IReadOnlyList<string> strongTags)
    {
        IsMissing = isMissing;
        IsInvalid = isInvalid;
        IsWildcard = isWildcard;
        StrongTags = strongTags;
    }

    public bool IsMissing { get; }
    public bool IsInvalid { get; }
    public bool IsWildcard { get; }
    public IReadOnlyList<string> StrongTags { get; }

    public static IfMatchPrecondition FromStrongTags(IReadOnlyList<string> strongTags)
    {
        ArgumentNullException.ThrowIfNull(strongTags);
        return new IfMatchPrecondition(isMissing: false, isInvalid: false, isWildcard: false, strongTags);
    }

    public static IfMatchPrecondition FromVersion(string? version) =>
        string.IsNullOrWhiteSpace(version)
            ? Missing
            : FromStrongTags([version.Trim().Trim('"')]);

    public void EnsureMatches(byte[] currentRowVersion, string resourceName)
    {
        ArgumentNullException.ThrowIfNull(currentRowVersion);

        var currentVersion = currentRowVersion.Length == 0
            ? string.Empty
            : Convert.ToBase64String(currentRowVersion);

        EnsureMatches(currentVersion, resourceExists: currentRowVersion.Length > 0, resourceName: resourceName);
    }

    /// <summary>
    /// Evaluates If-Match against a representation's strong entity tag.
    /// This overload also supports virtual resources whose representation exists without a database row.
    /// </summary>
    public void EnsureMatches(string currentStrongTag, bool resourceExists, string resourceName)
    {
        ArgumentNullException.ThrowIfNull(currentStrongTag);
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceName);

        if (IsMissing)
        {
            throw new OrderPreconditionException(
                $"If-Match header is required to modify {resourceName}.",
                isMissingPrecondition: true);
        }

        if (IsInvalid)
        {
            throw new ArgumentException("The If-Match header is malformed.", "If-Match");
        }

        if (IsWildcard)
        {
            if (resourceExists)
            {
                return;
            }

            throw new OrderPreconditionException(
                $"The {resourceName} does not exist, so the If-Match wildcard cannot be satisfied.",
                isMissingPrecondition: false);
        }

        if (!resourceExists ||
            !StrongTags.Any(tag => string.Equals(tag, currentStrongTag, StringComparison.Ordinal)))
        {
            throw new OrderPreconditionException(
                $"The {resourceName} version does not match the current server state. Refresh and retry.",
                isMissingPrecondition: false);
        }
    }
}
