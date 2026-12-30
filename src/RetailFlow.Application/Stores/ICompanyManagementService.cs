using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Application.Stores;

public sealed record CompanyAccountDto(
    Guid Id,
    string Name,
    MerchantAccountStatus Status,
    Guid? FoundingOwnerMembershipId);

public sealed record CompanyStoreDto(
    Guid Id,
    Guid MerchantAccountId,
    string Name,
    string Slug,
    StoreType StoreType,
    StoreStatus Status,
    DateTimeOffset CreatedAtUtc);

public sealed record CompanyStoreManagerDto(
    Guid StoreMembershipId,
    Guid StoreId,
    Guid MerchantAccountMembershipId,
    Guid UserId,
    StoreMembershipRole Role,
    MembershipStatus Status,
    Guid? ReplacedStoreMembershipId);

public sealed record CreateCompanyStoreCommand(
    string Name,
    string Slug,
    StoreType StoreType,
    string CurrencyCode = "JOD",
    string TimeZoneId = "Asia/Amman",
    bool DeliveryEnabled = true,
    bool PickupEnabled = false);

public sealed record CompanyOperationResult<T>(
    bool Succeeded,
    T? Value,
    string? ErrorCode,
    string? ErrorMessage)
{
    public static CompanyOperationResult<T> Success(T value) =>
        new(true, value, null, null);

    public static CompanyOperationResult<T> Failure(string errorCode, string errorMessage) =>
        new(false, default, errorCode, errorMessage);
}

public interface ICompanyManagementService
{
    Task<CompanyOperationResult<CompanyAccountDto>> RenameAccountAsync(
        Guid merchantAccountId,
        string name,
        CancellationToken cancellationToken);

    Task<CompanyOperationResult<CompanyStoreDto>> CreatePendingStoreAsync(
        Guid merchantAccountId,
        CreateCompanyStoreCommand command,
        CancellationToken cancellationToken);

    Task<CompanyOperationResult<CompanyStoreManagerDto>> AppointOrReplaceStoreManagerAsync(
        Guid merchantAccountId,
        Guid storeId,
        Guid targetMerchantAccountMembershipId,
        Guid? expectedPreviousStoreMembershipId,
        string reason,
        CancellationToken cancellationToken);
}
