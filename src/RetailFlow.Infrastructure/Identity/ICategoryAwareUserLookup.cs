using RetailFlow.Domain.Identity;

namespace RetailFlow.Infrastructure.Identity;

/// <summary>
/// Explicit, scope-and-category-aware identity lookup contract.
/// Required whenever <see cref="IdentityLookupScope"/> allows multiple distinct <c>UserId</c> accounts
/// to share the same <c>NormalizedEmail</c> (e.g. Store scope with Customer + StoreManager/StoreStaff).
/// </summary>
public interface ICategoryAwareUserLookup
{
    Task<RetailFlowIdentityUser?> FindByEmailAndCategoryAsync(
        IdentityLookupScope scope,
        string email,
        IdentityCategory category,
        CancellationToken cancellationToken);
}
