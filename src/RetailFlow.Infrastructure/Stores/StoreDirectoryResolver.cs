using Microsoft.EntityFrameworkCore;

using RetailFlow.Application.Stores;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Stores;

public sealed class StoreDirectoryResolver : IStoreDirectoryResolver
{
    private readonly RetailFlowDbContext _dbContext;

    public StoreDirectoryResolver(RetailFlowDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<StoreRequestContext?> ResolveActiveStoreAsync(
        string slug,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(slug))
        {
            return null;
        }

        var normalizedSlug = slug.Trim().ToLowerInvariant();

        return await _dbContext.Stores
            .AsNoTracking()
            .Where(s =>
                s.Slug == normalizedSlug &&
                s.Status == StoreStatus.Active &&
                s.Settings != null &&
                s.Settings.Currency != null &&
                s.MerchantAccount != null)
            .Select(s => new StoreRequestContext(
                s.Id,
                s.Name,
                s.Slug,
                s.StoreType,
                s.Settings!.CurrencyCode,
                s.MerchantAccountId,
                s.MerchantAccount!.Status))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<ManageableStoreContext?> ResolveManageableStoreAsync(
        string slug,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(slug))
        {
            return null;
        }

        var normalizedSlug = slug.Trim().ToLowerInvariant();

        return await _dbContext.Stores
            .AsNoTracking()
            .Where(s =>
                s.Slug == normalizedSlug &&
                (s.Status == StoreStatus.PendingApproval ||
                 s.Status == StoreStatus.Active ||
                 s.Status == StoreStatus.Suspended ||
                 s.Status == StoreStatus.Rejected) &&
                s.Settings != null &&
                s.Settings.Currency != null &&
                s.MerchantAccount != null)
            .Select(s => new ManageableStoreContext(
                new StoreRequestContext(
                    s.Id,
                    s.Name,
                    s.Slug,
                    s.StoreType,
                    s.Settings!.CurrencyCode,
                    s.MerchantAccountId,
                    s.MerchantAccount!.Status),
                s.Status))
            .SingleOrDefaultAsync(cancellationToken);
    }
}
