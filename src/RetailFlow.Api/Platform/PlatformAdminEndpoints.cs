using RetailFlow.Api.Hosting;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;

namespace RetailFlow.Api.Platform;

public static class PlatformAdminEndpoints
{
    public static WebApplication MapPlatformAdminEndpoints(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app.MapGroup("/api/platform/stores")
            .WithTags("PlatformAdmin")
            .RequireAuthorization("PlatformAdmin")
            .WithSensitiveNoStoreCacheControl();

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

        group.MapPost("/{storeId:guid}/merchant-owner", async Task<IResult> (
            Guid storeId,
            CreateMerchantUserCommand command,
            IAuthService authService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var user = await authService.CreateMerchantOwnerAsync(storeId, command, ct);
            loggerFactory.CreateLogger("RetailFlow.Audit.Platform")
                .LogInformation("Audit: MerchantOwnerCreated StoreId={StoreId} UserId={UserId}", storeId, user.UserId);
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
