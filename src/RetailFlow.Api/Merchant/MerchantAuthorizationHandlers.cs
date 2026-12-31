using System.Security.Claims;

using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.Merchant;

public sealed record StoreOperationRequirement(
    StoreMembershipRole MinimumRole = StoreMembershipRole.StoreStaff,
    bool AllowReadOnlyStore = true) : IAuthorizationRequirement;

public sealed record StoreOperationResource(
    Guid StoreId,
    Guid MerchantAccountId,
    bool IsReadOnly);

public sealed record MerchantAccountOperationRequirement(
    MerchantAccountMembershipRole MinimumRole = MerchantAccountMembershipRole.Admin,
    bool RequireFoundingOwner = false) : IAuthorizationRequirement;

public sealed record MerchantAccountResource(Guid MerchantAccountId);

public sealed record CachedAccountAccess(
    MerchantAccountStatus AccountStatus,
    Guid? MembershipId,
    MerchantAccountMembershipRole? Role,
    MembershipStatus? MembershipStatus,
    Guid? FoundingOwnerMembershipId = null)
{
    public bool IsMerchantAccountOwner =>
        AccountStatus == MerchantAccountStatus.Active &&
        MembershipStatus == Domain.Identity.MembershipStatus.Active &&
        Role == MerchantAccountMembershipRole.Owner;

    public bool IsFoundingOwner =>
        IsMerchantAccountOwner &&
        FoundingOwnerMembershipId.HasValue &&
        MembershipId.HasValue &&
        MembershipId.Value == FoundingOwnerMembershipId.Value;
}

public sealed record CachedStoreAccess(
    MerchantAccountStatus AccountStatus,
    Guid? ParentMembershipId,
    MembershipStatus? ParentStatus,
    StoreMembershipRole? StoreRole,
    MembershipStatus? StoreStatus);

/// <summary>
/// Request-scoped memoization cache so Layer 3 authorization handlers execute at most
/// 1 DB lookup per (userId, merchantAccountId) or (userId, storeId) per HTTP request.
/// </summary>
public sealed class MerchantAuthorizationCache
{
    private readonly RetailFlowDbContext _dbContext;
    private readonly Dictionary<(Guid UserId, Guid MerchantAccountId), CachedAccountAccess> _accountCache = new();
    private readonly Dictionary<(Guid UserId, Guid StoreId), CachedStoreAccess> _storeCache = new();

