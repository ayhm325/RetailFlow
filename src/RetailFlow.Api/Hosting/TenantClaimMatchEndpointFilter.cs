using System.Security.Claims;

using RetailFlow.Api.Hosting;
using RetailFlow.Application.Stores;

namespace RetailFlow.Api.Merchant;

public sealed class TenantClaimMatchEndpointFilter : IEndpointFilter
{
    private readonly IStoreRequestContextAccessor _storeContextAccessor;

    public TenantClaimMatchEndpointFilter(IStoreRequestContextAccessor storeContextAccessor)
    {
        _storeContextAccessor = storeContextAccessor;
    }

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var store = _storeContextAccessor.Current;
        var claimStoreId = context.HttpContext.User.FindFirstValue("store_id");

        if (store is null || !Guid.TryParse(claimStoreId, out var userStoreId) || userStoreId != store.StoreId)
        {
            using var activity = RetailFlowTelemetry.StartSecurityActivity("security.tenant_boundary_violation", store?.StoreId);
            RetailFlowTelemetry.TenantBoundaryViolations.Add(1);
            var loggerFactory = context.HttpContext.RequestServices.GetService<ILoggerFactory>();
            loggerFactory?.CreateLogger("RetailFlow.Audit.Security")
                .LogWarning("Audit: TenantBoundaryViolation Path={Path}", context.HttpContext.Request.Path.Value);
            return TypedResults.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Tenant mismatch",
                detail: "Your active session does not belong to this store.",
                extensions: new Dictionary<string, object?> { ["code"] = "TENANT_MISMATCH" });
        }

        return await next(context);
    }
}
