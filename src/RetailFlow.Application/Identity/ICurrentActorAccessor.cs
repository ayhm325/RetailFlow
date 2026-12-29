namespace RetailFlow.Application.Identity;

public enum ActorKind
{
    InteractiveUser = 1,
    PlatformAdmin = 2
}

/// <summary>
/// Authenticated actor identity resolved from a trusted authentication boundary
/// (for example, ASP.NET Core validated cookie principal).
/// </summary>
public sealed record AuthenticatedActor(
    Guid UserId,
    ActorKind Kind,
    Guid? HomeStoreId = null);

/// <summary>
/// Scoped accessor for the currently authenticated actor.
/// Returns <c>null</c> outside an authenticated context so callers fail closed.
/// </summary>
public interface ICurrentActorAccessor
{
    AuthenticatedActor? Current { get; }
}