    public MerchantAuthorizationCache(RetailFlowDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<CachedAccountAccess> GetAccountAccessAsync(
        Guid userId,
        Guid merchantAccountId,
        CancellationToken cancellationToken)
    {
        var key = (userId, merchantAccountId);
        if (_accountCache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var userActive = await _dbContext.Users
            .AsNoTracking()
            .AnyAsync(u => u.Id == userId && u.IsActive, cancellationToken);

        if (!userActive)
        {
            var inactiveResult = new CachedAccountAccess(MerchantAccountStatus.Suspended, null, null, null, null);
            _accountCache[key] = inactiveResult;
            return inactiveResult;
        }

        var row = await _dbContext.MerchantAccounts
            .AsNoTracking()
            .Where(ma => ma.Id == merchantAccountId)
            .Select(ma => new
            {
                ma.Status,
                ma.FoundingOwnerMembershipId,
                Membership = _dbContext.MerchantAccountMemberships
                    .Where(mam => mam.MerchantAccountId == merchantAccountId && mam.UserId == userId)
                    .Select(mam => new { mam.Id, mam.Role, mam.Status })
                    .FirstOrDefault()
            })
            .SingleOrDefaultAsync(cancellationToken);

        var result = row is null
            ? new CachedAccountAccess(MerchantAccountStatus.Suspended, null, null, null, null)
            : new CachedAccountAccess(
                row.Status,
                row.Membership?.Id,
                row.Membership?.Role,
                row.Membership?.Status,
                row.FoundingOwnerMembershipId);

        _accountCache[key] = result;
        return result;
    }

    public async Task<CachedStoreAccess> GetStoreAccessAsync(
        Guid userId,
        Guid storeId,
        Guid merchantAccountId,
        CancellationToken cancellationToken)
    {
        var key = (userId, storeId);
        if (_storeCache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var userActive = await _dbContext.Users
            .AsNoTracking()
            .AnyAsync(u => u.Id == userId && u.IsActive, cancellationToken);

        if (!userActive)
        {
            var inactiveStoreResult = new CachedStoreAccess(MerchantAccountStatus.Suspended, null, null, null, null);
            _storeCache[key] = inactiveStoreResult;
            return inactiveStoreResult;
        }

        var row = await _dbContext.MerchantAccounts
            .AsNoTracking()
            .Where(ma => ma.Id == merchantAccountId)
            .Select(ma => new
            {
                ma.Status,
                Membership = _dbContext.MerchantAccountMemberships
                    .Where(mam => mam.MerchantAccountId == merchantAccountId && mam.UserId == userId)
                    .Select(mam => new
                    {
                        mam.Id,
                        mam.Status,
                        Store = _dbContext.StoreMemberships
                            .Where(sm => sm.StoreId == storeId && sm.MerchantAccountMembershipId == mam.Id)
                            .Select(sm => new { sm.Role, sm.Status })
                            .FirstOrDefault()
                    })
                    .FirstOrDefault()
            })
            .SingleOrDefaultAsync(cancellationToken);

        var result = row is null
            ? new CachedStoreAccess(MerchantAccountStatus.Suspended, null, null, null, null)
            : new CachedStoreAccess(
                row.Status,
                row.Membership?.Id,
                row.Membership?.Status,
                row.Membership?.Store?.Role,
                row.Membership?.Store?.Status);

        _storeCache[key] = result;
        return result;
    }
}

public sealed class StoreOperationAuthHandler
    : AuthorizationHandler<StoreOperationRequirement, StoreOperationResource>
{
    private readonly MerchantAuthorizationCache _cache;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public StoreOperationAuthHandler(
        MerchantAuthorizationCache cache,
        IHttpContextAccessor httpContextAccessor)
    {
        _cache = cache;
        _httpContextAccessor = httpContextAccessor;
    }

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        StoreOperationRequirement requirement,
        StoreOperationResource resource)
    {
        if (context.User.Identity?.IsAuthenticated != true ||
            context.User.IsInRole(nameof(AppRole.PlatformAdmin)))
        {
            return;
        }

        if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) ||
            userId == Guid.Empty)
        {
            return;
        }

        if (resource.IsReadOnly && !requirement.AllowReadOnlyStore)
        {
            return;
        }

        var ct = _httpContextAccessor.HttpContext?.RequestAborted ?? CancellationToken.None;
        var access = await _cache.GetStoreAccessAsync(
            userId,
            resource.StoreId,
            resource.MerchantAccountId,
            ct);

        if (access.AccountStatus != MerchantAccountStatus.Active)
        {
            return;
        }

        if (access.ParentStatus != MembershipStatus.Active ||
            access.StoreStatus != MembershipStatus.Active ||
            !access.StoreRole.HasValue)
        {
            return;
        }

        // Smaller numeric value = higher privilege (StoreManager=1 < StoreStaff=2).
        if (access.StoreRole.Value <= requirement.MinimumRole)
        {
            context.Succeed(requirement);
        }
    }
}

public sealed class MerchantAccountAuthHandler
    : AuthorizationHandler<MerchantAccountOperationRequirement, MerchantAccountResource>
{
    private readonly MerchantAuthorizationCache _cache;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public MerchantAccountAuthHandler(
        MerchantAuthorizationCache cache,
        IHttpContextAccessor httpContextAccessor)
    {
        _cache = cache;
        _httpContextAccessor = httpContextAccessor;
    }

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        MerchantAccountOperationRequirement requirement,
        MerchantAccountResource resource)
    {
        if (context.User.Identity?.IsAuthenticated != true ||
            context.User.IsInRole(nameof(AppRole.PlatformAdmin)))
        {
            return;
        }

        if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) ||
            userId == Guid.Empty)
        {
            return;
        }

        var ct = _httpContextAccessor.HttpContext?.RequestAborted ?? CancellationToken.None;
        var access = await _cache.GetAccountAccessAsync(
            userId,
            resource.MerchantAccountId,
            ct);

        if (access.AccountStatus != MerchantAccountStatus.Active)
        {
            return;
        }

        if (access.MembershipStatus != MembershipStatus.Active || !access.Role.HasValue)
        {
            return;
        }

        if (requirement.RequireFoundingOwner)
        {
            if (access.IsFoundingOwner)
            {
                context.Succeed(requirement);
            }

            return;
        }

        // Smaller numeric value = higher privilege (Owner=1 < Admin=2 < Member=3).
        if (access.Role.Value <= requirement.MinimumRole)
        {
            context.Succeed(requirement);
        }
    }
}

