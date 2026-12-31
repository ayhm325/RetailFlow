using Microsoft.EntityFrameworkCore;

using RetailFlow.Domain.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Identity;

/// <summary>
/// Centralized ADR-024 exclusivity and identity-category guard.
/// MUST be invoked strictly INSIDE an active database transaction AFTER acquiring
/// the L0 <see cref="AppLockResourceFactory.IdentityEmail"/> Exclusive lock(s)
/// for all affected normalized email(s).
/// </summary>
internal static class IdentityExclusivityGuard
{
    internal readonly record struct GuardResult(bool Succeeded, string? ErrorCode, string? ErrorMessage)
    {
        public static GuardResult Ok() => new(true, null, null);
        public static GuardResult Fail(string code, string message) => new(false, code, message);
    }

    /// <summary>
    /// Two-way PlatformAdmin exclusivity (Direction 2: existing non-PlatformAdmin -> creating PlatformAdmin).
    /// Blocks PlatformAdmin creation if ANY user already uses this normalized email.
    /// </summary>
    public static async Task<GuardResult> EnsureEmailAvailableForPlatformAdminAsync(
        RetailFlowDbContext dbContext,
        string normalizedEmail,
        Guid? excludingUserId,
        CancellationToken cancellationToken)
    {
        var canonical = CanonicalizeEmail(normalizedEmail);
        var hasOtherUser = await dbContext.Users
            .AsNoTracking()
            .AnyAsync(u =>
                u.NormalizedEmail == canonical &&
                (!excludingUserId.HasValue || u.Id != excludingUserId.Value),
                cancellationToken);

        return hasOtherUser
            ? GuardResult.Fail(
                "PlatformAdminEmailConflict",
                "PlatformAdmin emails are globally exclusive and cannot be shared with any existing account.")
            : GuardResult.Ok();
    }

    /// <summary>
    /// Two-way PlatformAdmin exclusivity (Direction 1: existing PlatformAdmin -> registering Customer)
    /// plus per-store Customer email uniqueness.
    /// </summary>
    public static async Task<GuardResult> EnsureEmailAvailableForCustomerAsync(
        RetailFlowDbContext dbContext,
        Guid storeId,
        string normalizedEmail,
        CancellationToken cancellationToken,
        Guid? excludingUserId = null)
    {
        var canonical = CanonicalizeEmail(normalizedEmail);
        var hasPlatformAdmin = await dbContext.Users
            .AsNoTracking()
            .AnyAsync(u =>
                u.NormalizedEmail == canonical &&
                u.IdentityCategory == IdentityCategory.PlatformAdmin &&
                (!excludingUserId.HasValue || u.Id != excludingUserId.Value),
                cancellationToken);

        if (hasPlatformAdmin)
        {
            return GuardResult.Fail(
                "PlatformAdminEmailConflict",
                "This email cannot be used for a Customer account.");
        }

        var hasCustomerInStore = await dbContext.Users
            .AsNoTracking()
            .AnyAsync(u =>
                u.StoreId == storeId &&
                u.IdentityCategory == IdentityCategory.Customer &&
                u.NormalizedEmail == canonical &&
                (!excludingUserId.HasValue || u.Id != excludingUserId.Value),
                cancellationToken);

        return hasCustomerInStore
            ? GuardResult.Fail(
                "DuplicateCustomerEmail",
                "A Customer account with this email already exists in this store.")
            : GuardResult.Ok();
    }

