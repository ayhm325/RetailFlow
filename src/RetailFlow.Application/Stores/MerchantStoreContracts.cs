using RetailFlow.Application.Common;

namespace RetailFlow.Application.Stores;

public sealed record UpdateStoreBrandingCommand(
    string Name,
    string? LogoUrl,
    string? PrimaryColor,
    string? ContactEmail,
    string? ContactPhone);

public sealed record UpdateStoreAddressesCommand(
    string? PublicAddress,
    string? FulfillmentAddress);

public sealed record UpdateFulfillmentOptionsCommand(
    bool DeliveryEnabled,
    bool PickupEnabled);

public sealed record UpdateStoreBadgePolicyCommand(
    int NewProductBadgeDays,
    int MinDiscountBadgePercent);

public sealed record CreateDeliveryZoneCommand(
    string Name,
    decimal FlatFee,
    bool IsEnabled = true);

public sealed record UpdateDeliveryZoneCommand(
    decimal FlatFee,
    bool IsEnabled,
    string? Name = null);

public sealed record MerchantDeliveryZoneDto(
    Guid Id,
    Guid StoreId,
    string Name,
    decimal FlatFee,
    bool IsEnabled,
    DateTimeOffset CreatedAtUtc,
    string Version = "");

public interface IMerchantStoreService
{
    Task<bool> UpdateBrandingAsync(
        Guid storeId,
        UpdateStoreBrandingCommand command,
        CancellationToken cancellationToken);

    Task<bool> UpdateAddressesAsync(
        Guid storeId,
        UpdateStoreAddressesCommand command,
        CancellationToken cancellationToken);

    Task<bool> UpdateFulfillmentOptionsAsync(
        Guid storeId,
        UpdateFulfillmentOptionsCommand command,
        CancellationToken cancellationToken);

    Task<bool> UpdateBadgePolicyAsync(
        Guid storeId,
        UpdateStoreBadgePolicyCommand command,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<MerchantDeliveryZoneDto>> GetDeliveryZonesAsync(
        Guid storeId,
        CancellationToken cancellationToken);

    Task<MerchantDeliveryZoneDto?> GetDeliveryZoneByIdAsync(
        Guid storeId,
        Guid zoneId,
        CancellationToken cancellationToken);

    Task<MerchantDeliveryZoneDto> CreateDeliveryZoneAsync(
        Guid storeId,
        CreateDeliveryZoneCommand command,
        CancellationToken cancellationToken);

    Task<MerchantDeliveryZoneDto?> UpdateDeliveryZoneAsync(
        Guid storeId,
        Guid zoneId,
        UpdateDeliveryZoneCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken);

    Task<int> GetRegisteredCustomerCountAsync(
        Guid storeId,
        CancellationToken cancellationToken);
}
