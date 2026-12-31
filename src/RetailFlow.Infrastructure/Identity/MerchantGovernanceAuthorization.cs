using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using RetailFlow.Application.Identity;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Identity;

/// <summary>
/// Centralized Phase 2.3 authorization and SQL governance error helper.
/// Distinguishes:
/// 1. MerchantAccount Owner membership
/// 2. Founding Owner designation (explicit MerchantAccount.FoundingOwnerMembershipId)
/// 3. Active StoreManager membership
/// 4. Active exact StoreMembership
/// Never infers Founding Owner from creation order, owner count, or legacy Identity roles.
/// </summary>
internal static class MerchantGovernanceAuthorization
{
    public const int SqlErrorInvalidFoundingOwnerDesignation = 52120;
    public const int SqlErrorFoundingOwnerProtected = 52121;

    public sealed record FoundingOwnerContext(
        MerchantAccountStatus AccountStatus,
        Guid? FoundingOwnerMembershipId,
        Guid? ActorMembershipId,
        MerchantAccountMembershipRole? ActorRole,
        MembershipStatus? ActorStatus,
        bool IsActorUserActive = true)
    {
        public bool IsActiveAccount => AccountStatus == MerchantAccountStatus.Active;

        public bool HasFoundingOwnerDesignation => FoundingOwnerMembershipId.HasValue;

        public bool IsMerchantAccountOwner =>
            IsActiveAccount &&
            IsActorUserActive &&
            ActorStatus == MembershipStatus.Active &&
            ActorRole == MerchantAccountMembershipRole.Owner;

        public bool IsFoundingOwner =>
            IsMerchantAccountOwner &&
            FoundingOwnerMembershipId.HasValue &&
            ActorMembershipId.HasValue &&
            ActorMembershipId.Value == FoundingOwnerMembershipId.Value;
    }

    public static async Task<FoundingOwnerContext?> GetContextAsync(
        RetailFlowDbContext dbContext,
        Guid merchantAccountId,
        Guid actorUserId,
        CancellationToken cancellationToken)
    {
        var isActorUserActive = await dbContext.Users
            .AsNoTracking()
            .AnyAsync(u => u.Id == actorUserId && u.IsActive, cancellationToken);

        var row = await dbContext.MerchantAccounts
            .AsNoTracking()
            .Where(ma => ma.Id == merchantAccountId)
            .Select(ma => new
            {
                ma.Status,
                ma.FoundingOwnerMembershipId,
                Membership = dbContext.MerchantAccountMemberships
                    .Where(m => m.MerchantAccountId == merchantAccountId && m.UserId == actorUserId)
                    .Select(m => new { m.Id, m.Role, m.Status })
                    .FirstOrDefault()
            })
            .SingleOrDefaultAsync(cancellationToken);

        return row is null
            ? null
            : new FoundingOwnerContext(
                row.Status,
                row.FoundingOwnerMembershipId,
                row.Membership?.Id,
                row.Membership?.Role,
                row.Membership?.Status,
                isActorUserActive);
    }

    public static Task<bool> HasActiveStoreManagerAccessAsync(
        RetailFlowDbContext dbContext,
        Guid storeId,
        Guid merchantAccountMembershipId,
        CancellationToken cancellationToken) =>
        dbContext.StoreMemberships
            .AsNoTracking()
            .AnyAsync(sm =>
                sm.StoreId == storeId &&
                sm.MerchantAccountMembershipId == merchantAccountMembershipId &&
                sm.Status == MembershipStatus.Active &&
                sm.Role == StoreMembershipRole.StoreManager,
                cancellationToken);

    public static Task<bool> HasActiveStoreMembershipAsync(
        RetailFlowDbContext dbContext,
        Guid storeId,
        Guid merchantAccountMembershipId,
        CancellationToken cancellationToken) =>
        dbContext.StoreMemberships
            .AsNoTracking()
            .AnyAsync(sm =>
                sm.StoreId == storeId &&
                sm.MerchantAccountMembershipId == merchantAccountMembershipId &&
                sm.Status == MembershipStatus.Active,
                cancellationToken);

