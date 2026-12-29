namespace RetailFlow.Application.Identity;

public enum MembershipIdentityLookupStatus
{
    Found = 1,
    NotFound = 2,
    AmbiguousCollision = 3
}

public sealed record MembershipIdentityLookupResult(
    MembershipIdentityLookupStatus Status,
    Guid? UserId,
    Guid? StoreId,
    string? NormalizedEmail)
{
    public static MembershipIdentityLookupResult NotFound() =>
        new(MembershipIdentityLookupStatus.NotFound, null, null, null);

    public static MembershipIdentityLookupResult AmbiguousCollision() =>
        new(MembershipIdentityLookupStatus.AmbiguousCollision, null, null, null);

    public static MembershipIdentityLookupResult Found(Guid userId, Guid storeId, string normalizedEmail) =>
        new(MembershipIdentityLookupStatus.Found, userId, storeId, normalizedEmail);
}

public interface IMembershipIdentityResolver
{
    Task<MembershipIdentityLookupResult> ResolveByEmailAsync(
        string email,
        CancellationToken cancellationToken);

    Task<MembershipIdentityLookupResult> ResolveByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken);
}