    /// <summary>
    /// Enforces ADR-024 Single-Company Exclusivity across ALL administrative identities
    /// (FoundingOwner, StoreManager, StoreStaff):
    /// - Strictly blocks PlatformAdmin email reuse.
    /// - Strictly blocks any non-Revoked MerchantAccountMembership belonging to another MerchantAccount.
    /// - For StoreManager / StoreStaff: strictly blocks any existing StoreManager or StoreStaff identity
    ///   with the same email in the same StoreId (ConflictingStoreIdentity).
    /// </summary>
    public static async Task<GuardResult> EnsureEmailAvailableForMerchantRoleAsync(
        RetailFlowDbContext dbContext,
        string normalizedEmail,
        Guid targetMerchantAccountId,
        Guid? targetStoreId,
        IdentityCategory targetCategory,
        Guid? excludingUserId,
        CancellationToken cancellationToken)
    {
        var canonical = CanonicalizeEmail(normalizedEmail);

        if (targetCategory is not (IdentityCategory.FoundingOwner or IdentityCategory.StoreManager or IdentityCategory.StoreStaff))
        {
            return GuardResult.Fail(
                "InvalidIdentityCategory",
                $"Identity category '{targetCategory}' is not valid for a merchant administrative role.");
        }

        var hasPlatformAdmin = await dbContext.Users
            .AsNoTracking()
            .AnyAsync(u =>
                u.NormalizedEmail == canonical &&
                u.IdentityCategory == IdentityCategory.PlatformAdmin &&
                (!excludingUserId.HasValue || u.Id != excludingUserId.Value),
                cancellationToken);

        if (hasPlatformAdmin)
        {
            return GuardResult.Fail(
                "PlatformAdminEmailConflict",
                "PlatformAdmin emails cannot be used for merchant or store administrative accounts.");
        }

        var belongsToAnotherCompany = await (
            from mam in dbContext.MerchantAccountMemberships.AsNoTracking()
            join u in dbContext.Users.AsNoTracking() on mam.UserId equals u.Id
            where u.NormalizedEmail == canonical
                  && mam.MerchantAccountId != targetMerchantAccountId
                  && mam.Status != MembershipStatus.Revoked
            select mam.Id)
            .AnyAsync(cancellationToken);

        if (belongsToAnotherCompany)
        {
            return GuardResult.Fail(
                "CrossCompanyIdentityConflict",
                "This email already belongs to another merchant company (FoundingOwner, StoreManager, or StoreStaff).");
        }

        if (targetCategory is IdentityCategory.StoreManager or IdentityCategory.StoreStaff)
        {
            if (!targetStoreId.HasValue || targetStoreId.Value == Guid.Empty)
            {
                return GuardResult.Fail(
                    "InvalidStoreId",
                    "StoreId is required for store-scoped administrative identities.");
            }

            var hasConflictingStoreIdentity = await dbContext.Users
                .AsNoTracking()
                .AnyAsync(u =>
                    u.NormalizedEmail == canonical &&
                    u.StoreId == targetStoreId.Value &&
                    (u.IdentityCategory == IdentityCategory.StoreManager ||
                     u.IdentityCategory == IdentityCategory.StoreStaff) &&
                    (!excludingUserId.HasValue || u.Id != excludingUserId.Value),
                    cancellationToken);

            if (hasConflictingStoreIdentity)
            {
                return GuardResult.Fail(
                    "ConflictingStoreIdentity",
                    "This email already has a StoreManager or StoreStaff identity in this store.");
            }
        }

        return GuardResult.Ok();
    }

