using RetailFlow.Domain.Identity;

namespace RetailFlow.Infrastructure.Identity;

/// <summary>
/// Exception thrown when an unqualified email lookup (such as <c>UserManager.FindByEmailAsync</c>)
/// matches multiple distinct scoped identities within the active <see cref="IdentityLookupScope"/>.
/// Callers in multi-identity scopes MUST use <see cref="ICategoryAwareUserLookup"/>.
/// </summary>
public sealed class AmbiguousIdentityLookupException : InvalidOperationException
{
    public AmbiguousIdentityLookupException(IdentityScopeType scopeType, int matchCount)
        : base($"Ambiguous email lookup in scope '{scopeType}': matched {matchCount} identities. Use {nameof(ICategoryAwareUserLookup)}.FindByEmailAndCategoryAsync with an explicit IdentityCategory.")
    {
        ScopeType = scopeType;
        MatchCount = matchCount;
    }

    public IdentityScopeType ScopeType { get; }

    public int MatchCount { get; }
}
