using RetailFlow.Domain.Identity;

namespace RetailFlow.Application.Identity;

public sealed record MembershipOperationResult<T>(
    bool Succeeded,
    T? Value,
    string? ErrorCode,
    string? ErrorMessage)
{
    public static MembershipOperationResult<T> Success(T value) =>
        new(true, value, null, null);

    public static MembershipOperationResult<T> Failure(string errorCode, string errorMessage) =>
        new(false, default, errorCode, errorMessage);
}

public interface IMerchantMembershipService
{
    Task<MembershipOperationResult<MerchantAccountMembership>> CreateAsync(
        Guid merchantAccountId,
        Guid userId,
        MerchantAccountMembershipRole role,
        Guid actorUserId,
        string? reason,
        CancellationToken cancellationToken);

    Task<MembershipOperationResult<MerchantAccountMembership>> ChangeRoleAsync(
        Guid merchantAccountMembershipId,
        MerchantAccountMembershipRole newRole,
        Guid actorUserId,
        string? reason,
        CancellationToken cancellationToken);

    Task<MembershipOperationResult<MerchantAccountMembership>> SuspendAsync(
        Guid merchantAccountMembershipId,
        Guid actorUserId,
        string reason,
        CancellationToken cancellationToken);

    Task<MembershipOperationResult<MerchantAccountMembership>> RevokeAsync(
        Guid merchantAccountMembershipId,
        Guid actorUserId,
        string reason,
        CancellationToken cancellationToken);

    Task<MembershipOperationResult<MerchantAccountMembership>> ReactivateAsync(
        Guid merchantAccountMembershipId,
        Guid actorUserId,
        string? reason,
        CancellationToken cancellationToken);
}

public interface IStoreMembershipService
{
    Task<MembershipOperationResult<StoreMembership>> AssignAsync(
        Guid merchantAccountId,
        Guid storeId,
        Guid merchantAccountMembershipId,
        StoreMembershipRole role,
        Guid actorUserId,
        string? reason,
        CancellationToken cancellationToken);

    Task<MembershipOperationResult<StoreMembership>> SelfGrantOwnerStoreManagerAsync(
        Guid merchantAccountId,
        Guid storeId,
        Guid actorUserId,
        CancellationToken cancellationToken);

    Task<MembershipOperationResult<StoreMembership>> ChangeRoleAsync(
        Guid storeMembershipId,
        StoreMembershipRole newRole,
        Guid actorUserId,
        string? reason,
        CancellationToken cancellationToken);

    Task<MembershipOperationResult<StoreMembership>> SuspendAsync(
        Guid storeMembershipId,
        Guid actorUserId,
        string reason,
        CancellationToken cancellationToken);

    Task<MembershipOperationResult<StoreMembership>> RevokeAsync(
        Guid storeMembershipId,
        Guid actorUserId,
        string reason,
        CancellationToken cancellationToken);

    Task<MembershipOperationResult<StoreMembership>> ReactivateAsync(
        Guid storeMembershipId,
        Guid actorUserId,
        string? reason,
        CancellationToken cancellationToken);
}
