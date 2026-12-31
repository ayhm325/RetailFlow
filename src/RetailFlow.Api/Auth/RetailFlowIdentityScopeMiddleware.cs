using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using RetailFlow.Application.Stores;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.Auth;

/// <summary>
/// Resolves the tenant IdentityLookupScope AFTER routing and BEFORE UseAuthentication()
/// so CookieAuthentication / SecurityStampValidator / ScopedUserStore always run within a verified tenant scope.
/// Fails closed if a store slug does not resolve to an active store.
/// </summary>
public sealed class RetailFlowIdentityScopeMiddleware
{
    private readonly RequestDelegate _next;

    public RetailFlowIdentityScopeMiddleware(RequestDelegate next)
    {
        _next = next ?? throw new ArgumentNullException(nameof(next));
    }

    public async Task InvokeAsync(
        HttpContext context,
        IStoreDirectoryResolver storeDirectoryResolver,
        IStoreRequestContextAccessor storeContextAccessor,
        IIdentityLookupScopeAccessor scopeAccessor,
        RetailFlowDbContext dbContext)
    {
        var metadata = context.GetEndpoint()?.Metadata.GetMetadata<IdentityScopeMetadata>();

        if (metadata?.ScopeType == IdentityScopeType.Platform ||
            (metadata is null && context.Request.Path.StartsWithSegments("/api/platform", StringComparison.OrdinalIgnoreCase)))
        {
            scopeAccessor.SetCurrent(IdentityLookupScope.ForPlatform());
            await _next(context);
            return;
        }

        if (metadata?.ScopeType == IdentityScopeType.Company ||
            (metadata is null &&
             (context.Request.Path.StartsWithSegments("/api/companies", StringComparison.OrdinalIgnoreCase) ||
              context.Request.Path.StartsWithSegments("/api/merchant-accounts", StringComparison.OrdinalIgnoreCase))))
        {
            var companySlug = context.GetRouteValue("companySlug") as string;
            var rawAccountId = context.GetRouteValue("merchantAccountId") as string;

            Guid? resolvedAccountId = null;
            if (!string.IsNullOrWhiteSpace(companySlug))
            {
                var normalizedSlug = companySlug.Trim().ToLowerInvariant();
                resolvedAccountId = await dbContext.MerchantAccounts
                    .AsNoTracking()
                    .Where(a => a.Slug == normalizedSlug && a.Status == MerchantAccountStatus.Active)
                    .Select(a => (Guid?)a.Id)
                    .SingleOrDefaultAsync(context.RequestAborted);
            }
            else if (Guid.TryParse(rawAccountId, out var parsedAccountId) && parsedAccountId != Guid.Empty)
            {
                resolvedAccountId = await dbContext.MerchantAccounts
                    .AsNoTracking()
                    .Where(a => a.Id == parsedAccountId && a.Status == MerchantAccountStatus.Active)
                    .Select(a => (Guid?)a.Id)
                    .SingleOrDefaultAsync(context.RequestAborted);
            }

            if (!resolvedAccountId.HasValue)
            {
                await WriteCompanyNotFoundAsync(context);
                return;
            }

            scopeAccessor.SetCurrent(IdentityLookupScope.ForCompany(resolvedAccountId.Value));
            await _next(context);
            return;
        }

        var isStoreScoped = metadata?.ScopeType == IdentityScopeType.Store ||
            (metadata is null && context.Request.RouteValues.ContainsKey("slug"));

        if (isStoreScoped)
        {
            var slug = context.GetRouteValue("slug") as string;
            if (string.IsNullOrWhiteSpace(slug))
            {
                await WriteStoreNotFoundAsync(context);
                return;
            }

            var isMerchantManagementRoute = IsMerchantManagementRoute(context.Request.Path);
            StoreRequestContext? store;
            if (isMerchantManagementRoute)
            {
                var manageable = await storeDirectoryResolver.ResolveManageableStoreAsync(
                    slug,
                    context.RequestAborted);
                if (manageable is not null)
                {
                    context.Items[RetailFlow.Api.Merchant.ManageableStoreResolutionEndpointFilter.HttpContextItemKey] = manageable;
                }

                store = manageable?.Store;
            }
            else
            {
                store = await storeDirectoryResolver.ResolveActiveStoreAsync(
                    slug,
                    context.RequestAborted);
            }

            if (store is null)
            {
                await WriteStoreNotFoundAsync(context);
                return;
            }

            storeContextAccessor.SetCurrent(store);
            scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(store.StoreId));
        }

        await _next(context);
    }

    private static bool IsMerchantManagementRoute(PathString path)
    {
        var value = path.Value;
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        // Match /api/stores/{slug}/merchant or /api/stores/{slug}/merchant/...
        return value.Contains("/merchant/", StringComparison.OrdinalIgnoreCase) ||
               value.EndsWith("/merchant", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task WriteCompanyNotFoundAsync(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        var problemDetailsService = context.RequestServices.GetService<IProblemDetailsService>();
        if (problemDetailsService is not null)
        {
            await problemDetailsService.WriteAsync(new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails = new ProblemDetails
                {
                    Status = StatusCodes.Status404NotFound,
                    Title = "Company not found",
                    Detail = "The requested company was not found or is not active."
                }
            });
        }
    }

    private static async Task WriteStoreNotFoundAsync(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        var problemDetailsService = context.RequestServices.GetService<IProblemDetailsService>();
        if (problemDetailsService is not null)
        {
            await problemDetailsService.WriteAsync(new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails = new ProblemDetails
                {
                    Status = StatusCodes.Status404NotFound,
                    Title = "Store not found",
                    Detail = "The requested store was not found or is not publicly available."
                }
            });
        }
    }
}