    /// <summary>
    /// Evaluates whether the actor is permitted to execute a Founding Owner-only governance action.
    /// Returns <c>null</c> when authorized, or a stable (ErrorCode, ErrorMessage) failure tuple.
    /// </summary>
    public static (string ErrorCode, string ErrorMessage)? CheckFoundingOwnerGovernance(
        FoundingOwnerContext? context)
    {
        if (context is null || !context.IsActiveAccount || context.ActorStatus != MembershipStatus.Active)
        {
            return ("Forbidden", "Actor does not have active authority for this merchant account.");
        }

        if (!context.HasFoundingOwnerDesignation)
        {
            return (
                MerchantGovernanceErrors.FoundingOwnerDesignationMissing,
                "A Founding Owner must be designated for this merchant account before performing this governance operation.");
        }

        if (!context.IsFoundingOwner)
        {
            return (
                MerchantGovernanceErrors.FoundingOwnerRequired,
                "Only the designated Founding Owner may perform this governance operation.");
        }

        return null;
    }

    /// <summary>
    /// Validates that an interactive merchant actor is authenticated via <see cref="ICurrentActorAccessor"/>,
    /// is not a PlatformAdmin bypass, and matches any caller-supplied actor ID.
    /// </summary>
    public static (Guid? ActorUserId, (string ErrorCode, string ErrorMessage)? Error) ResolveInteractiveActor(
        ICurrentActorAccessor? actorAccessor,
        Guid claimedActorUserId)
    {
        var current = actorAccessor?.Current;
        if (current is null || current.UserId == Guid.Empty || current.Kind != ActorKind.InteractiveUser)
        {
            return (null, ("Forbidden", "An authenticated merchant actor is required for this operation."));
        }

        if (claimedActorUserId != Guid.Empty && claimedActorUserId != current.UserId)
        {
            return (null, ("Forbidden", "Caller actor identity does not match the authenticated actor."));
        }

        return (current.UserId, null);
    }

    /// <summary>
    /// Validates that a central governance actor is authenticated as PlatformAdmin via
    /// <see cref="ICurrentActorAccessor"/> and matches any caller-supplied actor ID.
    /// </summary>
    public static (Guid? ActorUserId, (string ErrorCode, string ErrorMessage)? Error) ResolvePlatformAdminActor(
        ICurrentActorAccessor? actorAccessor,
        Guid? claimedActorUserId)
    {
        var current = actorAccessor?.Current;
        if (current is null || current.UserId == Guid.Empty || current.Kind != ActorKind.PlatformAdmin)
        {
            return (null, ("Forbidden", "An authenticated PlatformAdmin actor is required for this operation."));
        }

        if (claimedActorUserId.HasValue && claimedActorUserId.Value != current.UserId)
        {
            return (null, ("Forbidden", "Caller actor identity does not match the authenticated actor."));
        }

        return (current.UserId, null);
    }

    /// <summary>
    /// Evaluates merchant-account membership mutation authority under lock.
    /// Owner-level mutations require the designated Founding Owner; non-Owner mutations require an active Owner.
    /// </summary>
    public static async Task<(string ErrorCode, string ErrorMessage)?> AuthorizeMerchantMembershipMutationAsync(
        RetailFlowDbContext dbContext,
        Guid merchantAccountId,
        Guid actorUserId,
        bool requiresFoundingOwner,
        CancellationToken cancellationToken)
    {
        if (actorUserId == Guid.Empty)
        {
            return ("Forbidden", "Actor does not have active authority for this merchant account.");
        }

        var context = await GetContextAsync(dbContext, merchantAccountId, actorUserId, cancellationToken);
        if (context is null || !context.IsMerchantAccountOwner)
        {
            return ("Forbidden", "Actor must hold an active Owner membership for this merchant account.");
        }

        return requiresFoundingOwner
            ? CheckFoundingOwnerGovernance(context)
            : null;
    }

