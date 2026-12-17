using Microsoft.EntityFrameworkCore;

using RetailFlow.Application.Common;
using RetailFlow.Application.Orders;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Fulfillment;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;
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

    public async Task<MerchantStoreSettingsDto?> GetSettingsAsync(
        Guid storeId,
        CancellationToken cancellationToken)
    {
        var store = await _dbContext.Stores
            .AsNoTracking()
            .Include(s => s.Settings)
            .SingleOrDefaultAsync(s => s.Id == storeId, cancellationToken);

        return store?.Settings is null ? null : MapSettings(store, store.Settings);
    }

    public async Task<MerchantStoreSettingsDto?> UpdateBrandingAsync(
        Guid storeId,
        UpdateStoreBrandingCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(ifMatch);

        var store = await _dbContext.Stores
            .Include(s => s.Settings)
            .SingleOrDefaultAsync(s => s.Id == storeId, cancellationToken);

        if (store?.Settings is null)
        {
            return null;
        }

        ifMatch.EnsureMatches(store.RowVersion, "store");

        store.UpdateBranding(
            command.Name,
            command.LogoUrl,
            command.PrimaryColor,
            command.ContactEmail,
            command.ContactPhone);

        await SaveSettingsChangesAsync("store", cancellationToken);
        return MapSettings(store, store.Settings);
    }

    public async Task<MerchantStoreSettingsDto?> UpdateAddressesAsync(
        Guid storeId,
        UpdateStoreAddressesCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(ifMatch);

        var store = await _dbContext.Stores
            .Include(s => s.Settings)
            .SingleOrDefaultAsync(s => s.Id == storeId, cancellationToken);

        if (store?.Settings is null)
        {
            return null;
        }

        ifMatch.EnsureMatches(store.Settings.RowVersion, "store settings");

        try
        {
            store.Settings.UpdateAddresses(
                store,
                command.PublicAddress,
                command.FulfillmentAddress);
        }
        catch (InvalidOperationException ex)
        {
            throw new StoreOperationException(ex.Message);
        }
        catch (ArgumentException ex)
        {
            throw new StoreOperationException(ex.Message);
        }

        await SaveSettingsChangesAsync("store settings", cancellationToken);
        return MapSettings(store, store.Settings);
    }

    public async Task<MerchantStoreSettingsDto?> UpdateFulfillmentOptionsAsync(
        Guid storeId,
        UpdateFulfillmentOptionsCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(ifMatch);

        var store = await _dbContext.Stores
            .Include(s => s.Settings)
            .SingleOrDefaultAsync(s => s.Id == storeId, cancellationToken);

        if (store?.Settings is null)
        {
            return null;
        }

        ifMatch.EnsureMatches(store.Settings.RowVersion, "store settings");
        try
        {
            store.Settings.UpdateFulfillmentOptions(store, command.DeliveryEnabled, command.PickupEnabled);
        }
        catch (InvalidOperationException ex)
        {
            throw new StoreOperationException(ex.Message);
        }
        await SaveSettingsChangesAsync("store settings", cancellationToken);
        return MapSettings(store, store.Settings);
    }

    public async Task<MerchantStoreSettingsDto?> UpdateBadgePolicyAsync(
        Guid storeId,
        UpdateStoreBadgePolicyCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(ifMatch);

        var store = await _dbContext.Stores
            .Include(s => s.Settings)
            .SingleOrDefaultAsync(s => s.Id == storeId, cancellationToken);

        if (store?.Settings is null)
        {
            return null;
        }

        ifMatch.EnsureMatches(store.Settings.RowVersion, "store settings");
        store.Settings.UpdateBadgePolicy(command.NewProductBadgeDays, command.MinDiscountBadgePercent);
        await SaveSettingsChangesAsync("store settings", cancellationToken);
        return MapSettings(store, store.Settings);
    }

    public async Task<MerchantInventoryPolicyDto?> GetInventoryPolicyAsync(
        Guid storeId,
        CancellationToken cancellationToken)
    {
        var threshold = await _dbContext.StoreSettings
            .AsNoTracking()
            .Where(ss => ss.StoreId == storeId)
            .Select(ss => (int?)ss.LowStockThreshold)
            .SingleOrDefaultAsync(cancellationToken);

        return threshold.HasValue ? new MerchantInventoryPolicyDto(threshold.Value) : null;
    }

    public async Task<MerchantStoreSettingsDto?> UpdateInventoryPolicyAsync(
        Guid storeId,
        UpdateStoreInventoryPolicyCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(ifMatch);

        var store = await _dbContext.Stores
            .Include(s => s.Settings)
            .SingleOrDefaultAsync(s => s.Id == storeId, cancellationToken);

        if (store?.Settings is null)
        {
            return null;
        }

        ifMatch.EnsureMatches(store.Settings.RowVersion, "store settings");
        store.Settings.UpdateInventoryPolicy(command.LowStockThreshold);
        await SaveSettingsChangesAsync("store settings", cancellationToken);
        return MapSettings(store, store.Settings);
    }

    private async Task SaveSettingsChangesAsync(string resourceName, CancellationToken cancellationToken)
    {
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new OrderPreconditionException(
                $"The {resourceName} was modified concurrently. Refresh and retry.",
                isMissingPrecondition: false,
                ex);
        }
    }

    public async Task<IReadOnlyList<MerchantDeliveryZoneDto>> GetDeliveryZonesAsync(
        Guid storeId,
        CancellationToken cancellationToken)
    {
        var rows = await _dbContext.DeliveryZones
            .AsNoTracking()
            .Where(z => z.StoreId == storeId)
            .OrderBy(z => z.Name)
            .ThenBy(z => z.Id)
            .Select(z => new
            {
                Zone = z,
                OrderCount = _dbContext.Orders.Count(o => o.StoreId == storeId && o.DeliveryZoneId == z.Id),
            })
            .ToListAsync(cancellationToken);

        return rows.Select(x => Map(x.Zone, x.OrderCount)).ToList();
    }

    public async Task<MerchantDeliveryZoneDto?> GetDeliveryZoneByIdAsync(
        Guid storeId,
        Guid zoneId,
        CancellationToken cancellationToken)
    {
        var row = await _dbContext.DeliveryZones
            .AsNoTracking()
            .Where(z => z.Id == zoneId && z.StoreId == storeId)
            .Select(z => new
            {
                Zone = z,
                OrderCount = _dbContext.Orders.Count(o => o.StoreId == storeId && o.DeliveryZoneId == z.Id),
            })
            .SingleOrDefaultAsync(cancellationToken);

        return row is null ? null : Map(row.Zone, row.OrderCount);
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

        var nameExists = await _dbContext.DeliveryZones
            .AsNoTracking()
            .AnyAsync(z => z.StoreId == storeId && z.NormalizedName == zone.NormalizedName, cancellationToken);
        if (nameExists)
        {
            throw new StoreOperationException("A delivery zone with this name already exists.", isConflict: true);
        }

        if (!command.IsEnabled)
        {
            zone.SetEnabled(false);
        }

        _dbContext.DeliveryZones.Add(zone);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Map(zone, 0);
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
            var nameExists = await _dbContext.DeliveryZones
                .AsNoTracking()
                .AnyAsync(z => z.StoreId == storeId && z.NormalizedName == zone.NormalizedName && z.Id != zoneId, cancellationToken);
            if (nameExists)
            {
                throw new StoreOperationException("A delivery zone with this name already exists.", isConflict: true);
            }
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

        var orderCount = await _dbContext.Orders
            .AsNoTracking()
            .CountAsync(o => o.StoreId == storeId && o.DeliveryZoneId == zoneId, cancellationToken);

        return Map(zone, orderCount);
    }

    public async Task<bool> DeleteDeliveryZoneAsync(
        Guid storeId,
        Guid zoneId,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ifMatch);

        var zone = await _dbContext.DeliveryZones
            .SingleOrDefaultAsync(z => z.Id == zoneId && z.StoreId == storeId, cancellationToken);

        if (zone is null)
        {
            return false;
        }

        ifMatch.EnsureMatches(zone.RowVersion, "delivery zone");

        var hasOrders = await _dbContext.Orders
            .AsNoTracking()
            .AnyAsync(o => o.StoreId == storeId && o.DeliveryZoneId == zoneId, cancellationToken);
        if (hasOrders)
        {
            throw new StoreOperationException(
                "Cannot delete a delivery zone referenced by existing orders. Disable it instead to exclude it from new checkouts.",
                isConflict: true);
        }

        _dbContext.DeliveryZones.Remove(zone);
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

        return true;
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

    public async Task<MerchantPagedCustomersDto> GetCustomersAsync(
        Guid storeId,
        MerchantCustomerFilter filter,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize, 1, 50);

        var currencyCode = await _dbContext.StoreSettings
            .AsNoTracking()
            .Where(ss => ss.StoreId == storeId)
            .Select(ss => ss.CurrencyCode)
            .SingleOrDefaultAsync(cancellationToken) ?? "JOD";

        var baseQuery = _dbContext.Users
            .AsNoTracking()
            .Where(u => u.StoreId == storeId)
            .Join(
                _dbContext.UserRoles.Where(ur => ur.RoleId == RetailFlowIdentityRole.CustomerRoleId),
                u => u.Id,
                ur => ur.UserId,
                (u, ur) => u);

        if (filter.IsActive.HasValue)
        {
            baseQuery = baseQuery.Where(u => u.IsActive == filter.IsActive.Value);
        }

        if (filter.HasOrders == true)
        {
            baseQuery = baseQuery.Where(u =>
                _dbContext.Orders.Any(o => o.StoreId == storeId && o.CustomerId == u.Id));
        }
        else if (filter.HasOrders == false)
        {
            baseQuery = baseQuery.Where(u =>
                !_dbContext.Orders.Any(o => o.StoreId == storeId && o.CustomerId == u.Id));
        }

        if (!string.IsNullOrWhiteSpace(filter.Query))
        {
            var trimmed = filter.Query.Trim();
            if (trimmed.Length > 100)
            {
                trimmed = trimmed[..100];
            }

            baseQuery = baseQuery.Where(u =>
                u.DisplayName.Contains(trimmed) ||
                (u.Email != null && u.Email.Contains(trimmed)) ||
                (u.PhoneNumber != null && u.PhoneNumber.Contains(trimmed)) ||
                _dbContext.Orders.Any(o =>
                    o.StoreId == storeId &&
                    o.CustomerId == u.Id &&
                    o.CustomerPhone != null &&
                    o.CustomerPhone.Contains(trimmed)));
        }

        var totalCount = await baseQuery.CountAsync(cancellationToken);

        var projected = await baseQuery
            .Select(u => new
            {
                u.Id,
                u.DisplayName,
                u.Email,
                PhoneNumber = u.PhoneNumber ?? _dbContext.Orders
                    .Where(o => o.StoreId == storeId && o.CustomerId == u.Id && o.CustomerPhone != null)
                    .OrderByDescending(o => o.CreatedAtUtc)
                    .Select(o => o.CustomerPhone)
                    .FirstOrDefault(),
                u.EmailConfirmed,
                u.IsActive,
                u.CreatedAtUtc,
                TotalOrders = _dbContext.Orders.Count(o => o.StoreId == storeId && o.CustomerId == u.Id),
                ConfirmedOrCompletedOrders = _dbContext.Orders.Count(o =>
                    o.StoreId == storeId &&
                    o.CustomerId == u.Id &&
                    (o.OrderStatus == OrderStatus.Confirmed || o.OrderStatus == OrderStatus.Completed)),
                ConfirmedOrderTotal = _dbContext.Orders
                    .Where(o =>
                        o.StoreId == storeId &&
                        o.CustomerId == u.Id &&
                        (o.OrderStatus == OrderStatus.Confirmed || o.OrderStatus == OrderStatus.Completed))
                    .Sum(o => (decimal?)o.Total) ?? 0m,
                FirstOrderAtUtc = _dbContext.Orders
                    .Where(o => o.StoreId == storeId && o.CustomerId == u.Id)
                    .Min(o => (DateTimeOffset?)o.CreatedAtUtc),
                LastOrderAtUtc = _dbContext.Orders
                    .Where(o => o.StoreId == storeId && o.CustomerId == u.Id)
                    .Max(o => (DateTimeOffset?)o.CreatedAtUtc)
            })
            .OrderByDescending(x => x.LastOrderAtUtc ?? x.CreatedAtUtc)
            .ThenBy(x => x.Id)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync(cancellationToken);

        var items = projected
            .Select(x => new MerchantCustomerDto(
                x.Id,
                string.IsNullOrWhiteSpace(x.DisplayName) ? "Customer" : x.DisplayName,
                x.Email,
                x.PhoneNumber,
                x.EmailConfirmed,
                x.IsActive,
                x.CreatedAtUtc,
                x.TotalOrders,
                x.ConfirmedOrCompletedOrders,
                x.ConfirmedOrderTotal,
                currencyCode,
                x.FirstOrderAtUtc,
                x.LastOrderAtUtc))
            .ToList();

        return new MerchantPagedCustomersDto(items, totalCount, safePage, safePageSize);
    }

    public async Task<MerchantCustomerDto?> GetCustomerByIdAsync(
        Guid storeId,
        Guid customerId,
        CancellationToken cancellationToken)
    {
        var currencyCode = await _dbContext.StoreSettings
            .AsNoTracking()
            .Where(ss => ss.StoreId == storeId)
            .Select(ss => ss.CurrencyCode)
            .SingleOrDefaultAsync(cancellationToken) ?? "JOD";

        var row = await _dbContext.Users
            .AsNoTracking()
            .Where(u => u.StoreId == storeId && u.Id == customerId)
            .Join(
                _dbContext.UserRoles.Where(ur => ur.RoleId == RetailFlowIdentityRole.CustomerRoleId),
                u => u.Id,
                ur => ur.UserId,
                (u, ur) => u)
            .Select(u => new
            {
                u.Id,
                u.DisplayName,
                u.Email,
                PhoneNumber = u.PhoneNumber ?? _dbContext.Orders
                    .Where(o => o.StoreId == storeId && o.CustomerId == u.Id && o.CustomerPhone != null)
                    .OrderByDescending(o => o.CreatedAtUtc)
                    .Select(o => o.CustomerPhone)
                    .FirstOrDefault(),
                u.EmailConfirmed,
                u.IsActive,
                u.CreatedAtUtc,
                TotalOrders = _dbContext.Orders.Count(o => o.StoreId == storeId && o.CustomerId == u.Id),
                ConfirmedOrCompletedOrders = _dbContext.Orders.Count(o =>
                    o.StoreId == storeId &&
                    o.CustomerId == u.Id &&
                    (o.OrderStatus == OrderStatus.Confirmed || o.OrderStatus == OrderStatus.Completed)),
                ConfirmedOrderTotal = _dbContext.Orders
                    .Where(o =>
                        o.StoreId == storeId &&
                        o.CustomerId == u.Id &&
                        (o.OrderStatus == OrderStatus.Confirmed || o.OrderStatus == OrderStatus.Completed))
                    .Sum(o => (decimal?)o.Total) ?? 0m,
                FirstOrderAtUtc = _dbContext.Orders
                    .Where(o => o.StoreId == storeId && o.CustomerId == u.Id)
                    .Min(o => (DateTimeOffset?)o.CreatedAtUtc),
                LastOrderAtUtc = _dbContext.Orders
                    .Where(o => o.StoreId == storeId && o.CustomerId == u.Id)
                    .Max(o => (DateTimeOffset?)o.CreatedAtUtc)
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return null;
        }

        return new MerchantCustomerDto(
            row.Id,
            string.IsNullOrWhiteSpace(row.DisplayName) ? "Customer" : row.DisplayName,
            row.Email,
            row.PhoneNumber,
            row.EmailConfirmed,
            row.IsActive,
            row.CreatedAtUtc,
            row.TotalOrders,
            row.ConfirmedOrCompletedOrders,
            row.ConfirmedOrderTotal,
            currencyCode,
            row.FirstOrderAtUtc,
            row.LastOrderAtUtc);
    }

    private static string EncodeRowVersion(byte[] rowVersion) =>
        rowVersion.Length == 0 ? string.Empty : Convert.ToBase64String(rowVersion);

    private static MerchantStoreSettingsDto MapSettings(Store store, StoreSettings settings) =>
        new(
            store.Id,
            store.Name,
            store.StoreType,
            store.LogoUrl,
            store.PrimaryColor,
            store.ContactEmail,
            store.ContactPhone,
            settings.PublicAddress,
            settings.FulfillmentAddress,
            settings.DeliveryEnabled,
            settings.PickupEnabled,
            settings.NewProductBadgeDays,
            settings.MinDiscountBadgePercent,
            settings.LowStockThreshold,
            settings.CurrencyCode,
            settings.TimeZoneId,
            EncodeRowVersion(store.RowVersion),
            EncodeRowVersion(settings.RowVersion));

    private static MerchantDeliveryZoneDto Map(DeliveryZone zone, int orderCount) =>
        new(
            zone.Id,
            zone.StoreId,
            zone.Name,
            zone.FlatFee,
            zone.IsEnabled,
            zone.CreatedAtUtc,
            EncodeRowVersion(zone.RowVersion),
            orderCount);
}
