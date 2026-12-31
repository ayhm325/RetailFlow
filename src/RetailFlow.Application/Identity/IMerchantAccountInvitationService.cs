using RetailFlow.Domain.Identity;

namespace RetailFlow.Application.Identity;

public sealed record CreateMerchantAccountInvitationRequest(
    string Email,
    MerchantInvitationScope Scope,
    MerchantAccountMembershipRole MerchantAccountRole,
    Guid? StoreId = null,
    StoreMembershipRole? StoreMembershipRole = null);

public sealed record MerchantAccountInvitationSummary(
    Guid Id,
    MerchantInvitationScope? Scope,
    Guid? TargetMerchantAccountId,
    Guid? StoreId,
    MerchantAccountMembershipRole? MerchantAccountRole,
    StoreMembershipRole? StoreMembershipRole,
    string IntendedEmail,
    Guid InvitedByUserId,
    MerchantInvitationStatus Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset? AcceptedAtUtc,
    Guid? AcceptedUserId,
    DateTimeOffset? RevokedAtUtc);

public sealed record MerchantAccountMembershipSummary(
    Guid Id,
    Guid MerchantAccountId,
    Guid UserId,
    MerchantAccountMembershipRole Role,
    MembershipStatus Status,
    string? StatusReason,
    DateTimeOffset? StatusChangedAtUtc,
    DateTimeOffset CreatedAtUtc);

public sealed record MerchantInvitationAcceptanceResult(
    Guid InvitationId,
    Guid MerchantAccountId,
    Guid? StoreId,
    MerchantAccountMembership MerchantAccountMembership,
    StoreMembership? StoreMembership);

public sealed record CreatedMerchantAccountInvitation(
    MerchantAccountInvitationSummary Invitation,
    string RawToken);

public interface IMerchantAccountInvitationService
{
    Task<MembershipOperationResult<CreatedMerchantAccountInvitation>> CreateAsync(
        Guid merchantAccountId,
        Guid invitedByUserId,
        CreateMerchantAccountInvitationRequest request,
        CancellationToken cancellationToken);

    Task<MembershipOperationResult<CreatedMerchantAccountInvitation>> ResendAsync(
        Guid merchantAccountId,
        Guid invitationId,
        Guid actorUserId,
        CancellationToken cancellationToken);

    Task<MembershipOperationResult<MerchantAccountInvitationSummary>> RevokeAsync(
        Guid merchantAccountId,
        Guid invitationId,
        Guid actorUserId,
        CancellationToken cancellationToken);

    Task<MembershipOperationResult<MerchantAccountInvitationSummary>> RevokeStoreInvitationAsync(
        Guid merchantAccountId,
        Guid expectedStoreId,
        Guid invitationId,
        Guid actorUserId,
        CancellationToken cancellationToken);

    Task<MembershipOperationResult<MerchantInvitationAcceptanceResult>> AcceptForExistingUserAsync(
        string rawToken,
        Guid inviteeUserId,
        CancellationToken cancellationToken);
}
