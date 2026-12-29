using RetailFlow.Application.Identity;

namespace RetailFlow.Api.IntegrationTests;

internal sealed class TestCurrentActorAccessor : ICurrentActorAccessor
{
    private AuthenticatedActor? _current;

    public TestCurrentActorAccessor(AuthenticatedActor? current = null)
    {
        _current = current;
    }

    public AuthenticatedActor? Current => _current;

    public void Set(AuthenticatedActor? actor) => _current = actor;

    public static TestCurrentActorAccessor ForUser(Guid userId, Guid? homeStoreId = null) =>
        new(new AuthenticatedActor(userId, ActorKind.InteractiveUser, homeStoreId));

    public static TestCurrentActorAccessor ForPlatformAdmin(Guid adminUserId) =>
        new(new AuthenticatedActor(adminUserId, ActorKind.PlatformAdmin));

    public static TestCurrentActorAccessor Anonymous() => new(null);
}
