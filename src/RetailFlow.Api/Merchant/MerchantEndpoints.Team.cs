using System.Security.Claims;

using Microsoft.EntityFrameworkCore;

using RetailFlow.Api.Hosting;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.Merchant;

public static partial class MerchantEndpoints
{
    public sealed record AddStoreStaffRequest(
        Guid? MerchantAccountMembershipId = null,
        string? Email = null,
        string? Reason = null);

    public sealed record RemoveStoreStaffRequest(string? Reason = null);

    public sealed record StoreTeamMemberDto(
        Guid StoreMembershipId,
        Guid MerchantAccountMembershipId,
        Guid UserId,
        string DisplayName,
        string Email,
        string Role,
        string Status,
        DateTimeOffset CreatedAtUtc);

    public sealed record AvailableAccountMemberDto(
        Guid MerchantAccountMembershipId,
        Guid UserId,
        string DisplayName,
        string Email,
        string AccountRole);

    public sealed record StoreTeamDto(
        StoreTeamMemberDto? Manager,
        IReadOnlyList<StoreTeamMemberDto> Staff,
        bool CanManageStaff,
        IReadOnlyList<AvailableAccountMemberDto> AvailableAccountMembers);

    private static void MapTeamEndpoints(RouteGroupBuilder rootGroup)
    {
        // Readable by any active store member (StoreManager or StoreStaff).
        rootGroup.MapGet("/team", async Task<IResult> (
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            RetailFlowDbContext db,
            CancellationToken ct) =>
        {
            var store = accessor.Current;
            if (store is null || !Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId) || actorId == Guid.Empty)
            {
                return TypedResults.Forbid();
            }

            var rawMembers = await (
                from sm in db.StoreMemberships.AsNoTracking()
                join mam in db.MerchantAccountMemberships.AsNoTracking() on sm.MerchantAccountMembershipId equals mam.Id
                join u in db.Users.AsNoTracking() on mam.UserId equals u.Id
                where sm.StoreId == store.StoreId
                      && sm.MerchantAccountId == store.MerchantAccountId
                      && sm.Status != MembershipStatus.Revoked
                      && mam.Status == MembershipStatus.Active
                      && u.IsActive
                orderby sm.CreatedAtUtc, sm.Id
                select new StoreTeamMemberDto(
                    sm.Id,
                    sm.MerchantAccountMembershipId,
                    u.Id,
                    u.DisplayName,
                    u.Email ?? string.Empty,
                    sm.Role.ToString(),
                    sm.Status.ToString(),
                    sm.CreatedAtUtc))
                .ToListAsync(ct);

            var manager = rawMembers.FirstOrDefault(m =>
                m.Role == nameof(StoreMembershipRole.StoreManager) &&
                m.Status == nameof(MembershipStatus.Active));

            var staff = rawMembers
                .Where(m => m.Role == nameof(StoreMembershipRole.StoreStaff))
                .ToList();

            var canManageStaff = manager is not null && manager.UserId == actorId;

            IReadOnlyList<AvailableAccountMemberDto> availableAccountMembers = [];
            if (canManageStaff)
            {
                var assignedAccountMembershipIds = rawMembers
                    .Select(m => m.MerchantAccountMembershipId)
                    .ToHashSet();

                availableAccountMembers = await (
                    from mam in db.MerchantAccountMemberships.AsNoTracking()
                    join u in db.Users.AsNoTracking() on mam.UserId equals u.Id
                    where mam.MerchantAccountId == store.MerchantAccountId
                          && mam.Status == MembershipStatus.Active
                          && u.IsActive
                          && u.Id != actorId
                          && !assignedAccountMembershipIds.Contains(mam.Id)
                    orderby u.DisplayName, u.Email
                    select new AvailableAccountMemberDto(
                        mam.Id,
                        u.Id,
                        u.DisplayName,
                        u.Email ?? string.Empty,
                        mam.Role.ToString()))
                    .ToListAsync(ct);
            }

            return TypedResults.Ok(new StoreTeamDto(
                manager,
                staff,
                canManageStaff,
                availableAccountMembers));
        });

        var manageGroup = rootGroup.MapGroup("/team/staff")
            .AddEndpointFilter<RequireStoreManagerEndpointFilter>();

