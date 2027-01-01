using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

using RetailFlow.Domain.Identity;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// Provisions idempotent Stage 2 Owner/StoreManager membership rows via the canonical
/// <see cref="MerchantMembershipService"/> and <see cref="StoreMembershipService"/> (preserving
/// AppLock order L2 -> L2b -> L3 -> L4 and explicit <see cref="SystemProvisioningActor"/> attribution).
/// Fails fast on revoked, suspended, or role-inconsistent existing memberships.
/// </summary>
internal static class TestMembershipSeedHelper
{
    /// <summary>
    /// Creates an undesignated suspended Owner membership strictly for negative tests
    /// (e.g., verifying Company Login rejects a suspended, non-designated legacy Owner).
    /// Do NOT use this helper for normal FoundingOwner fixtures.
    /// </summary>
    public static async Task<MerchantAccountMembership> SeedLegacySuspendedOwnerAsync(
        RetailFlowDbContext db,
        Guid merchantAccountId,
        Guid userId,
        string reason = "Suspended for negative test",
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var membership = MerchantAccountMembership.CreateInitialFoundingOwner(
            Guid.NewGuid(),
            merchantAccountId,
            userId,
            now);
        membership.Suspend(reason, now);
        db.MerchantAccountMemberships.Add(membership);
        await db.SaveChangesAsync(cancellationToken);
        return membership;
    }

    public static async Task<MerchantAccountMembership> SeedFoundingOwnerMembershipOnlyAsync(
        RetailFlowDbContext db,
        Guid merchantAccountId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var existing = await db.MerchantAccountMemberships
            .SingleOrDefaultAsync(
                m => m.MerchantAccountId == merchantAccountId && m.UserId == userId,
                cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var membership = MerchantAccountMembership.CreateInitialFoundingOwner(
            Guid.NewGuid(),
            merchantAccountId,
            userId,
            DateTimeOffset.UtcNow);
        db.MerchantAccountMemberships.Add(membership);
        await db.SaveChangesAsync(cancellationToken);
        return membership;
    }

    public static async Task EnsureOwnerMembershipAsync(
        RetailFlowDbContext db,
        Guid storeId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var merchantAccountId = await db.Stores
            .AsNoTracking()
            .Where(s => s.Id == storeId)
            .Select(s => s.MerchantAccountId)
            .SingleAsync(cancellationToken);

        var accountMembership = await db.MerchantAccountMemberships
            .AsNoTracking()
            .FirstOrDefaultAsync(
                m => m.MerchantAccountId == merchantAccountId && m.UserId == userId,
                cancellationToken);

        if (accountMembership is not null)
        {
            if (accountMembership.Status != MembershipStatus.Active)
            {
                throw new InvalidOperationException(
                    $"Test seeder refused to use non-active MerchantAccountMembership '{accountMembership.Id}' (Status={accountMembership.Status}) for user '{userId}'.");
            }

            if (accountMembership.Role != MerchantAccountMembershipRole.Member)
            {
                throw new InvalidOperationException(
                    $"Test seeder refused to reuse MerchantAccountMembership '{accountMembership.Id}' with role '{accountMembership.Role}' as a StoreManager parent (expected Member; never reuse Owner).");
            }
        }

        var storeMembership = accountMembership is null
            ? null
            : await db.StoreMemberships
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    m => m.StoreId == storeId && m.MerchantAccountMembershipId == accountMembership.Id,
                    cancellationToken);

        if (storeMembership is not null)
        {
            if (storeMembership.MerchantAccountId != merchantAccountId)
            {
                throw new InvalidOperationException(
                    $"Test seeder detected inconsistent StoreMembership '{storeMembership.Id}' MerchantAccountId.");
            }

            if (storeMembership.Status != MembershipStatus.Active)
            {
                throw new InvalidOperationException(
                    $"Test seeder refused to use non-active StoreMembership '{storeMembership.Id}' (Status={storeMembership.Status}) for user '{userId}'.");
            }

            if (storeMembership.Role != StoreMembershipRole.StoreManager)
            {
                throw new InvalidOperationException(
                    $"Test seeder refused to use StoreMembership '{storeMembership.Id}' with unexpected role '{storeMembership.Role}' (expected StoreManager).");
            }
        }

        if (accountMembership is not null && storeMembership is not null)
        {
            return;
        }

        IMerchantMembershipSystemProvisioning accountService = new MerchantMembershipService(db, TimeProvider.System);
        IStoreMembershipSystemProvisioning storeService = new StoreMembershipService(db, TimeProvider.System);

        var ownsTx = db.Database.CurrentTransaction is null;
        string? targetNormalizedEmail = null;
        if (ownsTx)
        {
            targetNormalizedEmail = await db.Users
                .AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => u.NormalizedEmail)
                .SingleOrDefaultAsync(cancellationToken);
        }

