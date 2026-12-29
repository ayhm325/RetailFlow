using Microsoft.EntityFrameworkCore;

using RetailFlow.Domain.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// Provisions idempotent Stage 2 Owner/StoreManager membership rows for test fixtures
/// that assign the legacy <c>MerchantOwner</c> Identity role directly instead of calling
/// <c>IAuthService.CreateMerchantOwnerAsync</c>.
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

        var nowUtc = DateTimeOffset.UtcNow;
        var accountMembership = await db.MerchantAccountMemberships
            .FirstOrDefaultAsync(
                m => m.MerchantAccountId == merchantAccountId && m.UserId == userId,
                cancellationToken);
        var added = false;

        if (accountMembership is null)
        {
            accountMembership = MerchantAccountMembership.Create(
                Guid.NewGuid(),
                merchantAccountId,
                userId,
                MerchantAccountMembershipRole.Owner,
                nowUtc);
            db.MerchantAccountMemberships.Add(accountMembership);
            added = true;
        }

        var storeMembership = await db.StoreMemberships
            .FirstOrDefaultAsync(
                m => m.StoreId == storeId && m.MerchantAccountMembershipId == accountMembership.Id,
                cancellationToken);
        if (storeMembership is null)
        {
            storeMembership = StoreMembership.Create(
                Guid.NewGuid(),
                merchantAccountId,
                storeId,
                accountMembership.Id,
                StoreMembershipRole.StoreManager,
                nowUtc);
            db.StoreMemberships.Add(storeMembership);
            added = true;
        }

        if (added)
        {
            db.MembershipAuditLogs.Add(MembershipAuditLog.Create(
                Guid.NewGuid(),
                merchantAccountId,
                storeId,
                accountMembership.Id,
                storeMembership.Id,
                userId,
                "TestOwnerMembershipProvisioned",
                previousRole: null,
                newRole: (short)MerchantAccountMembershipRole.Owner,
                previousStatus: null,
                newStatus: MembershipStatus.Active,
                reason: null,
                nowUtc));
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