        manageGroup.MapPost("", async Task<IResult> (
            AddStoreStaffRequest request,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            RetailFlowDbContext db,
            IStoreMembershipService storeMembershipService,
            CancellationToken ct) =>
        {
            var store = accessor.Current;
            if (store is null || !Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId) || actorId == Guid.Empty)
            {
                return TypedResults.Forbid();
            }

            Guid? targetMembershipId = request.MerchantAccountMembershipId.HasValue &&
                                       request.MerchantAccountMembershipId.Value != Guid.Empty
                ? request.MerchantAccountMembershipId.Value
                : null;

            if (!targetMembershipId.HasValue)
            {
                var normalizedEmail = request.Email?.Trim().ToUpperInvariant();
                if (string.IsNullOrWhiteSpace(normalizedEmail))
                {
                    return ValidationError(httpContext, "email", "Provide an active account member or email address.");
                }

                targetMembershipId = await (
                    from mam in db.MerchantAccountMemberships.AsNoTracking()
                    join u in db.Users.AsNoTracking() on mam.UserId equals u.Id
                    where mam.MerchantAccountId == store.MerchantAccountId
                          && mam.Status == MembershipStatus.Active
                          && u.IsActive
                          && u.NormalizedEmail == normalizedEmail
                    select (Guid?)mam.Id)
                    .FirstOrDefaultAsync(ct);

                if (!targetMembershipId.HasValue)
                {
                    return TypedResults.Problem(
                        statusCode: StatusCodes.Status404NotFound,
                        title: "Account member not found",
                        detail: "No active merchant account membership was found for this email in the company.",
                        instance: httpContext.Request.Path,
                        extensions: new Dictionary<string, object?> { ["code"] = "account_member_not_found" });
                }
            }

            var reason = string.IsNullOrWhiteSpace(request.Reason)
                ? "AddedByStoreManager"
                : request.Reason.Trim();

            var result = await storeMembershipService.AssignAsync(
                store.MerchantAccountId,
                store.StoreId,
                targetMembershipId.Value,
                StoreMembershipRole.StoreStaff,
                actorId,
                reason,
                ct);

            return result.Succeeded
                ? TypedResults.Ok(new
                {
                    result.Value!.Id,
                    result.Value.MerchantAccountId,
                    result.Value.StoreId,
                    result.Value.MerchantAccountMembershipId,
                    Role = result.Value.Role.ToString(),
                    Status = result.Value.Status.ToString(),
                    result.Value.CreatedAtUtc
                })
                : MapTeamMembershipError(result.ErrorCode, result.ErrorMessage);
        });

        manageGroup.MapPost("/{storeMembershipId:guid}/remove", async Task<IResult> (
            Guid storeMembershipId,
            RemoveStoreStaffRequest? request,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            RetailFlowDbContext db,
            IStoreMembershipService storeMembershipService,
            CancellationToken ct) =>
        {
            var store = accessor.Current;
            if (store is null || !Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId) || actorId == Guid.Empty)
            {
                return TypedResults.Forbid();
            }

            var target = await db.StoreMemberships
                .AsNoTracking()
                .Where(sm => sm.Id == storeMembershipId &&
                             sm.StoreId == store.StoreId &&
                             sm.MerchantAccountId == store.MerchantAccountId)
                .Select(sm => new { sm.Id, sm.Role })
                .SingleOrDefaultAsync(ct);

            if (target is null)
            {
                return TypedResults.NotFound(new { code = "NotFound", message = "Staff membership was not found in this store." });
            }

            if (target.Role != StoreMembershipRole.StoreStaff)
            {
                return TypedResults.Problem(
                    statusCode: StatusCodes.Status403Forbidden,
                    title: "Cannot remove StoreManager",
                    detail: "Only administrative staff (StoreStaff) can be removed from this page.",
                    instance: httpContext.Request.Path,
                    extensions: new Dictionary<string, object?> { ["code"] = "cannot_remove_store_manager" });
            }

            var reason = string.IsNullOrWhiteSpace(request?.Reason)
                ? "RemovedByStoreManager"
                : request.Reason.Trim();

            var result = await storeMembershipService.RevokeAsync(
                storeMembershipId,
                actorId,
                reason,
                ct);

            return result.Succeeded
                ? TypedResults.NoContent()
                : MapTeamMembershipError(result.ErrorCode, result.ErrorMessage);
        });

        manageGroup.MapPost("/{storeMembershipId:guid}/suspend", async Task<IResult> (
            Guid storeMembershipId,
            RemoveStoreStaffRequest? request,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            RetailFlowDbContext db,
            IStoreMembershipService storeMembershipService,
            CancellationToken ct) =>
        {
            var store = accessor.Current;
            if (store is null || !Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId) || actorId == Guid.Empty)
            {
                return TypedResults.Forbid();
            }

            var target = await db.StoreMemberships
                .AsNoTracking()
                .Where(sm => sm.Id == storeMembershipId &&
                             sm.StoreId == store.StoreId &&
                             sm.MerchantAccountId == store.MerchantAccountId)
                .Select(sm => new { sm.Id, sm.Role })
                .SingleOrDefaultAsync(ct);

            if (target is null)
            {
                return TypedResults.NotFound(new { code = "NotFound", message = "Staff membership was not found in this store." });
            }

            if (target.Role != StoreMembershipRole.StoreStaff)
            {
                return TypedResults.Problem(
                    statusCode: StatusCodes.Status403Forbidden,
                    title: "Cannot suspend StoreManager",
                    detail: "Only administrative staff (StoreStaff) can be suspended from this page.",
                    instance: httpContext.Request.Path,
                    extensions: new Dictionary<string, object?> { ["code"] = "cannot_suspend_store_manager" });
            }

            var reason = string.IsNullOrWhiteSpace(request?.Reason)
                ? "SuspendedByStoreManager"
                : request.Reason.Trim();

            var result = await storeMembershipService.SuspendAsync(
                storeMembershipId,
                actorId,
                reason,
                ct);

            return result.Succeeded
                ? TypedResults.NoContent()
                : MapTeamMembershipError(result.ErrorCode, result.ErrorMessage);
        });

        manageGroup.MapPost("/{storeMembershipId:guid}/reactivate", async Task<IResult> (
            Guid storeMembershipId,
            RemoveStoreStaffRequest? request,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            RetailFlowDbContext db,
            IStoreMembershipService storeMembershipService,
            CancellationToken ct) =>
        {
            var store = accessor.Current;
            if (store is null || !Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId) || actorId == Guid.Empty)
            {
                return TypedResults.Forbid();
            }

            var target = await db.StoreMemberships
                .AsNoTracking()
                .Where(sm => sm.Id == storeMembershipId &&
                             sm.StoreId == store.StoreId &&
                             sm.MerchantAccountId == store.MerchantAccountId)
                .Select(sm => new { sm.Id, sm.Role })
                .SingleOrDefaultAsync(ct);

            if (target is null)
            {
                return TypedResults.NotFound(new { code = "NotFound", message = "Staff membership was not found in this store." });
            }

            if (target.Role != StoreMembershipRole.StoreStaff)
            {
                return TypedResults.Problem(
                    statusCode: StatusCodes.Status403Forbidden,
                    title: "Cannot reactivate StoreManager",
                    detail: "Only administrative staff (StoreStaff) can be reactivated from this page.",
                    instance: httpContext.Request.Path,
                    extensions: new Dictionary<string, object?> { ["code"] = "cannot_reactivate_store_manager" });
            }

            var reason = string.IsNullOrWhiteSpace(request?.Reason)
                ? "ReactivatedByStoreManager"
                : request.Reason.Trim();

            var result = await storeMembershipService.ReactivateAsync(
                storeMembershipId,
                actorId,
                reason,
                ct);

            return result.Succeeded
                ? TypedResults.NoContent()
                : MapTeamMembershipError(result.ErrorCode, result.ErrorMessage);
        });
    }

    private static IResult MapTeamMembershipError(string? code, string? message) => code switch
    {
        "NotFound" or "StoreNotFound" or "ParentMembershipNotFound" => TypedResults.NotFound(new { code, message }),
        "Forbidden" or
        MerchantGovernanceErrors.StoreManagerGrantForbidden or
        MerchantGovernanceErrors.SelfGrantForbidden or
        "StoreManagerGrantForbidden" or
        "SelfGrantForbidden" => TypedResults.Problem(
            statusCode: StatusCodes.Status403Forbidden,
            title: "Forbidden",
            detail: message,
            extensions: new Dictionary<string, object?> { ["code"] = code }),
        "ConcurrencyConflict" or "AlreadyExists" or
        MerchantGovernanceErrors.MembershipRevoked or
        "StoreMembershipRevoked" or
        "ParentMembershipNotActive" => TypedResults.Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: "Conflict",
            detail: message,
            extensions: new Dictionary<string, object?> { ["code"] = code }),
        _ => TypedResults.Problem(
            statusCode: StatusCodes.Status400BadRequest,
            title: "Invalid Request",
            detail: message,
            extensions: new Dictionary<string, object?> { ["code"] = code ?? "invalid_request" })
    };
}