        await using var tx = ownsTx ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
        var activeTx = tx ?? db.Database.CurrentTransaction!;

        if (ownsTx && !string.IsNullOrWhiteSpace(targetNormalizedEmail))
        {
            // Canonical lock order: L0 IdentityEmail (Exclusive) strictly before L2 -> L2b -> L3 -> L4.
            await AppLockResourceFactory.AcquireAsync(
                db,
                activeTx,
                AppLockResourceFactory.IdentityEmail(targetNormalizedEmail),
                AppLockMode.Exclusive,
                cancellationToken);

            var currentNormalizedEmail = await db.Users
                .AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => u.NormalizedEmail)
                .SingleOrDefaultAsync(cancellationToken);

            if (!string.Equals(currentNormalizedEmail, targetNormalizedEmail, StringComparison.Ordinal))
            {
                await activeTx.RollbackAsync(CancellationToken.None);
                throw new InvalidOperationException(
                    $"Test seeder detected concurrent email change for user '{userId}' while acquiring L0 IdentityEmail lock.");
            }
        }
        else if (!ownsTx && db.Database.IsSqlServer())
        {
            var currentEmail = await db.Users
                .AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => u.NormalizedEmail)
                .SingleOrDefaultAsync(cancellationToken);
            if (!string.IsNullOrWhiteSpace(currentEmail))
            {
                // Caller owns the transaction: never acquire L0 here (would violate hierarchy if caller took L1+).
                TransactionLockCoordinator.EnsureIdentityEmailLocked(activeTx.GetDbTransaction(), currentEmail);
            }
        }

        if (accountMembership is null)
        {
            // StoreManager parent membership MUST be Member (never Owner) and provisioned via
            // CreateForSystemProvisioningAsync so MembershipAuditLog attribution is preserved.
            var acctResult = await accountService.CreateForSystemProvisioningAsync(
                merchantAccountId,
                userId,
                MerchantAccountMembershipRole.Member,
                candidateHumanActorUserId: null,
                reason: null,
                cancellationToken);
            if (!acctResult.Succeeded)
            {
                if (ownsTx)
                {
                    await tx!.RollbackAsync(cancellationToken);
                }

                throw new InvalidOperationException(
                    $"Test seeder failed to create Member MerchantAccountMembership ({acctResult.ErrorCode}): {acctResult.ErrorMessage}");
            }

            accountMembership = acctResult.Value!;
        }

        if (storeMembership is null)
        {
            var storeResult = await storeService.AssignForSystemProvisioningAsync(
                merchantAccountId,
                storeId,
                accountMembership.Id,
                StoreMembershipRole.StoreManager,
                candidateHumanActorUserId: null,
                reason: null,
                cancellationToken);
            if (!storeResult.Succeeded)
            {
                if (ownsTx)
                {
                    await tx!.RollbackAsync(cancellationToken);
                }

                throw new InvalidOperationException(
                    $"Test seeder failed to assign StoreMembership ({storeResult.ErrorCode}): {storeResult.ErrorMessage}");
            }
        }

        if (ownsTx)
        {
            await tx!.CommitAsync(cancellationToken);
        }
    }
}
