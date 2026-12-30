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

        var manageGroup = rootGroup.MapGroup("/team/staff")
            .AddEndpointFilter<RequireStoreManagerEndpointFilter>();

        manageGroup.MapPost("", async Task<IResult> (
            AddStoreStaffRequest request,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            RetailFlowDbContext db,
            IStoreMembershipService storeMembershipService,
            TimeProvider timeProvider,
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

            var reason = string.IsNullOrWhiteSpace(request.Reason)
                ? "AddedByStoreManager"
                : request.Reason.Trim();

            if (!targetMembershipId.HasValue)
            {
                var normalizedEmail = request.Email?.Trim().ToUpperInvariant();
                if (string.IsNullOrWhiteSpace(normalizedEmail))
                {
                    return ValidationError(httpContext, "email", "Provide an active account member or email address.");
                }

                // IA-11: Scope-first exact-email lookup (RequireUniqueEmail = false).
                // 1. Check target store first (immune to unrelated duplicates in other stores).
                // 2. If none in target store, check existing MerchantAccount members for this company.
                // 3. If none in either, check globally for exactly one unambiguous verified user.
                // Never select arbitrarily from multiple matching accounts.
                var storeMatches = await db.Users
                    .AsNoTracking()
                    .Where(u => u.StoreId == store.StoreId && u.NormalizedEmail == normalizedEmail && u.IsActive && u.EmailConfirmed)
                    .Select(u => new { u.Id, u.StoreId })
                    .Take(2)
                    .ToListAsync(ct);

                var candidates = storeMatches;
                if (candidates.Count == 0)
                {
                    candidates = await (
                        from mam in db.MerchantAccountMemberships.AsNoTracking()
                        join u in db.Users.AsNoTracking() on mam.UserId equals u.Id
                        where mam.MerchantAccountId == store.MerchantAccountId
                              && u.NormalizedEmail == normalizedEmail
                              && u.IsActive
                              && u.EmailConfirmed
                        select new { u.Id, u.StoreId })
                        .Take(2)
                        .ToListAsync(ct);
                }

                if (candidates.Count == 0)
                {
                    candidates = await db.Users
                        .AsNoTracking()
                        .Where(u => u.NormalizedEmail == normalizedEmail && u.IsActive && u.EmailConfirmed)
                        .Select(u => new { u.Id, u.StoreId })
                        .Take(2)
                        .ToListAsync(ct);
                }

                if (candidates.Count > 1)
                {
                    return TypedResults.Problem(
                        statusCode: StatusCodes.Status409Conflict,
                        title: "Ambiguous email address",
                        detail: "Multiple accounts match this email. Specify an existing company member instead.",
                        instance: httpContext.Request.Path,
                        extensions: new Dictionary<string, object?> { ["code"] = "email_ambiguous" });
                }

                var targetUser = candidates.Count == 1 ? candidates[0] : null;

                if (targetUser is null)
                {
                    return TypedResults.Problem(
                        statusCode: StatusCodes.Status404NotFound,
                        title: "Eligible user not found",
                        detail: "No active, email-verified user was found for this email address.",
                        instance: httpContext.Request.Path,
                        extensions: new Dictionary<string, object?> { ["code"] = "eligible_user_not_found" });
                }

                if (targetUser.Id == actorId)
                {
                    return MapTeamMembershipError("SelfGrantForbidden", "Self-modification of store membership is not permitted.");
                }

                var actorStoreMembershipId = await (
                    from sm in db.StoreMemberships.AsNoTracking()
                    join mam in db.MerchantAccountMemberships.AsNoTracking() on sm.MerchantAccountMembershipId equals mam.Id
                    where sm.StoreId == store.StoreId
                          && sm.MerchantAccountId == store.MerchantAccountId
                          && mam.UserId == actorId
                          && sm.Role == StoreMembershipRole.StoreManager
                          && sm.Status == MembershipStatus.Active
                          && mam.Status == MembershipStatus.Active
                    select (Guid?)sm.Id)
                    .SingleOrDefaultAsync(ct);

                if (!actorStoreMembershipId.HasValue)
                {
                    return TypedResults.Forbid();
                }

                // Single transaction: canonical locks L2b Excl -> L4 Excl -> L5 Shared (acting StoreManager).
                await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct);
                await RetailFlow.Infrastructure.Identity.AppLockResourceFactory.AcquireAsync(
                    db,
                    tx,
                    RetailFlow.Infrastructure.Identity.AppLockResourceFactory.MerchantAccountUser(store.MerchantAccountId, targetUser.Id),
                    RetailFlow.Infrastructure.Identity.AppLockMode.Exclusive,
                    ct);
                await RetailFlow.Infrastructure.Identity.AppLockResourceFactory.AcquireAsync(
                    db,
                    tx,
                    RetailFlow.Infrastructure.Identity.AppLockResourceFactory.StoreLifecycle(store.StoreId),
                    RetailFlow.Infrastructure.Identity.AppLockMode.Exclusive,
                    ct);
                await RetailFlow.Infrastructure.Identity.AppLockResourceFactory.AcquireAsync(
                    db,
                    tx,
                    RetailFlow.Infrastructure.Identity.AppLockResourceFactory.StoreMembership(actorStoreMembershipId.Value),
                    RetailFlow.Infrastructure.Identity.AppLockMode.Shared,
                    ct);

                // IA-10: Re-read and revalidate Store belongs to MerchantAccount and is Active under L4 lock.
                var lockedStoreStatus = await db.Stores
                    .AsNoTracking()
                    .Where(s => s.Id == store.StoreId && s.MerchantAccountId == store.MerchantAccountId)
                    .Select(s => (Domain.Stores.StoreStatus?)s.Status)
                    .SingleOrDefaultAsync(ct);
                if (lockedStoreStatus != Domain.Stores.StoreStatus.Active)
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    return TypedResults.Problem(
                        statusCode: StatusCodes.Status409Conflict,
                        title: "Store is not active",
                        detail: "Store staff cannot be added while the store is not Active.",
                        instance: httpContext.Request.Path,
                        extensions: new Dictionary<string, object?> { ["code"] = "store_not_active" });
                }

                // Re-validate acting StoreManager is still active under lock (H-03).
                var actorStillManager = await (
                    from sm in db.StoreMemberships.AsNoTracking()
                    join mam in db.MerchantAccountMemberships.AsNoTracking() on sm.MerchantAccountMembershipId equals mam.Id
                    where sm.Id == actorStoreMembershipId.Value
                          && sm.StoreId == store.StoreId
                          && sm.Status == MembershipStatus.Active
                          && sm.Role == StoreMembershipRole.StoreManager
                          && mam.Status == MembershipStatus.Active
                    select sm.Id)
                    .AnyAsync(ct);
                if (!actorStillManager)
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    return TypedResults.Forbid();
                }

                // Re-validate target user is still active and email-confirmed under lock (prevent race).
                var lockedTargetUser = await db.Users
                    .AsNoTracking()
                    .Where(u => u.Id == targetUser.Id)
                    .Select(u => new { u.IsActive, u.EmailConfirmed })
                    .SingleOrDefaultAsync(ct);
                if (lockedTargetUser is null || !lockedTargetUser.IsActive || !lockedTargetUser.EmailConfirmed)
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    return TypedResults.Problem(
                        statusCode: StatusCodes.Status404NotFound,
                        title: "Eligible user not found",
                        detail: "No active, email-verified user was found for this email address.",
                        instance: httpContext.Request.Path,
                        extensions: new Dictionary<string, object?> { ["code"] = "eligible_user_not_found" });
                }

                var nowUtc = timeProvider.GetUtcNow();
                var existingMam = await db.MerchantAccountMemberships
                    .SingleOrDefaultAsync(
                        m => m.MerchantAccountId == store.MerchantAccountId && m.UserId == targetUser.Id,
                        ct);

                if (existingMam is null)
                {
                    existingMam = MerchantAccountMembership.Create(
                        Guid.NewGuid(),
                        store.MerchantAccountId,
                        targetUser.Id,
                        MerchantAccountMembershipRole.Member,
                        nowUtc);
                    db.MerchantAccountMemberships.Add(existingMam);
                    db.MembershipAuditLogs.Add(MembershipAuditLog.Create(
                        id: Guid.NewGuid(),
                        merchantAccountId: store.MerchantAccountId,
                        storeId: store.StoreId,
                        merchantAccountMembershipId: existingMam.Id,
                        storeMembershipId: null,
                        actorUserId: actorId,
                        action: "MerchantAccountMembershipAutoCreatedForStaff",
                        previousRole: null,
                        newRole: (short)MerchantAccountMembershipRole.Member,
                        previousStatus: null,
                        newStatus: MembershipStatus.Active,
                        reason: reason,
                        createdAtUtc: nowUtc));
                    await db.SaveChangesAsync(ct);
                }
                else if (existingMam.Status != MembershipStatus.Active)
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    return TypedResults.Problem(
                        statusCode: StatusCodes.Status409Conflict,
                        title: "Account membership inactive",
                        detail: "The user's company membership is not active.",
                        instance: httpContext.Request.Path,
                        extensions: new Dictionary<string, object?> { ["code"] = "account_membership_inactive" });
                }

                var alreadyInStore = await db.StoreMemberships
                    .AsNoTracking()
                    .AnyAsync(
                        sm => sm.StoreId == store.StoreId &&
                              sm.MerchantAccountMembershipId == existingMam.Id &&
                              sm.Status == MembershipStatus.Active,
                        ct);
                if (alreadyInStore)
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    return TypedResults.Problem(
                        statusCode: StatusCodes.Status409Conflict,
                        title: "Already a store member",
                        detail: "This user already holds an active membership in this store.",
                        instance: httpContext.Request.Path,
                        extensions: new Dictionary<string, object?> { ["code"] = "store_membership_exists" });
                }

                var staffMembership = StoreMembership.Create(
                    Guid.NewGuid(),
                    store.MerchantAccountId,
                    store.StoreId,
                    existingMam.Id,
                    StoreMembershipRole.StoreStaff,
                    nowUtc);
                db.StoreMemberships.Add(staffMembership);
                db.MembershipAuditLogs.Add(MembershipAuditLog.Create(
                    id: Guid.NewGuid(),
                    merchantAccountId: store.MerchantAccountId,
                    storeId: store.StoreId,
                    merchantAccountMembershipId: existingMam.Id,
                    storeMembershipId: staffMembership.Id,
                    actorUserId: actorId,
                    action: "StoreStaffAddedDirectly",
                    previousRole: null,
                    newRole: (short)StoreMembershipRole.StoreStaff,
                    previousStatus: null,
                    newStatus: MembershipStatus.Active,
                    reason: reason,
                    createdAtUtc: nowUtc));
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);

                return TypedResults.Ok(new
                {
                    staffMembership.Id,
                    staffMembership.MerchantAccountId,
                    staffMembership.StoreId,
                    staffMembership.MerchantAccountMembershipId,
                    Role = staffMembership.Role.ToString(),
                    Status = staffMembership.Status.ToString(),
                    staffMembership.CreatedAtUtc
                });
            }
            else
            {
                var targetVerified = await (
                    from mam in db.MerchantAccountMemberships.AsNoTracking()
                    join u in db.Users.AsNoTracking() on mam.UserId equals u.Id
                    where mam.Id == targetMembershipId.Value
                          && mam.MerchantAccountId == store.MerchantAccountId
                          && mam.Status == MembershipStatus.Active
                          && u.IsActive
                          && u.EmailConfirmed
                    select mam.Id)
                    .AnyAsync(ct);

                if (!targetVerified)
                {
                    return TypedResults.Problem(
                        statusCode: StatusCodes.Status404NotFound,
                        title: "Eligible account member not found",
                        detail: "The specified member must be active and email-verified in this company.",
                        instance: httpContext.Request.Path,
                        extensions: new Dictionary<string, object?> { ["code"] = "eligible_user_not_found" });
                }
            }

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
