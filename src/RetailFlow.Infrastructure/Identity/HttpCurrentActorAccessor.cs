using System.Security.Claims;

using Microsoft.AspNetCore.Http;

using RetailFlow.Application.Identity;
using RetailFlow.Domain.Identity;

namespace RetailFlow.Infrastructure.Identity;

/// <summary>
/// Resolves <see cref="ICurrentActorAccessor.Current"/> from the validated ASP.NET Core
/// <see cref="HttpContext.User"/> principal only (never from request headers, route, or body).
/// </summary>
public sealed class HttpCurrentActorAccessor : ICurrentActorAccessor
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public HttpCurrentActorAccessor(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public AuthenticatedActor? Current
    {
        get
        {
            var user = _httpContextAccessor.HttpContext?.User;
            if (user?.Identity?.IsAuthenticated != true)
            {
                return null;
            }

            if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) ||
                userId == Guid.Empty)
            {
                return null;
            }

            var kind = user.IsInRole(IdentityRoleNames.PlatformAdmin)
                ? ActorKind.PlatformAdmin
                : ActorKind.InteractiveUser;

            Guid? homeStoreId = Guid.TryParse(user.FindFirstValue("store_id"), out var parsedStoreId) &&
                                parsedStoreId != Guid.Empty
                ? parsedStoreId
                : null;

            return new AuthenticatedActor(userId, kind, homeStoreId);
        }
    }
}
