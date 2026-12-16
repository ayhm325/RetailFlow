using RetailFlow.Application.Common;
using RetailFlow.Domain.Stores;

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

public sealed record UpdateStoreInventoryPolicyCommand(
    int LowStockThreshold);

public sealed record MerchantInventoryPolicyDto(
    int LowStockThreshold);

public sealed record MerchantStoreSettingsDto(
    Guid StoreId,
    string StoreName,
    StoreType StoreType,
    string? LogoUrl,
    string? PrimaryColor,
    string? ContactEmail,
    string? ContactPhone,
    string? PublicAddress,
    string? FulfillmentAddress,
    bool DeliveryEnabled,
    bool PickupEnabled,
    int NewProductBadgeDays,
    int MinDiscountBadgePercent,
    int LowStockThreshold,
    string CurrencyCode,
    string TimeZoneId,
    string StoreVersion,
    string SettingsVersion);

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
    string Version = "",
    int OrderCount = 0);

public sealed record MerchantCustomerFilter(
    string? Query = null,
    bool? HasOrders = null,
    bool? IsActive = null);

public sealed record MerchantCustomerDto(
    Guid Id,
    string DisplayName,
    string? Email,
    string? PhoneNumber,
    bool EmailConfirmed,
    bool IsActive,
    DateTimeOffset RegisteredAtUtc,
    int TotalOrders,
    int ConfirmedOrCompletedOrders,
    decimal ConfirmedOrderTotal,
    string CurrencyCode,
    DateTimeOffset? FirstOrderAtUtc,
    DateTimeOffset? LastOrderAtUtc);

public sealed record MerchantPagedCustomersDto(
    IReadOnlyList<MerchantCustomerDto> Items,
    int TotalCount,
    int Page,
    int PageSize);

public interface IMerchantStoreService
{
    Task<MerchantStoreSettingsDto?> GetSettingsAsync(
        Guid storeId,
        CancellationToken cancellationToken);

    Task<MerchantStoreSettingsDto?> UpdateBrandingAsync(
        Guid storeId,
        UpdateStoreBrandingCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken);

    Task<MerchantStoreSettingsDto?> UpdateAddressesAsync(
        Guid storeId,
        UpdateStoreAddressesCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken);

    Task<MerchantStoreSettingsDto?> UpdateFulfillmentOptionsAsync(
        Guid storeId,
        UpdateFulfillmentOptionsCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken);

    Task<MerchantStoreSettingsDto?> UpdateBadgePolicyAsync(
        Guid storeId,
        UpdateStoreBadgePolicyCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken);

    Task<MerchantInventoryPolicyDto?> GetInventoryPolicyAsync(
        Guid storeId,
        CancellationToken cancellationToken);

    Task<MerchantStoreSettingsDto?> UpdateInventoryPolicyAsync(
        Guid storeId,
        UpdateStoreInventoryPolicyCommand command,
        IfMatchPrecondition ifMatch,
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

    Task<bool> DeleteDeliveryZoneAsync(
        Guid storeId,
        Guid zoneId,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken);

    Task<int> GetRegisteredCustomerCountAsync(
        Guid storeId,
        CancellationToken cancellationToken);

    Task<MerchantPagedCustomersDto> GetCustomersAsync(
        Guid storeId,
        MerchantCustomerFilter filter,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<MerchantCustomerDto?> GetCustomerByIdAsync(
        Guid storeId,
        Guid customerId,
        CancellationToken cancellationToken);
}
