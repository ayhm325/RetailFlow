using Microsoft.EntityFrameworkCore;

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

            if (accountMembership.Role != MerchantAccountMembershipRole.Owner)
            {
                throw new InvalidOperationException(
                    $"Test seeder refused to use MerchantAccountMembership '{accountMembership.Id}' with unexpected role '{accountMembership.Role}' (expected Owner).");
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

        var nowUtc = DateTimeOffset.UtcNow;
        var (auditActorId, reason) = await SystemProvisioningActor.ResolveAuditActorAsync(
            db,
            candidateActorUserId: null,
            nowUtc,
            cancellationToken);
        var accountService = new MerchantMembershipService(db, TimeProvider.System);
        var storeService = new StoreMembershipService(db, TimeProvider.System);

        var ownsTx = db.Database.CurrentTransaction is null;
        await using var tx = ownsTx ? await db.Database.BeginTransactionAsync(cancellationToken) : null;

        if (accountMembership is null)
        {
            var acctResult = await accountService.CreateAsync(
                merchantAccountId,
                userId,
                MerchantAccountMembershipRole.Owner,
                auditActorId,
                reason,
                cancellationToken);
            if (!acctResult.Succeeded)
            {
                if (ownsTx)
                {
                    await tx!.RollbackAsync(cancellationToken);
                }

                throw new InvalidOperationException(
                    $"Test seeder failed to create MerchantAccountMembership ({acctResult.ErrorCode}): {acctResult.ErrorMessage}");
            }

            accountMembership = acctResult.Value!;
        }

        if (storeMembership is null)
        {
            var storeResult = await storeService.AssignAsync(
                merchantAccountId,
                storeId,
                accountMembership.Id,
                StoreMembershipRole.StoreManager,
                auditActorId,
                reason,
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