/// <summary>
/// Resolves PendingApproval/Active/Suspended/Rejected stores for Merchant management routes.
/// Public storefront routes continue to use StoreResolutionEndpointFilter (Active only).
/// </summary>
public sealed class ManageableStoreResolutionEndpointFilter(
    IStoreDirectoryResolver storeDirectoryResolver,
    IStoreRequestContextAccessor storeRequestContextAccessor) : IEndpointFilter
{
    public const string HttpContextItemKey = "RetailFlow.ManageableStoreContext";

    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        if (context.HttpContext.Items.TryGetValue(HttpContextItemKey, out var existing) &&
            existing is ManageableStoreContext existingCtx)
        {
            if (storeRequestContextAccessor.Current is null)
            {
                storeRequestContextAccessor.SetCurrent(existingCtx.Store);
            }

            return await next(context);
        }

        var slug = context.HttpContext.GetRouteValue("slug") as string;
        if (string.IsNullOrWhiteSpace(slug))
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Store not found",
                detail: "The requested store was not found.");
        }

        var manageable = await storeDirectoryResolver.ResolveManageableStoreAsync(
            slug,
            context.HttpContext.RequestAborted);

        if (manageable is null)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Store not found",
                detail: "The requested store was not found.");
        }

        context.HttpContext.Items[HttpContextItemKey] = manageable;
        storeRequestContextAccessor.SetCurrent(manageable.Store);
        return await next(context);
    }
}

/// <summary>
/// Layer 3 authorization filter for /api/stores/{slug}/merchant routes.
/// Replaces single-store TenantClaimMatchEndpointFilter so authorized multi-store Merchant users
/// can access any Store where they hold an active membership under an Active MerchantAccount.
/// </summary>
public sealed class MerchantStoreAccessEndpointFilter(
    IAuthorizationService authorizationService,
    IStoreRequestContextAccessor storeRequestContextAccessor) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var store = storeRequestContextAccessor.Current;
        if (store is null)
        {
            return TypedResults.Forbid();
        }

        var isReadOnly = context.HttpContext.Items.TryGetValue(
                ManageableStoreResolutionEndpointFilter.HttpContextItemKey,
                out var raw) &&
            raw is ManageableStoreContext manageable &&
            manageable.IsReadOnly;

        var isMutating = !HttpMethods.IsGet(context.HttpContext.Request.Method) &&
                         !HttpMethods.IsHead(context.HttpContext.Request.Method) &&
                         !HttpMethods.IsOptions(context.HttpContext.Request.Method);

        var resource = new StoreOperationResource(store.StoreId, store.MerchantAccountId, isReadOnly);
        var requirement = new StoreOperationRequirement(
            StoreMembershipRole.StoreStaff,
            AllowReadOnlyStore: !isMutating);

        var result = await authorizationService.AuthorizeAsync(
            context.HttpContext.User,
            resource,
            requirement);

        if (!result.Succeeded)
        {
            if (isReadOnly && isMutating)
            {
                return TypedResults.Problem(
                    statusCode: StatusCodes.Status403Forbidden,
                    title: "Store is read-only",
                    detail: "Mutating operations are not allowed while the store is suspended or rejected.",
                    extensions: new Dictionary<string, object?> { ["code"] = "store_read_only" });
            }

            return TypedResults.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Access denied",
                detail: "You do not have active membership permission for this store.",
                extensions: new Dictionary<string, object?> { ["code"] = "membership_forbidden" });
        }

        return await next(context);
    }
}

