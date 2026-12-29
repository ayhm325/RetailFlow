using System.Security.Claims;

using RetailFlow.Api.Hosting;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;

namespace RetailFlow.Api.Merchant;

public static partial class MerchantEndpoints
{
    public sealed record MerchantInviteOwnerRequest(string Email, string TwoFactorCode);
    public sealed record MerchantOwnerStepUpRequest(string TwoFactorCode, string? Reason = null);

    private static void MapOwnerEndpoints(RouteGroupBuilder rootGroup)
    {
        var group = rootGroup.MapGroup("")
            .AddEndpointFilter<RequireMerchantAccountOwnerEndpointFilter>();

        group.MapGet("/owners", async Task<IResult> (
            IStoreRequestContextAccessor accessor,
            IPlatformStoreService storeService,
            CancellationToken ct) =>
        {
            var owners = await storeService.ListStoreMerchantsAsync(accessor.Current!.StoreId, ct);
            return owners is null ? TypedResults.NotFound() : TypedResults.Ok(owners);
        });

        group.MapGet("/owner-invitations", async Task<IResult> (
            IStoreRequestContextAccessor accessor,
            IPlatformStoreService storeService,
            CancellationToken ct) =>
        {
            var invitations = await storeService.ListStoreInvitationsAsync(accessor.Current!.StoreId, ct);
            return invitations is null ? TypedResults.NotFound() : TypedResults.Ok(invitations);
        });

        group.MapPost("/owner-invitations", async Task<IResult> (
            MerchantInviteOwnerRequest request,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IAuthService authService,
            IPlatformStoreService storeService,
            CancellationToken ct) =>
        {
            var storeId = accessor.Current!.StoreId;
            if (!TryGetActor(httpContext, user, out var actorId, out var actor))
            {
                return TypedResults.Forbid();
            }

            var stepUp = await authService.VerifyFreshTotpForMerchantOperationAsync(
                storeId, actorId, request.TwoFactorCode, ct);
            if (stepUp != FreshTotpVerificationStatus.Succeeded)
            {
                return MapFreshTotpFailure(httpContext, stepUp);
            }

            var invitation = await storeService.CreateMerchantInvitationAsync(
                storeId,
                actorId,
                new CreateMerchantInvitationCommand(request.Email),
                actor,
                ct);
            return invitation is null
                ? TypedResults.NotFound()
                : TypedResults.Created($"/api/stores/{accessor.Current.StoreSlug}/merchant/owner-invitations/{invitation.Id}", invitation);
        });

        group.MapPost("/owner-invitations/{invitationId:guid}/resend", async Task<IResult> (
            Guid invitationId,
            MerchantOwnerStepUpRequest request,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IAuthService authService,
            IPlatformStoreService storeService,
            CancellationToken ct) =>
        {
            var storeId = accessor.Current!.StoreId;
            if (!TryGetActor(httpContext, user, out var actorId, out var actor))
            {
                return TypedResults.Forbid();
            }

            var stepUp = await authService.VerifyFreshTotpForMerchantOperationAsync(
                storeId, actorId, request.TwoFactorCode, ct);
            if (stepUp != FreshTotpVerificationStatus.Succeeded)
            {
                return MapFreshTotpFailure(httpContext, stepUp);
            }

            var resent = await storeService.ResendMerchantInvitationAsync(storeId, invitationId, actor, ct);
            return resent is null ? TypedResults.NotFound() : TypedResults.Ok(resent);
        });

        group.MapPost("/owner-invitations/{invitationId:guid}/revoke", async Task<IResult> (
            Guid invitationId,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IPlatformStoreService storeService,
            CancellationToken ct) =>
        {
            var storeId = accessor.Current!.StoreId;
            if (!TryGetActor(httpContext, user, out _, out var actor))
            {
                return TypedResults.Forbid();
            }

            var revoked = await storeService.RevokeMerchantInvitationAsync(storeId, invitationId, actor, ct);
            return revoked ? TypedResults.NoContent() : TypedResults.NotFound();
        });

        group.MapPost("/owners/{userId:guid}/deactivate", async Task<IResult> (
            Guid userId,
            MerchantOwnerStepUpRequest request,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IAuthService authService,
            CancellationToken ct) =>
        {
            var storeId = accessor.Current!.StoreId;
            if (!TryGetActor(httpContext, user, out var actorId, out var actor))
            {
                return TypedResults.Forbid();
            }

            var stepUp = await authService.VerifyFreshTotpForMerchantOperationAsync(
                storeId, actorId, request.TwoFactorCode, ct);
            if (stepUp != FreshTotpVerificationStatus.Succeeded)
            {
                return MapFreshTotpFailure(httpContext, stepUp);
            }

            var status = await authService.DeactivateMerchantOwnerAsync(
                storeId,
                userId,
                actor.UserId,
                actor.Email,
                ct,
                reason: request.Reason,
                correlationId: actor.CorrelationId,
                ipAddress: actor.IpAddress);

            return MapMerchantGovernanceResult(status);
        });

        group.MapPost("/owners/{userId:guid}/reactivate", async Task<IResult> (
            Guid userId,
            MerchantOwnerStepUpRequest request,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IAuthService authService,
            CancellationToken ct) =>
        {
            var storeId = accessor.Current!.StoreId;
            if (!TryGetActor(httpContext, user, out var actorId, out var actor))
            {
                return TypedResults.Forbid();
            }

            var stepUp = await authService.VerifyFreshTotpForMerchantOperationAsync(
                storeId, actorId, request.TwoFactorCode, ct);
            if (stepUp != FreshTotpVerificationStatus.Succeeded)
            {
                return MapFreshTotpFailure(httpContext, stepUp);
            }

            var status = await authService.ReactivateMerchantOwnerAsync(
                storeId,
                userId,
                actor.UserId,
                actor.Email,
                ct,
                reason: request.Reason,
                correlationId: actor.CorrelationId,
                ipAddress: actor.IpAddress);

            return MapMerchantGovernanceResult(status);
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

    private static IResult MapFreshTotpFailure(HttpContext httpContext, FreshTotpVerificationStatus status) => status switch
    {
        FreshTotpVerificationStatus.MfaNotEnrolled => TypedResults.Problem(
            statusCode: StatusCodes.Status403Forbidden,
            title: "MFA Enrollment Required",
            detail: "Fresh TOTP authentication requires an enrolled authenticator app.",
            type: "about:blank",
            instance: httpContext.Request.Path,
            extensions: new Dictionary<string, object?> { ["code"] = "mfa_enrollment_required" }),
        FreshTotpVerificationStatus.LockedOut => TypedResults.Problem(
            statusCode: StatusCodes.Status429TooManyRequests,
            title: "MFA Temporarily Locked",
            detail: "Too many failed verification attempts. Try again later.",
            type: "about:blank",
            instance: httpContext.Request.Path,
            extensions: new Dictionary<string, object?> { ["code"] = "mfa_locked_out" }),
        FreshTotpVerificationStatus.Replayed => TypedResults.Problem(
            statusCode: StatusCodes.Status403Forbidden,
            title: "Verification Code Already Used",
            detail: "Wait for a fresh authenticator code and try again.",
            type: "about:blank",
            instance: httpContext.Request.Path,
            extensions: new Dictionary<string, object?> { ["code"] = "totp_replayed" }),
        FreshTotpVerificationStatus.Forbidden => TypedResults.Forbid(),
        _ => TypedResults.Problem(
            statusCode: StatusCodes.Status403Forbidden,
            title: "Fresh TOTP Required",
            detail: "A valid fresh authenticator code is required for this ownership operation.",
            type: "about:blank",
            instance: httpContext.Request.Path,
            extensions: new Dictionary<string, object?> { ["code"] = "invalid_totp" })
    };

    private static IResult MapMerchantGovernanceResult(AccountGovernanceStatus status) => status switch
    {
        AccountGovernanceStatus.Succeeded => TypedResults.NoContent(),
        AccountGovernanceStatus.NotFound => TypedResults.NotFound(),
        AccountGovernanceStatus.Forbidden => TypedResults.Forbid(),
        AccountGovernanceStatus.SelfDeactivationBlocked => TypedResults.Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: "Self-deactivation Blocked",
            detail: "You cannot deactivate your own active account.",
            extensions: new Dictionary<string, object?> { ["code"] = "self_deactivation_blocked" }),
        AccountGovernanceStatus.LastActiveOwnerBlocked => TypedResults.Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: "Last Active Owner Protected",
            detail: "An Active store must retain at least one active MerchantOwner account.",
            extensions: new Dictionary<string, object?> { ["code"] = "last_active_owner_blocked" }),
        _ => TypedResults.Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: "Ownership Governance Operation Failed")
    };
}
