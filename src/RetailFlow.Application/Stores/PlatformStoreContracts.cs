using RetailFlow.Domain.Stores;

namespace RetailFlow.Application.Stores;

public sealed record CreateStoreCommand(
    string Name,
    string Slug,
    StoreType StoreType,
    string CurrencyCode,
    string TimeZoneId,
    bool DeliveryEnabled,
    bool PickupEnabled,
    string? PublicAddress = null,
    string? FulfillmentAddress = null);

public sealed record PlatformStoreDto(
    Guid Id,
    string Name,
    string Slug,
    StoreType StoreType,
    StoreStatus Status,
    string CurrencyCode,
    DateTimeOffset CreatedAtUtc);

public sealed record PlatformOverviewDto(
    int TotalStores,
    int ActiveStores,
    int PendingApprovalStores,
    int SuspendedStores,
    int RejectedStores,
    int TotalProducts,
    int StoresWithoutActiveMerchantOwner,
    int PendingInvitations);

public sealed record PlatformStoreListQuery(
    int Page = 1,
    int PageSize = 20,
    string? Search = null,
    StoreStatus? Status = null,
    StoreType? StoreType = null,
    string? Sort = null);

public sealed record PlatformStoreListItemDto(
    Guid Id,
    string Name,
    string Slug,
    StoreType StoreType,
    StoreStatus Status,
    string CurrencyCode,
    int ProductCount,
    int CategoryCount,
    string? PrimaryMerchantEmail,
    int ActiveMerchantCount,
    int PendingInvitationCount,
    DateTimeOffset CreatedAtUtc,
    string? StatusReason = null,
    DateTimeOffset? StatusChangedAtUtc = null,
    StoreSuspensionKind SuspensionKind = StoreSuspensionKind.None);

public sealed record PagedPlatformStoresDto(
    IReadOnlyList<PlatformStoreListItemDto> Items,
    int TotalCount,
    int Page,
    int PageSize);

public sealed record PlatformMerchantAccountDto(
    Guid UserId,
    string DisplayName,
    string Email,
    string Role,
    bool IsActive,
    bool EmailConfirmed,
    string MfaEnrollmentStatus,
    DateTimeOffset CreatedAtUtc);

public sealed record PlatformMerchantInvitationDto(
    Guid Id,
    Guid StoreId,
    string IntendedEmail,
    string Role,
    string Status,
    Guid InvitedByUserId,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset? AcceptedAtUtc,
    DateTimeOffset? RevokedAtUtc);

public sealed record PlatformStoreDetailsDto(
    Guid Id,
    string Name,
    string Slug,
    StoreType StoreType,
    StoreStatus Status,
    string CurrencyCode,
    string TimeZoneId,
    bool DeliveryEnabled,
    bool PickupEnabled,
    string? PublicAddress,
    string? FulfillmentAddress,
    string? LogoUrl,
    string? PrimaryColor,
    string? ContactEmail,
    string? ContactPhone,
    int CategoryCount,
    int ProductCount,
    DateTimeOffset CreatedAtUtc,
    IReadOnlyList<PlatformMerchantAccountDto> Merchants,
    IReadOnlyList<PlatformMerchantInvitationDto> Invitations,
    string? StatusReason = null,
    DateTimeOffset? StatusChangedAtUtc = null,
    StoreSuspensionKind SuspensionKind = StoreSuspensionKind.None);

public sealed record CreateMerchantInvitationCommand(string Email);

public sealed record PlatformAuditActor(
    Guid? UserId,
    string? Email,
    string? CorrelationId = null,
    string? IpAddress = null);

public sealed record GovernanceReasonRequest(
    string? Reason = null,
    StoreSuspensionKind? SuspensionKind = null);

public sealed record UpdatePlatformStoreCommand(
    StoreType StoreType,
    bool? DeliveryEnabled = null,
    bool? PickupEnabled = null);

public interface IPlatformStoreService
{
    Task<PlatformOverviewDto> GetOverviewAsync(
        CancellationToken cancellationToken);

    Task<PagedPlatformStoresDto> ListStoresAsync(
        PlatformStoreListQuery query,
        CancellationToken cancellationToken);