    /// <summary>
    /// Validates an existing user record for attachment to a MerchantAccountMembership.
    /// Re-reads the user's current NormalizedEmail inside the locked transaction and verifies it
    /// matches the L0-locked email key (if supplied).
    /// </summary>
    public static async Task<GuardResult> EnsureExistingUserMatchesMerchantMembershipAsync(
        RetailFlowDbContext dbContext,
        Guid userId,
        Guid targetMerchantAccountId,
        string? lockedNormalizedEmail,
        IdentityCategory? expectedCategory,
        bool requireNullStoreId,
        bool requireEmailConfirmed,
        CancellationToken cancellationToken)
    {
        var user = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new
            {
                u.Id,
                u.IsActive,
                u.EmailConfirmed,
                u.NormalizedEmail,
                u.StoreId,
                u.IdentityCategory
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (user is null || !user.IsActive)
        {
            return GuardResult.Fail(
                "UserNotFoundOrInactive",
                "The target user was not found or is inactive.");
        }

        if (string.IsNullOrWhiteSpace(user.NormalizedEmail))
        {
            return GuardResult.Fail(
                "InvalidEmail",
                "The target user does not have a valid normalized email.");
        }

        if (!string.IsNullOrWhiteSpace(lockedNormalizedEmail) &&
            !string.Equals(user.NormalizedEmail, CanonicalizeEmail(lockedNormalizedEmail), StringComparison.Ordinal))
        {
            return GuardResult.Fail(
                "ConcurrencyConflict",
                "The user's email changed concurrently; please retry the operation.");
        }

        if (requireEmailConfirmed && !user.EmailConfirmed)
        {
            return GuardResult.Fail(
                "EmailNotVerified",
                "The target user's email address must be confirmed before assigning this membership.");
        }

        if (requireNullStoreId && user.StoreId.HasValue)
        {
            return GuardResult.Fail(
                "InvalidIdentityScope",
                "Company-level identities must not be bound to a specific StoreId.");
        }

        if (expectedCategory.HasValue && user.IdentityCategory != expectedCategory.Value)
        {
            return GuardResult.Fail(
                "IdentityCategoryMismatch",
                $"Expected identity category '{expectedCategory.Value}' but found '{user.IdentityCategory}'.");
        }

        if (user.IdentityCategory is not (IdentityCategory.FoundingOwner or IdentityCategory.StoreManager or IdentityCategory.StoreStaff))
        {
            return GuardResult.Fail(
                "IdentityCategoryMismatch",
                $"Identity category '{user.IdentityCategory}' cannot hold a merchant account membership.");
        }

        return await EnsureEmailAvailableForMerchantRoleAsync(
            dbContext,
            user.NormalizedEmail,
            targetMerchantAccountId,
            user.StoreId,
            user.IdentityCategory,
            excludingUserId: user.Id,
            cancellationToken);
    }

    /// <summary>
    /// Validates that a user can hold the specified StoreMembershipRole in the specified store and merchant account.
    /// Enforces: user active, store belongs to merchant account, parent account membership Active,
    /// IdentityCategory &amp; StoreId exact match for StoreManager / StoreStaff.
    /// </summary>
    public static async Task<GuardResult> EnsureUserMatchesStoreMembershipRoleAsync(
        RetailFlowDbContext dbContext,
        Guid userId,
        Guid merchantAccountId,
        Guid storeId,
        StoreMembershipRole storeRole,
        CancellationToken cancellationToken)
    {
        var expectedCategory = storeRole switch
        {
            StoreMembershipRole.StoreManager => IdentityCategory.StoreManager,
            StoreMembershipRole.StoreStaff => IdentityCategory.StoreStaff,
            _ => (IdentityCategory?)null
        };

        if (!expectedCategory.HasValue)
        {
            return GuardResult.Fail(
                "InvalidStoreRole",
                $"Unsupported store membership role '{storeRole}'.");
        }

        var user = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new
            {
                u.IsActive,
                u.StoreId,
                u.IdentityCategory
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (user is null || !user.IsActive)
        {
            return GuardResult.Fail(
                "UserNotFoundOrInactive",
                "Target user was not found or is inactive.");
        }

        if (user.IdentityCategory != expectedCategory.Value)
        {
            return GuardResult.Fail(
                "IdentityCategoryMismatch",
                $"Store role '{storeRole}' requires identity category '{expectedCategory.Value}', but user is '{user.IdentityCategory}'.");
        }

        if (user.StoreId != storeId)
        {
            return GuardResult.Fail(
                "CrossStoreIdentityConflict",
                "Target user does not belong to the specified store scope.");
        }

        var storeBelongs = await dbContext.Stores
            .AsNoTracking()
            .AnyAsync(s => s.Id == storeId && s.MerchantAccountId == merchantAccountId, cancellationToken);

        if (!storeBelongs)
        {
            return GuardResult.Fail(
                "StoreNotFound",
                "Target store does not belong to this merchant account.");
        }

        var hasActiveAccountMembership = await dbContext.MerchantAccountMemberships
            .AsNoTracking()
            .AnyAsync(m =>
                m.MerchantAccountId == merchantAccountId &&
                m.UserId == userId &&
                m.Status == MembershipStatus.Active,
                cancellationToken);

        if (!hasActiveAccountMembership)
        {
            return GuardResult.Fail(
                "ParentMembershipNotActive",
                "User must hold an active merchant account membership in this company.");
        }

        return GuardResult.Ok();
    }

    public static string CanonicalizeEmail(string normalizedEmail)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedEmail);
        return normalizedEmail.Trim().ToUpperInvariant();
    }
}