    /// <summary>
    /// Evaluates delegated store-membership mutation authority under lock.
    /// Enforces StoreStaff-only delegation, prohibits self-targeting, restricts non-Founding-Owner
    /// actors to StoreStaff targets only, and requires either Founding Owner designation on the
    /// account or active StoreManager membership on the target store.
    /// </summary>
    public static async Task<(string ErrorCode, string ErrorMessage)?> AuthorizeStoreMembershipMutationAsync(
        RetailFlowDbContext dbContext,
        Guid merchantAccountId,
        Guid storeId,
        Guid targetUserId,
        Guid actorUserId,
        StoreMembershipRole? targetRole,
        bool forbidSelfTarget,
        CancellationToken cancellationToken,
        StoreMembershipRole? existingTargetRole = null,
        bool actorStoreManagerLockHeld = true)
    {
        if (actorUserId == Guid.Empty)
        {
            return ("Forbidden", "Actor does not have active authority for this store.");
        }

        if (targetRole.HasValue && targetRole.Value != StoreMembershipRole.StoreStaff)
        {
            return (
                MerchantGovernanceErrors.StoreManagerGrantForbidden,
                "Delegated callers cannot grant or assign StoreManager membership.");
        }

        if (forbidSelfTarget && targetUserId == actorUserId)
        {
            return (
                MerchantGovernanceErrors.SelfGrantForbidden,
                "Self-modification of store membership is not permitted.");
        }

        var context = await GetContextAsync(dbContext, merchantAccountId, actorUserId, cancellationToken);
        if (context is null ||
            !context.IsActiveAccount ||
            context.ActorStatus != MembershipStatus.Active ||
            !context.ActorMembershipId.HasValue)
        {
            return ("Forbidden", "Actor does not have active authority for this merchant account.");
        }

        if (context.IsFoundingOwner)
        {
            return null;
        }

        if (existingTargetRole.HasValue && existingTargetRole.Value != StoreMembershipRole.StoreStaff)
        {
            return ("Forbidden", "Only the Founding Owner may manage non-StoreStaff store memberships.");
        }

        if (!actorStoreManagerLockHeld)
        {
            return ("Forbidden", "Actor does not hold active StoreManager authority on the target store.");
        }

        var isStoreManager = await HasActiveStoreManagerAccessAsync(
            dbContext,
            storeId,
            context.ActorMembershipId.Value,
            cancellationToken);

        return isStoreManager
            ? null
            : ("Forbidden", "Actor must be the Founding Owner or hold active StoreManager membership on the target store.");
    }

    /// <summary>
    /// Verifies in SQL Server that <paramref name="actorUserId"/> is an active, platform-scoped
    /// (<c>StoreId == null</c>) user holding the <see cref="IdentityRoleNames.PlatformAdmin"/> role.
    /// </summary>
    public static async Task<bool> IsActivePlatformAdminAsync(
        RetailFlowDbContext dbContext,
        Guid actorUserId,
        CancellationToken cancellationToken)
    {
        if (actorUserId == Guid.Empty)
        {
            return false;
        }

        return await (
            from u in dbContext.Users.AsNoTracking()
            join ur in dbContext.UserRoles.AsNoTracking() on u.Id equals ur.UserId
            join r in dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where u.Id == actorUserId
                  && u.IsActive
                  && u.StoreId == null
                  && r.NormalizedName == IdentityRoleNames.PlatformAdmin.ToUpperInvariant()
            select u.Id)
            .AnyAsync(cancellationToken);
    }

    /// <summary>
    /// Maps defense-in-depth SQL Server trigger errors (52120 / 52121) to safe application error codes
    /// without leaking SQL exception text or trigger names.
    /// </summary>
    public static bool TryMapGovernanceSqlError(
        DbUpdateException ex,
        out string errorCode,
        out string errorMessage)
    {
        if (ex.InnerException is SqlException sqlEx)
        {
            if (sqlEx.Number == SqlErrorFoundingOwnerProtected)
            {
                errorCode = MerchantGovernanceErrors.FoundingOwnerProtected;
                errorMessage = "The designated Founding Owner membership cannot be demoted, suspended, or revoked.";
                return true;
            }

            if (sqlEx.Number == SqlErrorInvalidFoundingOwnerDesignation)
            {
                errorCode = MerchantGovernanceErrors.InvalidFoundingOwnerDesignation;
                errorMessage = "The specified membership is not eligible to be designated as Founding Owner.";
                return true;
            }

            if (sqlEx.Number is 2601 or 2627 &&
                sqlEx.Message.Contains(
                    "UX_MerchantAccountMemberships_MerchantAccountId_ActiveOwner",
                    StringComparison.OrdinalIgnoreCase))
            {
                errorCode = "AdditionalOwnerDisabled";
                errorMessage = "Only one active Founding Owner membership is permitted per merchant account.";
                return true;
            }
        }

        errorCode = string.Empty;
        errorMessage = string.Empty;
        return false;
    }
}
