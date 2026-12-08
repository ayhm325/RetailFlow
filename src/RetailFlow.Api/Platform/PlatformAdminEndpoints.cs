using System.Security.Claims;

using RetailFlow.Api.Hosting;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Api.Platform;

public static class PlatformAdminEndpoints
{
    public static WebApplication MapPlatformAdminEndpoints(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var platformRoot = app.MapGroup("/api/platform")
            .WithTags("PlatformAdmin")
            .RequireAuthorization("PlatformAdmin")
            .WithSensitiveNoStoreCacheControl();

        platformRoot.MapGet("/overview", async Task<IResult> (
            IPlatformStoreService platformService,
            CancellationToken ct) =>
        {
            var overview = await platformService.GetOverviewAsync(ct);
            return TypedResults.Ok(overview);
        });

        var group = app.MapGroup("/api/platform/stores")
            .WithTags("PlatformAdmin")
            .RequireAuthorization("PlatformAdmin")
            .WithSensitiveNoStoreCacheControl();

        group.MapGet("", async Task<IResult> (
            int? page,
            int? pageSize,
            string? search,
            StoreStatus? status,
            StoreType? storeType,
            string? sort,
            IPlatformStoreService platformService,
            CancellationToken ct) =>
        {
            var query = new PlatformStoreListQuery(
                Page: page ?? 1,
                PageSize: pageSize ?? 20,
                Search: search,
                Status: status,
                StoreType: storeType,
                Sort: sort);
            var result = await platformService.ListStoresAsync(query, ct);
            return TypedResults.Ok(result);
        });

        group.MapGet("/{storeId:guid}", async Task<IResult> (
            Guid storeId,
            IPlatformStoreService platformService,
            CancellationToken ct) =>
        {
            var details = await platformService.GetStoreDetailsAsync(storeId, ct);
            return details is null ? TypedResults.NotFound() : TypedResults.Ok(details);
        });

        group.MapGet("/{storeId:guid}/merchants", async Task<IResult> (
            Guid storeId,
            IPlatformStoreService platformService,
            CancellationToken ct) =>
        {
            var merchants = await platformService.ListStoreMerchantsAsync(storeId, ct);
            return merchants is null ? TypedResults.NotFound() : TypedResults.Ok(merchants);
        });

        group.MapGet("/{storeId:guid}/invitations", async Task<IResult> (
            Guid storeId,
            IPlatformStoreService platformService,
            CancellationToken ct) =>
        {
            var invitations = await platformService.ListStoreInvitationsAsync(storeId, ct);
            return invitations is null ? TypedResults.NotFound() : TypedResults.Ok(invitations);
        });

        group.MapPost("", async Task<IResult> (
            CreateStoreCommand command,
            IPlatformStoreService platformService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var store = await platformService.CreateStoreAsync(command, ct);
            loggerFactory.CreateLogger("RetailFlow.Audit.Platform")
                .LogInformation("Audit: StoreCreated StoreId={StoreId}", store.Id);
            return TypedResults.Created($"/api/stores/{store.Slug}", store);
        });

        group.MapPut("/{storeId:guid}", async Task<IResult> (
            Guid storeId,
            UpdatePlatformStoreCommand command,
            IPlatformStoreService platformService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var updated = await platformService.UpdateStoreAsync(storeId, command, ct);
            if (updated is null)
            {
                return TypedResults.NotFound();
            }

            loggerFactory.CreateLogger("RetailFlow.Audit.Platform")
                .LogInformation(
                    "Audit: StoreUpdated StoreId={StoreId} StoreType={StoreType}",
                    storeId,
                    updated.StoreType);
            return TypedResults.Ok(updated);
        });

        group.MapPost("/{storeId:guid}/approve", async Task<IResult> (
            Guid storeId,
            IPlatformStoreService platformService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var ok = await platformService.ApproveStoreAsync(storeId, ct);
            if (ok)
            {
                loggerFactory.CreateLogger("RetailFlow.Audit.Platform")
                    .LogInformation("Audit: StoreApproved StoreId={StoreId}", storeId);
            }

            return ok ? TypedResults.NoContent() : TypedResults.NotFound();
        });

        group.MapPost("/{storeId:guid}/reject", async Task<IResult> (
            Guid storeId,
            IPlatformStoreService platformService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var ok = await platformService.RejectStoreAsync(storeId, ct);
            if (ok)
            {
                loggerFactory.CreateLogger("RetailFlow.Audit.Platform")
                    .LogInformation("Audit: StoreRejected StoreId={StoreId}", storeId);
            }

            return ok ? TypedResults.NoContent() : TypedResults.NotFound();
        });

        group.MapPost("/{storeId:guid}/suspend", async Task<IResult> (
            Guid storeId,
            IPlatformStoreService platformService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var ok = await platformService.SuspendStoreAsync(storeId, ct);
            if (ok)
            {
                loggerFactory.CreateLogger("RetailFlow.Audit.Platform")
                    .LogInformation("Audit: StoreSuspended StoreId={StoreId}", storeId);
            }

            return ok ? TypedResults.NoContent() : TypedResults.NotFound();
        });

        group.MapPost("/{storeId:guid}/invitations", async Task<IResult> (
            Guid storeId,
            CreateMerchantInvitationCommand command,
            ClaimsPrincipal user,
            IPlatformStoreService platformService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var actorIdClaim = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(actorIdClaim, out var actorUserId) || actorUserId == Guid.Empty)
            {
                return TypedResults.Forbid();
            }

            var invitation = await platformService.CreateMerchantInvitationAsync(
                storeId,
                actorUserId,
                command,
                ct);
            if (invitation is null)
            {
                return TypedResults.NotFound();
            }

            loggerFactory.CreateLogger("RetailFlow.Audit.Platform")
                .LogInformation(
                    "Audit: MerchantInvitationCreated StoreId={StoreId} InvitationId={InvitationId} InvitedBy={InvitedBy}",
                    storeId,
                    invitation.Id,
                    actorUserId);

            return TypedResults.Created($"/api/platform/stores/{storeId}/invitations/{invitation.Id}", invitation);
        });

