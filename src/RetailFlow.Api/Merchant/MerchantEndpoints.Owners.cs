using System.Security.Claims;

using RetailFlow.Api.Hosting;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;

namespace RetailFlow.Api.Merchant;

public static partial class MerchantEndpoints
{
    private static void MapOwnerEndpoints(RouteGroupBuilder rootGroup)
    {
        var readGroup = rootGroup.MapGroup("")
            .AddEndpointFilter<RequireMerchantAccountOwnerEndpointFilter>();

        var mutateGroup = rootGroup.MapGroup("")
            .AddEndpointFilter<RequireFoundingOwnerEndpointFilter>();

        readGroup.MapGet("/owners", async Task<IResult> (
            IStoreRequestContextAccessor accessor,
            IMerchantStoreOwnerInvitationService ownerService,
            CancellationToken ct) =>
        {
            var owners = await ownerService.ListStoreMerchantsAsync(accessor.Current!.StoreId, ct);
            return owners is null ? TypedResults.NotFound() : TypedResults.Ok(owners);
        });

        readGroup.MapGet("/owner-invitations", async Task<IResult> (
            IStoreRequestContextAccessor accessor,
            IMerchantStoreOwnerInvitationService ownerService,
            CancellationToken ct) =>
        {
            var invitations = await ownerService.ListStoreInvitationsAsync(accessor.Current!.StoreId, ct);
            return invitations is null ? TypedResults.NotFound() : TypedResults.Ok(invitations);
        });

        // F01B-09 (2026-12-30 Owner Decision): Legacy Merchant Owner invitation creation and resend are retired.
        // Mapped on rootGroup (inside MerchantPortal auth, outside RequireFoundingOwnerEndpointFilter) so
        // unauthenticated callers receive 401 and all authenticated merchant roles receive 410 Gone uniformly.
        // GET and /revoke remain available transitionally for cleanup of existing pending legacy rows.
        rootGroup.MapPost("/owner-invitations", (HttpContext httpContext) =>
        {
            httpContext.Response.Headers.CacheControl = "no-store";
            return TypedResults.Problem(
                title: "Legacy merchant owner invitation disabled",
                detail: "Additional Owner and legacy Merchant Owner invitations are permanently disabled.",
                statusCode: StatusCodes.Status410Gone,
                extensions: new Dictionary<string, object?>
                {
                    ["code"] = "LEGACY_MERCHANT_OWNER_INVITATION_DISABLED"
                });
        });

        rootGroup.MapPost("/owner-invitations/{invitationId:guid}/resend", (HttpContext httpContext) =>
        {
            httpContext.Response.Headers.CacheControl = "no-store";
            return TypedResults.Problem(
                title: "Legacy merchant owner invitation resend disabled",
                detail: "Resending legacy Merchant Owner invitations is permanently disabled.",
                statusCode: StatusCodes.Status410Gone,
                extensions: new Dictionary<string, object?>
                {
                    ["code"] = "LEGACY_MERCHANT_OWNER_INVITATION_DISABLED"
                });
        });

        mutateGroup.MapPost("/owner-invitations/{invitationId:guid}/revoke", async Task<IResult> (
            Guid invitationId,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantStoreOwnerInvitationService ownerService,
            CancellationToken ct) =>
        {
            var storeId = accessor.Current!.StoreId;
            if (!TryGetActor(httpContext, user, out _, out var actor))
            {
                return TypedResults.Forbid();
            }

            var revoked = await ownerService.RevokeMerchantInvitationAsync(storeId, invitationId, actor, ct);
            return revoked ? TypedResults.NoContent() : TypedResults.NotFound();
        });

        // Phase 2.3.2 (Option 1): Global user deactivation/reactivation is a PlatformAdmin-only operation.
        // Merchant-side governance must use account-scoped membership revocation/reactivation (A-006 / A-007).
        mutateGroup.MapPost("/owners/{userId:guid}/deactivate", (HttpContext httpContext) =>
        {
            httpContext.Response.Headers.CacheControl = "no-store";
            return TypedResults.Problem(
                statusCode: StatusCodes.Status410Gone,
                title: "Global user deactivation disabled for merchant workflows",
                detail: "Merchant governance cannot deactivate global user accounts. Use POST /api/merchant-accounts/{merchantAccountId}/memberships/{membershipId}/revoke instead.",
                type: "about:blank",
                instance: httpContext.Request.Path,
                extensions: new Dictionary<string, object?> { ["code"] = "global_user_deactivation_disabled_for_merchant" });
        });

        mutateGroup.MapPost("/owners/{userId:guid}/reactivate", (HttpContext httpContext) =>
        {
            httpContext.Response.Headers.CacheControl = "no-store";
            return TypedResults.Problem(
                statusCode: StatusCodes.Status410Gone,
                title: "Global user reactivation disabled for merchant workflows",
                detail: "Merchant governance cannot reactivate global user accounts. Use POST /api/merchant-accounts/{merchantAccountId}/memberships/{membershipId}/reactivate instead.",
                type: "about:blank",
                instance: httpContext.Request.Path,
                extensions: new Dictionary<string, object?> { ["code"] = "global_user_reactivation_disabled_for_merchant" });
        });
    }

    private static bool TryGetActor(
        HttpContext httpContext,
        ClaimsPrincipal user,
        out Guid actorId,
        out PlatformAuditActor actor)
    {
        if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out actorId) || actorId == Guid.Empty)
        {
            actor = new PlatformAuditActor(null, null);
            return false;
        }

        var correlationId = string.IsNullOrWhiteSpace(httpContext.TraceIdentifier)
            ? null
            : httpContext.TraceIdentifier.Trim();
        var ipAddress = httpContext.Connection.RemoteIpAddress?.ToString();
        actor = new PlatformAuditActor(actorId, user.FindFirstValue(ClaimTypes.Email), correlationId, ipAddress);
        return true;
    }
}
