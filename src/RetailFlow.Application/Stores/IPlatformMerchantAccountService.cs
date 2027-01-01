using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Application.Stores;

public sealed record PlatformMerchantAccountStoreDto(
    Guid Id,
    string Name,
    string Slug,
    StoreType Type,
    StoreStatus Status,
    StoreSuspensionKind SuspensionKind,
    DateTimeOffset CreatedAtUtc);

public sealed record PlatformFoundingOwnerSummaryDto(
    Guid MembershipId,
    Guid UserId,
    string? Email,
    string? DisplayName,
    MembershipStatus Status);

public sealed record PlatformMerchantAccountSummaryDto(
    Guid Id,
    string Name,
    MerchantAccountStatus Status,
    Guid? FoundingOwnerMembershipId,
    PlatformFoundingOwnerSummaryDto? FoundingOwner,
    int StoreCount,
    int ActiveStoreCount,
    int PendingStoreCount,
    int SuspendedStoreCount,
    DateTimeOffset CreatedAtUtc,
    string Slug = "",
    string? LogoUrl = null);

public sealed record PlatformMerchantAccountDetailDto(
    Guid Id,
    string Name,
    MerchantAccountStatus Status,
    Guid? FoundingOwnerMembershipId,
    PlatformFoundingOwnerSummaryDto? FoundingOwner,
    IReadOnlyList<PlatformMerchantAccountStoreDto> Stores,
    DateTimeOffset CreatedAtUtc,
    Guid? PendingFoundingOwnerInvitationId = null,
    string Slug = "",
    string? LogoUrl = null);

public sealed record CreatePlatformMerchantAccountCommand(
    string? Name = null,
    Guid? FoundingOwnerUserId = null,
    string? Reason = null,
    string? FoundingOwnerEmail = null,
    string? Slug = null,
    string? LogoUrl = null,
    string? TwoFactorCode = null);

public sealed record PlatformMerchantAccountOperationResult<T>(
    bool Succeeded,
    T? Value,
    string? ErrorCode,
    string? ErrorMessage)
{
    public static PlatformMerchantAccountOperationResult<T> Success(T value) =>
        new(true, value, null, null);

    public static PlatformMerchantAccountOperationResult<T> Failure(string errorCode, string errorMessage) =>
        new(false, default, errorCode, errorMessage);
}

public interface IPlatformMerchantAccountService
{
    Task<IReadOnlyList<PlatformMerchantAccountSummaryDto>> ListAsync(
        CancellationToken cancellationToken);

    Task<PlatformMerchantAccountDetailDto?> GetByIdAsync(
        Guid merchantAccountId,
        CancellationToken cancellationToken);

    Task<PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>> CreateAsync(
        CreatePlatformMerchantAccountCommand command,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken);

    Task<PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>> DesignateInitialFoundingOwnerAsync(
        Guid merchantAccountId,
        Guid membershipId,
        string reason,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken,
        string? twoFactorCode = null);

    Task<PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>> ReplaceFoundingOwnerAsync(
        Guid merchantAccountId,
        Guid expectedPreviousMembershipId,
        Guid newMembershipId,
        string reason,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken,
        string? twoFactorCode = null);

    Task<PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>> SuspendAsync(
        Guid merchantAccountId,
        string reason,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken);

    Task<PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>> ReactivateAsync(
        Guid merchantAccountId,
        string reason,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken);
}
