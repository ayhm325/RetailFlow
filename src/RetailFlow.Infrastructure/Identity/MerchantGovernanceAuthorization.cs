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
        MembershipStatus? ActorStatus)
    {
        public bool IsActiveAccount => AccountStatus == MerchantAccountStatus.Active;

        public bool HasFoundingOwnerDesignation => FoundingOwnerMembershipId.HasValue;

        public bool IsMerchantAccountOwner =>
            IsActiveAccount &&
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
                row.Membership?.Status);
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
        }

        errorCode = string.Empty;
        errorMessage = string.Empty;
        return false;
    }
}