/// <summary>
/// Tightens individual sensitive Merchant endpoints (e.g. M-050 collect-payment, M-011..015 Customers,
/// M-067 export, M-078 refund-cod) to StoreManager using request-scoped memoized Layer 3 checks.
/// </summary>
public sealed class RequireStoreManagerEndpointFilter(
    IAuthorizationService authorizationService,
    IStoreRequestContextAccessor storeRequestContextAccessor) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var store = storeRequestContextAccessor.Current;
        if (store is null)
        {
            return TypedResults.Forbid();
        }

        var isReadOnly = context.HttpContext.Items.TryGetValue(
                ManageableStoreResolutionEndpointFilter.HttpContextItemKey,
                out var raw) &&
            raw is ManageableStoreContext manageable &&
            manageable.IsReadOnly;

        var result = await authorizationService.AuthorizeAsync(
            context.HttpContext.User,
            new StoreOperationResource(store.StoreId, store.MerchantAccountId, isReadOnly),
            new StoreOperationRequirement(StoreMembershipRole.StoreManager));

        if (!result.Succeeded)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "StoreManager required",
                detail: "This operation requires an active StoreManager membership.",
                extensions: new Dictionary<string, object?> { ["code"] = "store_manager_required" });
        }

        return await next(context);
    }
}

/// <summary>
/// ARCH-SEC-001 guard for read-only legacy store-scoped owner endpoints
/// (GET /api/stores/{slug}/merchant/owners and /owner-invitations): restricts visibility
/// to active account-level Owners rather than the default StoreStaff floor.
/// Mutating owner-governance routes must use <see cref="RequireFoundingOwnerEndpointFilter"/>.
/// </summary>
public sealed class RequireMerchantAccountOwnerEndpointFilter(
    IAuthorizationService authorizationService,
    IStoreRequestContextAccessor storeRequestContextAccessor) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var store = storeRequestContextAccessor.Current;
        if (store is null)
        {
            return TypedResults.Forbid();
        }

        var result = await authorizationService.AuthorizeAsync(
            context.HttpContext.User,
            new MerchantAccountResource(store.MerchantAccountId),
            new MerchantAccountOperationRequirement(MerchantAccountMembershipRole.Owner));

        if (!result.Succeeded)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Merchant Owner required",
                detail: "This operation requires an active account-level Owner membership.",
                extensions: new Dictionary<string, object?> { ["code"] = "merchant_owner_required" });
        }

        return await next(context);
    }
}

/// <summary>
/// Phase 2.3 guard for mutating merchant ownership-governance endpoints on legacy store-scoped routes.
/// Fails closed with 409 (<c>founding_owner_designation_missing</c>) when FoundingOwnerMembershipId is NULL
/// and with 403 (<c>founding_owner_required</c>) when the caller is not the designated Founding Owner.
/// </summary>
public sealed class RequireFoundingOwnerEndpointFilter(
    MerchantAuthorizationCache cache,
    IStoreRequestContextAccessor storeRequestContextAccessor) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var store = storeRequestContextAccessor.Current;
        if (store is null)
        {
            return TypedResults.Forbid();
        }

        var user = context.HttpContext.User;
        if (user.Identity?.IsAuthenticated != true ||
            user.IsInRole(nameof(AppRole.PlatformAdmin)) ||
            !Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) ||
            userId == Guid.Empty)
        {
            return TypedResults.Forbid();
        }

        var access = await cache.GetAccountAccessAsync(
            userId,
            store.MerchantAccountId,
            context.HttpContext.RequestAborted);

        if (access.AccountStatus != MerchantAccountStatus.Active ||
            access.MembershipStatus != MembershipStatus.Active)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Access denied",
                detail: "You do not have active membership authority for this merchant account.",
                extensions: new Dictionary<string, object?> { ["code"] = "membership_forbidden" });
        }

        if (!access.FoundingOwnerMembershipId.HasValue)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Founding Owner designation missing",
                detail: "A Founding Owner must be designated for this merchant account before performing this governance operation.",
                extensions: new Dictionary<string, object?> { ["code"] = MerchantGovernanceErrors.FoundingOwnerDesignationMissing });
        }

        if (!access.IsFoundingOwner)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Founding Owner required",
                detail: "Only the designated Founding Owner may perform this governance operation.",
                extensions: new Dictionary<string, object?> { ["code"] = MerchantGovernanceErrors.FoundingOwnerRequired });
        }

        return await next(context);
    }
}