    Task<PlatformStoreDetailsDto?> GetStoreDetailsAsync(
        Guid storeId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<PlatformMerchantAccountDto>?> ListStoreMerchantsAsync(
        Guid storeId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<PlatformMerchantInvitationDto>?> ListStoreInvitationsAsync(
        Guid storeId,
        CancellationToken cancellationToken);

    Task<PlatformStoreDto> CreateStoreAsync(
        CreateStoreCommand command,
        CancellationToken cancellationToken);

    Task<PlatformStoreDto> CreateStoreAsync(
        CreateStoreCommand command,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken);

    Task<PlatformStoreDetailsDto?> UpdateStoreAsync(
        Guid storeId,
        UpdatePlatformStoreCommand command,
        CancellationToken cancellationToken);

    Task<PlatformStoreDetailsDto?> UpdateStoreAsync(
        Guid storeId,
        UpdatePlatformStoreCommand command,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken);

    Task<bool> ApproveStoreAsync(
        Guid storeId,
        CancellationToken cancellationToken);

    Task<bool> ApproveStoreAsync(
        Guid storeId,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken);

    Task<bool> ReactivateStoreAsync(
        Guid storeId,
        CancellationToken cancellationToken);

    Task<bool> ReactivateStoreAsync(
        Guid storeId,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken);

    Task<bool> ReactivateStoreAsync(
        Guid storeId,
        PlatformAuditActor? actor,
        string? reason,
        CancellationToken cancellationToken);

    Task<bool> RejectStoreAsync(
        Guid storeId,
        CancellationToken cancellationToken);

    Task<bool> RejectStoreAsync(
        Guid storeId,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken);

    Task<bool> RejectStoreAsync(
        Guid storeId,
        PlatformAuditActor? actor,
        string reason,
        CancellationToken cancellationToken);

    Task<bool> SuspendStoreAsync(
        Guid storeId,
        CancellationToken cancellationToken);

    Task<bool> SuspendStoreAsync(
        Guid storeId,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken);

    Task<bool> SuspendStoreAsync(
        Guid storeId,
        PlatformAuditActor? actor,
        string reason,
        CancellationToken cancellationToken);

    Task<bool> SuspendStoreAsync(
        Guid storeId,
        PlatformAuditActor? actor,
        string reason,
        StoreSuspensionKind suspensionKind,
        CancellationToken cancellationToken);

    Task<PlatformMerchantInvitationDto?> CreateMerchantInvitationAsync(
        Guid storeId,
        Guid invitedByUserId,
        CreateMerchantInvitationCommand command,
        CancellationToken cancellationToken);

    Task<PlatformMerchantInvitationDto?> CreateMerchantInvitationAsync(
        Guid storeId,
        Guid invitedByUserId,
        CreateMerchantInvitationCommand command,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken);

    Task<PlatformMerchantInvitationDto?> ResendMerchantInvitationAsync(
        Guid storeId,
        Guid invitationId,
        CancellationToken cancellationToken);

    Task<PlatformMerchantInvitationDto?> ResendMerchantInvitationAsync(
        Guid storeId,
        Guid invitationId,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken);

    Task<bool> RevokeMerchantInvitationAsync(
        Guid storeId,
        Guid invitationId,
        CancellationToken cancellationToken);

    Task<bool> RevokeMerchantInvitationAsync(
        Guid storeId,
        Guid invitationId,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken);
}

/// <summary>
/// Merchant-side (Founding Owner / active Owner) store ownership listing and invitation contract.
/// Strictly separated from PlatformAdmin-only <see cref="IPlatformStoreService"/> (ADR-022 / ADR-023 OD-1 / F01B-03).
/// </summary>
public interface IMerchantStoreOwnerInvitationService
{
    Task<IReadOnlyList<PlatformMerchantAccountDto>?> ListStoreMerchantsAsync(
        Guid storeId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<PlatformMerchantInvitationDto>?> ListStoreInvitationsAsync(
        Guid storeId,
        CancellationToken cancellationToken);

    Task<PlatformMerchantInvitationDto?> CreateMerchantInvitationAsync(
        Guid storeId,
        Guid invitedByUserId,
        CreateMerchantInvitationCommand command,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken);

    Task<PlatformMerchantInvitationDto?> ResendMerchantInvitationAsync(
        Guid storeId,
        Guid invitationId,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken);

    Task<bool> RevokeMerchantInvitationAsync(
        Guid storeId,
        Guid invitationId,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken);
}