        group.MapPost("/{storeId:guid}/invitations/{invitationId:guid}/resend", async Task<IResult> (
            Guid storeId,
            Guid invitationId,
            IPlatformStoreService platformService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var invitation = await platformService.ResendMerchantInvitationAsync(storeId, invitationId, ct);
            if (invitation is null)
            {
                return TypedResults.NotFound();
            }

            loggerFactory.CreateLogger("RetailFlow.Audit.Platform")
                .LogInformation(
                    "Audit: MerchantInvitationResent StoreId={StoreId} InvitationId={InvitationId}",
                    storeId,
                    invitationId);

            return TypedResults.Ok(invitation);
        });

        group.MapPost("/{storeId:guid}/invitations/{invitationId:guid}/revoke", async Task<IResult> (
            Guid storeId,
            Guid invitationId,
            IPlatformStoreService platformService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var ok = await platformService.RevokeMerchantInvitationAsync(storeId, invitationId, ct);
            if (ok)
            {
                loggerFactory.CreateLogger("RetailFlow.Audit.Platform")
                    .LogInformation(
                        "Audit: MerchantInvitationRevoked StoreId={StoreId} InvitationId={InvitationId}",
                        storeId,
                        invitationId);
            }

            return ok ? TypedResults.NoContent() : TypedResults.NotFound();
        });

        // Deprecated legacy direct creation path: blocked in Production unless explicitly enabled for non-Production fixtures.
        group.MapPost("/{storeId:guid}/merchant-owner", async Task<IResult> (
            Guid storeId,
            CreateMerchantUserCommand command,
            IAuthService authService,
            IHostEnvironment environment,
            IConfiguration configuration,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var allowLegacy = !environment.IsProduction()
                && configuration.GetValue("PlatformSecurity:AllowLegacyDirectMerchantCreation", true);
            if (!allowLegacy)
            {
                return TypedResults.Problem(
                    title: "Legacy endpoint deprecated",
                    detail: "Direct merchant-owner password assignment is disabled. Use the merchant invitation workflow.",
                    statusCode: StatusCodes.Status410Gone);
            }

            var user = await authService.CreateMerchantOwnerAsync(storeId, command, ct);
            loggerFactory.CreateLogger("RetailFlow.Audit.Platform")
                .LogWarning(
                    "Audit: LegacyMerchantOwnerCreated StoreId={StoreId} UserId={UserId}",
                    storeId,
                    user.UserId);
            return TypedResults.Created($"/api/platform/stores/{storeId}/merchant-owner", user);
        });

        var usersGroup = app.MapGroup("/api/platform/users")
            .WithTags("PlatformAdmin")
            .RequireAuthorization("PlatformAdmin")
            .WithSensitiveNoStoreCacheControl();

        usersGroup.MapPost("/{userId:guid}/deactivate", async Task<IResult> (
            Guid userId,
            IAuthService authService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var ok = await authService.DeactivateUserAsync(userId, ct);
            if (ok)
            {
                loggerFactory.CreateLogger("RetailFlow.Audit.Platform")
                    .LogInformation("Audit: UserDeactivated TargetUserId={TargetUserId}", userId);
            }

            return ok ? TypedResults.NoContent() : TypedResults.NotFound();
        });

        return app;
    }
}
