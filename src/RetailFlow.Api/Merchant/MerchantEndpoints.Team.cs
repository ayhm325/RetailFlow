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
                          && u.EmailConfirmed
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

        var invitationsGroup = rootGroup.MapGroup("/team/invitations")
            .AddEndpointFilter<RequireStoreManagerEndpointFilter>();

        invitationsGroup.MapGet("", async Task<IResult> (
            IStoreRequestContextAccessor accessor,
            RetailFlowDbContext db,
            CancellationToken ct) =>
        {
            var store = accessor.Current;
            if (store is null)
            {
                return TypedResults.Forbid();
            }

            var items = await db.MerchantInvitations
                .AsNoTracking()
                .Where(i =>
                    i.StoreId == store.StoreId &&
                    i.TargetMerchantAccountId == store.MerchantAccountId &&
                    i.InvitationScope == MerchantInvitationScope.Store &&
                    i.StoreMembershipRole == StoreMembershipRole.StoreStaff)
                .OrderByDescending(i => i.CreatedAtUtc)
                .Select(i => new
                {
                    i.Id,
                    i.IntendedEmail,
                    Status = i.Status.ToString(),
                    i.CreatedAtUtc,
                    i.ExpiresAtUtc,
                    i.AcceptedAtUtc,
                    i.RevokedAtUtc
                })
                .ToListAsync(ct);

            return TypedResults.Ok(items);
        });

        invitationsGroup.MapPost("", async Task<IResult> (
            AddStoreStaffRequest request,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantAccountInvitationService invitationService,
            CancellationToken ct) =>
        {
            var store = accessor.Current;
            if (store is null || !Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId) || actorId == Guid.Empty)
            {
                return TypedResults.Forbid();
            }

            if (string.IsNullOrWhiteSpace(request.Email))
            {
                return ValidationError(httpContext, "email", "Provide a valid email address.");
            }

            var result = await invitationService.CreateAsync(
                store.MerchantAccountId,
                actorId,
                new CreateMerchantAccountInvitationRequest(
                    Email: request.Email.Trim(),
                    Scope: MerchantInvitationScope.Store,
                    MerchantAccountRole: MerchantAccountMembershipRole.Member,
                    StoreId: store.StoreId,
                    StoreMembershipRole: StoreMembershipRole.StoreStaff),
                ct);

            return result.Succeeded
                ? TypedResults.Created(
                    $"/api/stores/{store.StoreSlug}/merchant/team/invitations/{result.Value!.Invitation.Id}",
                    new
                    {
                        result.Value.Invitation.Id,
                        result.Value.Invitation.IntendedEmail,
                        Status = result.Value.Invitation.Status.ToString(),
                        result.Value.Invitation.CreatedAtUtc,
                        result.Value.Invitation.ExpiresAtUtc
                    })
                : MapTeamMembershipError(result.ErrorCode, result.ErrorMessage);
        });

        invitationsGroup.MapPost("/{invitationId:guid}/revoke", async Task<IResult> (
            Guid invitationId,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantAccountInvitationService invitationService,
            CancellationToken ct) =>
        {
            var store = accessor.Current;
            if (store is null || !Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId) || actorId == Guid.Empty)
            {
                return TypedResults.Forbid();
            }

            var result = await invitationService.RevokeStoreInvitationAsync(
                store.MerchantAccountId,
                store.StoreId,
                invitationId,
                actorId,
                ct);

            return result.Succeeded
                ? TypedResults.NoContent()
                : MapTeamMembershipError(result.ErrorCode, result.ErrorMessage);
        });

        var manageGroup = rootGroup.MapGroup("/team/staff")
            .AddEndpointFilter<RequireStoreManagerEndpointFilter>();

        // ADR-024 (2026-12-30/31 Owner Decision): Direct StoreStaff add is retired in favor of StoreManager invitations.
        manageGroup.MapPost("", (HttpContext httpContext) =>
        {
            httpContext.Response.Headers.CacheControl = "no-store";
            return TypedResults.Problem(
                statusCode: StatusCodes.Status410Gone,
                title: "Direct StoreStaff addition disabled",
                detail: "Direct StoreStaff addition is retired. Use POST /api/stores/{slug}/merchant/team/invitations instead.",
                extensions: new Dictionary<string, object?>
                {
                    ["code"] = "DIRECT_STORE_STAFF_ADD_DISABLED"
                });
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
