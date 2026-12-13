using Microsoft.EntityFrameworkCore;

using RetailFlow.Application.Common;
using RetailFlow.Application.Orders;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Fulfillment;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Stores;

public sealed class MerchantStoreService : IMerchantStoreService
{
    private readonly RetailFlowDbContext _dbContext;

    public MerchantStoreService(RetailFlowDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<bool> UpdateBrandingAsync(
        Guid storeId,
        UpdateStoreBrandingCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var store = await _dbContext.Stores
            .SingleOrDefaultAsync(s => s.Id == storeId, cancellationToken);

        if (store is null)
        {
            return false;
        }

        store.UpdateBranding(
            command.Name,
            command.LogoUrl,
            command.PrimaryColor,
            command.ContactEmail,
            command.ContactPhone);

        await _dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> UpdateAddressesAsync(
        Guid storeId,
        UpdateStoreAddressesCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var store = await _dbContext.Stores
            .Include(s => s.Settings)
            .SingleOrDefaultAsync(s => s.Id == storeId, cancellationToken);

        if (store?.Settings is null)
        {
            return false;
        }

        store.Settings.UpdateAddresses(
            store,
            command.PublicAddress,
            command.FulfillmentAddress);

        await _dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> UpdateFulfillmentOptionsAsync(
        Guid storeId,
        UpdateFulfillmentOptionsCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var store = await _dbContext.Stores
            .Include(s => s.Settings)
            .SingleOrDefaultAsync(s => s.Id == storeId, cancellationToken);

        if (store?.Settings is null)
        {
            return false;
        }

        store.Settings.UpdateFulfillmentOptions(store, command.DeliveryEnabled, command.PickupEnabled);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> UpdateBadgePolicyAsync(
        Guid storeId,
        UpdateStoreBadgePolicyCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var store = await _dbContext.Stores
            .Include(s => s.Settings)
            .SingleOrDefaultAsync(s => s.Id == storeId, cancellationToken);

        if (store?.Settings is null)
        {
            return false;
        }

        store.Settings.UpdateBadgePolicy(command.NewProductBadgeDays, command.MinDiscountBadgePercent);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<MerchantDeliveryZoneDto>> GetDeliveryZonesAsync(
        Guid storeId,
        CancellationToken cancellationToken)
    {
        var zones = await _dbContext.DeliveryZones
            .AsNoTracking()
            .Where(z => z.StoreId == storeId)
            .OrderBy(z => z.Name)
            .ThenBy(z => z.Id)
            .ToListAsync(cancellationToken);

        return zones.Select(Map).ToList();
    }

    public async Task<MerchantDeliveryZoneDto?> GetDeliveryZoneByIdAsync(
        Guid storeId,
        Guid zoneId,
        CancellationToken cancellationToken)
    {
        var zone = await _dbContext.DeliveryZones
            .AsNoTracking()
            .SingleOrDefaultAsync(z => z.Id == zoneId && z.StoreId == storeId, cancellationToken);

        return zone is null ? null : Map(zone);
    }

    public async Task<MerchantDeliveryZoneDto> CreateDeliveryZoneAsync(
        Guid storeId,
        CreateDeliveryZoneCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var settings = await _dbContext.StoreSettings
            .AsNoTracking()
            .Include(ss => ss.Currency)
            .SingleOrDefaultAsync(ss => ss.StoreId == storeId, cancellationToken)
            ?? throw new InvalidOperationException($"StoreSettings not found for store '{storeId}'.");

        var currency = settings.Currency
            ?? throw new InvalidOperationException($"Currency '{settings.CurrencyCode}' not found.");

        var zone = DeliveryZone.Create(
            Guid.NewGuid(),
            storeId,
            command.Name,
            command.FlatFee,
            settings,
            currency,
            DateTimeOffset.UtcNow);

        if (!command.IsEnabled)
        {
            zone.SetEnabled(false);
        }

        _dbContext.DeliveryZones.Add(zone);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Map(zone);
    }

    public async Task<MerchantDeliveryZoneDto?> UpdateDeliveryZoneAsync(
        Guid storeId,
        Guid zoneId,
        UpdateDeliveryZoneCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(ifMatch);

        var zone = await _dbContext.DeliveryZones
            .SingleOrDefaultAsync(z => z.Id == zoneId && z.StoreId == storeId, cancellationToken);

        if (zone is null)
        {
            return null;
        }

        ifMatch.EnsureMatches(zone.RowVersion, "delivery zone");

        var settings = await _dbContext.StoreSettings
            .AsNoTracking()
            .Include(ss => ss.Currency)
            .SingleOrDefaultAsync(ss => ss.StoreId == storeId, cancellationToken)
            ?? throw new InvalidOperationException($"StoreSettings not found for store '{storeId}'.");

        var currency = settings.Currency
            ?? throw new InvalidOperationException($"Currency '{settings.CurrencyCode}' not found.");

        if (command.Name is not null)
        {
            zone.Rename(command.Name);
        }

        zone.UpdateFee(command.FlatFee, settings, currency);
        zone.SetEnabled(command.IsEnabled);

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new OrderPreconditionException(
                "The delivery zone was modified concurrently. Refresh and retry.",
                isMissingPrecondition: false,
                ex);
        }

        return Map(zone);
    }

    public async Task<int> GetRegisteredCustomerCountAsync(
        Guid storeId,
        CancellationToken cancellationToken)
    {
        return await _dbContext.Users
            .AsNoTracking()
            .Where(u => u.StoreId == storeId)
            .Join(
                _dbContext.UserRoles.Where(ur => ur.RoleId == RetailFlowIdentityRole.CustomerRoleId),
                u => u.Id,
                ur => ur.UserId,
                (u, ur) => u.Id)
            .CountAsync(cancellationToken);
    }

    private static string EncodeRowVersion(byte[] rowVersion) =>
        rowVersion.Length == 0 ? string.Empty : Convert.ToBase64String(rowVersion);

    private static MerchantDeliveryZoneDto Map(DeliveryZone zone) =>
        new(
            zone.Id,
            zone.StoreId,
            zone.Name,
            zone.FlatFee,
            zone.IsEnabled,
            zone.CreatedAtUtc,
            EncodeRowVersion(zone.RowVersion));
}
